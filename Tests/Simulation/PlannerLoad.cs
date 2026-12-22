using System.Diagnostics;
using Tide.Sim;

internal static partial class Program
{
    // Planner stress is separate from the four standard pressure scenarios.
    // Preserve the AI time series before sorting so scheduler outliers can be
    // correlated with rule-step wall time and interrupted collections.
    private static void PlannerLoad(string output,int steps)
    {
        if(steps<100||steps>36000)throw new ArgumentOutOfRangeException(nameof(steps));
        Directory.CreateDirectory(output);
        using var trace=new StreamWriter(Path.Combine(output,"ticks.csv"));
        using var result=new StreamWriter(Path.Combine(output,"summary.csv")){AutoFlush=true};
        trace.WriteLine("units,controllers,tick,ran,stepUs,plannerUs,allocated,unitsAlive,buildingsAlive");
        result.WriteLine("rules,units,buildings,controllers,steps,decisions,stepMeanMs,step50Ms,step95Ms,step99Ms,stepMaxMs,thinkMeanMs,think50Ms,think95Ms,think99Ms,thinkMaxMs,withoutThink95Ms,over50Ms,allocated,bytesPerStep,gen0,gen1,gen2,minUnits,maxUnits,minBuildings,maxBuildings,moved,damage,vision,produced,gathered,deadlocks,deferrals,grants,hash");
        static double Micro(long value)=>value*1000000d/Stopwatch.Frequency;
        static double Quantile(long[] costs,int q)
        {
            if(costs.Length==0)return 0;
            return Micro(costs[(q*costs.Length+99)/100-1])/1000d;
        }
        foreach(int n in new[]{250,500,1000,2000})
        foreach(string style in new[]{"normal","hard","mixed"})
        {
            var seats=new Seat[8];
            for(int i=0;i<8;i++)
                seats[i]=new Seat{name="领航 "+i,team=i%2,faction=i/2%2,style=i/2,
                    ai=style=="mixed"?Math.Min(3,i/2+1):style=="normal"?2:3};
            var cfg=new MatchConfig{map=5,credits=10000,seed=42,seats=seats,victory=1,timeLimit=7200};
            var w=World.BenchmarkMatch(cfg,n,n/5,2);
            w.MaintainBenchmark=true;
            Run(w,120);
            var time=new long[steps];var controller=new long[steps];var bytes=new long[steps];
            var decision=new bool[steps];var active=new int[steps];var structures=new int[steps];
            int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
            long moves=w.Movement,damage=w.Damage,vision=w.VisionUpdates,blocked=w.Deadlocks,deferred=w.DeferredRoutes;
            int produced=w.Produced,gathered=w.Gathered,grants=w.BenchmarkGrants,startTick=w.Tick;
            for(int i=0;i<steps;i++)
            {
                long before=w.StepsAI,old=w.TimeAI,allocated=GC.GetAllocatedBytesForCurrentThread();
                long begin=Stopwatch.GetTimestamp();
                w.Step();
                long end=Stopwatch.GetTimestamp();
                bytes[i]=GC.GetAllocatedBytesForCurrentThread()-allocated;
                time[i]=end-begin;controller[i]=w.TimeAI-old;decision[i]=w.StepsAI!=before;
                active[i]=w.LivingUnits;structures[i]=w.LivingBuildings;
                Check(w.StepsAI-before<=1&&controller[i]>=0&&controller[i]<=time[i],"invalid controller schedule");
                Check(w.Tick==startTick+i+1,"pressure ended prematurely");
            }
            g0=GC.CollectionCount(0)-g0;g1=GC.CollectionCount(1)-g1;g2=GC.CollectionCount(2)-g2;
            for(int i=0;i<steps;i++)
                trace.WriteLine($"{n},{style},{startTick+i+1},{decision[i]},{Micro(time[i]):F3},{Micro(controller[i]):F3},{bytes[i]},{active[i]},{structures[i]}");
            var planners=controller.Where((_,i)=>decision[i]).Order().ToArray();
            var rest=time.Where((_,i)=>!decision[i]).Order().ToArray();
            Array.Sort(time);
            Check(planners.Length>0&&planners.Length+rest.Length==steps,"no planner activity");
            double avg=Micro(time.Sum())/steps/1000,ai=Micro(planners.Sum())/planners.Length/1000;
            result.WriteLine($"{World.RulesVersion},{n},{n/5},{style},{steps},{planners.Length},{avg:F5},{Quantile(time,50):F5},{Quantile(time,95):F5},{Quantile(time,99):F5},{Quantile(time,100):F5},{ai:F5},{Quantile(planners,50):F5},{Quantile(planners,95):F5},{Quantile(planners,99):F5},{Quantile(planners,100):F5},{Quantile(rest,95):F5},{time.Count(t=>Micro(t)>50000)},{bytes.Sum()},{bytes.Average():F2},{g0},{g1},{g2},{active.Min()},{active.Max()},{structures.Min()},{structures.Max()},{w.Movement-moves},{w.Damage-damage},{w.VisionUpdates-vision},{w.Produced-produced},{w.Gathered-gathered},{w.Deadlocks-blocked},{w.DeferredRoutes-deferred},{w.BenchmarkGrants-grants},{w.StateHash()}");
            Console.WriteLine($"units={n} controllers={style} plans={planners.Length} step95={Quantile(time,95):F3}ms planner95={Quantile(planners,95):F3}ms allocated={bytes.Sum()}");
        }
    }
}
