using Tide.Sim;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

internal static partial class Program
{
    private static void AllocationProbe(int ticks,bool pooled)
    {
        if(ticks<100||ticks>12000)throw new ArgumentOutOfRangeException(nameof(ticks));
        Console.WriteLine("mode,units,ticks,setupBytes,simulationBytes,viewsBytes,encodingBytes,wireBytes,simP50ms,simP95ms,simP99ms,hash");
        Run(World.Benchmark(),120);
        foreach(int mode in new[]{0,1,2,3})
        foreach(int units in new[]{250,1000,2000})
        {
            long[] samples=new long[ticks];
            long start=GC.GetAllocatedBytesForCurrentThread();
            var w=World.Benchmark(units,units/5,42,mode);
            w.MaintainBenchmark=true;
            long setup=GC.GetAllocatedBytesForCurrentThread()-start;
            long sim=0,view=0,encode=0,wire=0;
            Snapshot previous=null,next=pooled?new Snapshot():null;
            for(int i=0;i<ticks;++i)
            {
                long before=GC.GetAllocatedBytesForCurrentThread(),time=Stopwatch.GetTimestamp();
                w.Step();
                samples[i]=Stopwatch.GetTimestamp()-time;
                long mid=GC.GetAllocatedBytesForCurrentThread();
                sim+=mid-before;
                if((i&1)==0)continue;
                var current=pooled?next:w.View(0);
                if(pooled)w.FillNetworkView(0,current);
                long end=GC.GetAllocatedBytesForCurrentThread();
                view+=end-mid;
                byte[] bytes=FrameCodec.Encode(current,previous);
                encode+=GC.GetAllocatedBytesForCurrentThread()-end;
                wire+=bytes.Length;
                if(pooled)next=previous??new Snapshot();
                previous=current;
            }
            Array.Sort(samples);
            double p(int n)=>samples[(int)Math.Ceiling(ticks*n/100d)-1]*1000.0/Stopwatch.Frequency;
            Console.WriteLine($"{mode},{units},{w.Tick},{setup},{sim},{view},{encode},{wire},{p(50):F4},{p(95):F4},{p(99):F4},{w.StateHash()}");
            Check(w.Tick==ticks,"fixture ended early");
        }
    }

    private static void Pressure(int seconds, int units, int scenario)
    {
        World w=World.Benchmark(units,units/5,42,scenario);
        w.MaintainBenchmark=true;
        Console.WriteLine("tick,units,buildings,menders,idle,attackingRecent,walking,damage,reinforced,produced,harvested,visionUpdates,routeDeferrals,routeFailures,simMeanMs");
        long time=Stopwatch.GetTimestamp();
        long damage=0,reinforced=0,produced=0,harvested=0,vision=0;
        int sample=seconds>=300?1200:200;
        for(int t=1;t<=seconds*20;t++)
        {
            w.Step();
            if(t%sample!=0)continue;
            var v=w.View(-1);
            var fleet=v.entities.Where(e=>e.owner>=0&&!Catalog.Get(e.kind).building).ToArray();
            int active=fleet.Count(e=>e.lastAction>=t-100&&Catalog.Get(e.kind).damage>0);
            int moving=fleet.Count(e=>e.order is Op.Move or Op.AttackMove or Op.Retreat);
            int harvest=v.players.Sum(p=>p.gathered),built=v.players.Sum(p=>p.produced);
            Console.WriteLine($"{w.Tick},{fleet.Length},{v.players.Sum(p=>p.buildings)},{fleet.Count(e=>e.kind==Kind.Mender)},{fleet.Count(e=>e.idle)},{active},{moving},{w.Damage-damage},{w.BenchmarkReinforcements-reinforced},{built-produced},{harvest-harvested},{w.VisionUpdates-vision},{w.DeferredRoutes},{w.Deadlocks},{(Stopwatch.GetTimestamp()-time)*1000.0/Stopwatch.Frequency/sample:F3}");
            time=Stopwatch.GetTimestamp();damage=w.Damage;reinforced=w.BenchmarkReinforcements;
            produced=built;harvested=harvest;vision=w.VisionUpdates;
        }
    }

    private static void Soak(int seconds, int units, string output, int scenario,bool pooled)
    {
        if(seconds is < 10 or > 7100 || units is < 250 or > 2000 || scenario is < 0 or > 3)
            throw new ArgumentOutOfRangeException("soak <10..7100 s> <250..2000 units> <output> <0..3 scenario>");
        Directory.CreateDirectory(output);
        string version = World.RulesVersion;
        string binary = typeof(World).Assembly.Location;
        string digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(binary)));
        int count = seconds * World.Hz, blockSize = 10 * World.Hz;
        double scale = 1000.0 / Stopwatch.Frequency, period = Stopwatch.Frequency / (double)World.Hz;
        long[] samples = new long[count], overhead = new long[count], waits = new long[count], cycle = new long[count];
        long[] block = new long[blockSize];
        double P(long[] values, int n, double fraction)
        {
            Array.Sort(values,0,n);
            return values[Math.Max(0,(int)Math.Ceiling(n*fraction)-1)]*scale;
        }
        double B(long[] source,int first,int n,double fraction)
        {
            Array.Copy(source,first,block,0,n);
            return P(block,n,fraction);
        }
        static double MB(long bytes)=>bytes/1048576.0;
        using var csv = new StreamWriter(Path.Combine(output,"windows.csv")) { AutoFlush=true };
        csv.WriteLine("elapsedSec,tick,units,buildings,simP50ms,simP95ms,simP99ms,simMaxMs,cycleP99ms,delayP95ms,delayMaxMs,over40ms,over50ms,cpuHostPercent,workingSetMiB,peakWorkingSetMiB,managedMiB,allocatedMiB,gc0,gc1,gc2,wireBytesPerSec,damage,movement,harvested,produced,reinforcements,rebuilds,grants,refills,routeCells,routeDeferrals,routeFailures,visionUpdates,aiCalls");
        Console.WriteLine($"Standalone headless .NET {RuntimeInformation.FrameworkDescription} {RuntimeInformation.OSDescription} rules={version} sha256={digest}");
        var warm=World.Benchmark(units,units/5,42,scenario);warm.MaintainBenchmark=true;
        for(int j=0;j<160;j++) warm.Step();
        var w=World.Benchmark(units,units/5,42,scenario);
        w.MaintainBenchmark=true;
        using var proc=Process.GetCurrentProcess();
        var cpu0=proc.TotalProcessorTime;
        var cpuPrev=cpu0;
        int[] gc0={GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)};
        int[] gcPrev=(int[])gc0.Clone();
        long alloc0=GC.GetTotalAllocatedBytes(true),allocPrev=alloc0;
        long bytes=0,bytesPrev=0;
        int front=0,over40=0,over50=0,minUnits=units,maxUnits=units,minStructures=units/5,maxStructures=units/5;
        Snapshot basis=null,next=pooled?new Snapshot():null;
        var roster=new Snapshot();
        long previous=Stopwatch.GetTimestamp(),start=previous;
        var utc=DateTime.UtcNow;
        for(int i=0;i<count;i++)
        {
            long deadline=start+(long)((i+1)*period);
            for(;;)
            {
                double wait=(deadline-Stopwatch.GetTimestamp())*scale;
                if(wait<=0)break;
                Thread.Sleep(Math.Clamp((int)Math.Ceiling(wait),1,50));
            }
            long a=Stopwatch.GetTimestamp();
            waits[i]=Math.Max(0,a-deadline);
            w.Step();
            long b=Stopwatch.GetTimestamp();
            samples[i]=b-a;
            if((i&1)==0)
            {
                var current=pooled?next:w.View(0);
                if(pooled)w.FillNetworkView(0,current);
                var packet=FrameCodec.Encode(current,basis);
                bytes+=packet.Length;
                if(pooled)next=basis??new Snapshot();
                basis=current;
            }
            long t=Stopwatch.GetTimestamp();
            overhead[i]=t-b;
            cycle[i]=t-a;
            if(samples[i]*scale>40)over40++;
            if(cycle[i]*scale>50)over50++;
            if(i%World.Hz==World.Hz-1)
            {
                if(pooled)w.FillNetworkView(-1,roster);
                else w.FillView(-1,roster);
                int active=roster.players.Sum(p=>p.units),structures=roster.players.Sum(p=>p.buildings);
                minUnits=Math.Min(minUnits,active);maxUnits=Math.Max(maxUnits,active);
                minStructures=Math.Min(minStructures,structures);maxStructures=Math.Max(maxStructures,structures);
            }
            if(w.Ended)throw new Exception($"premature end at tick {w.Tick}");
            if((i+1)%blockSize!=0&&i!=count-1)continue;
            int n=i+1-front;
            proc.Refresh();
            var cpu=proc.TotalProcessorTime;
            double span=(t-previous)*scale/1000,elapsed=(t-start)*scale/1000;
            long allocated=GC.GetTotalAllocatedBytes(false);
            int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
            csv.WriteLine($"{elapsed:F3},{w.Tick},{roster.players.Sum(p=>p.units)},{roster.players.Sum(p=>p.buildings)},{B(samples,front,n,0.50):F4},{B(samples,front,n,0.95):F4},{B(samples,front,n,0.99):F4},{B(samples,front,n,1):F4},{B(cycle,front,n,0.99):F4},{B(waits,front,n,0.95):F3},{B(waits,front,n,1):F3},{over40},{over50},{(cpu-cpuPrev).TotalSeconds*100/span/Environment.ProcessorCount:F3},{MB(proc.WorkingSet64):F2},{MB(proc.PeakWorkingSet64):F2},{MB(GC.GetTotalMemory(false)):F2},{MB(allocated-allocPrev):F2},{g0-gcPrev[0]},{g1-gcPrev[1]},{g2-gcPrev[2]},{(bytes-bytesPrev)/span:F1},{w.Damage},{w.Movement},{roster.players.Sum(p=>p.gathered)},{roster.players.Sum(p=>p.produced)},{w.BenchmarkReinforcements},{w.BenchmarkRebuilds},{w.BenchmarkGrants},{w.BenchmarkOreRefills},{w.RouteCells},{w.DeferredRoutes},{w.Deadlocks},{w.VisionUpdates},{w.StepsAI}");
            cpuPrev=cpu;allocPrev=allocated;previous=t;bytesPrev=bytes;front=i+1;
            gcPrev[0]=g0;gcPrev[1]=g1;gcPrev[2]=g2;
            if(w.Tick%1200==0||i==count-1)
                Console.WriteLine($"{elapsed:F1}s tick {w.Tick} units={roster.players.Sum(p=>p.units)} damage={w.Damage} over40={over40} over50={over50}");
        }
        long finish=Stopwatch.GetTimestamp();
        proc.Refresh();
        var totalCpu=proc.TotalProcessorTime-cpu0;
        double duration=(finish-start)*scale/1000;
        var report=new{
            build=version,sha256=digest,framework=RuntimeInformation.FrameworkDescription,os=RuntimeInformation.OSDescription,
            cpu=Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER"),logical=Environment.ProcessorCount,utc,
            targetSeconds=seconds,elapsedSeconds=duration,scenario,seed=42,map=5,initialUnits=units,initialBuildings=units/5,pooled,
            minUnits,maxUnits,minStructures,maxStructures,ticks=w.Tick,simP50=P(samples,count,.50),simP95=P(samples,count,.95),
            simP99=P(samples,count,.99),simMax=P(samples,count,1),simOver40ms=over40,simPercentOver40=over40*100.0/count,
            cycleP95=P(cycle,count,.95),cycleP99=P(cycle,count,.99),cycleMax=P(cycle,count,1),cycleOver50ms=over50,
            delayP50=P(waits,count,.5),delayP95=P(waits,count,.95),delayP99=P(waits,count,.99),delayMax=P(waits,count,1),
            viewEncodeP99=P(overhead,count,.99),cpuHostPercent=totalCpu.TotalSeconds*100/duration/Environment.ProcessorCount,
            coreSeconds=totalCpu.TotalSeconds,peakMiB=MB(proc.PeakWorkingSet64),allocatedMiB=MB(GC.GetTotalAllocatedBytes(true)-alloc0),
            gc0=GC.CollectionCount(0)-gc0[0],gc1=GC.CollectionCount(1)-gc0[1],gc2=GC.CollectionCount(2)-gc0[2],
            binaryBytes=bytes,binaryPerSecond=bytes/duration,w.Movement,w.Damage,w.VisionUpdates,w.Deadlocks,w.RouteCells,w.DeferredRoutes,w.RoutedRegions,
            w.BenchmarkRebuilds,w.BenchmarkReinforcements,w.BenchmarkGrants,w.BenchmarkOreRefills,
            harvested=roster.players.Sum(p=>p.gathered),produced=roster.players.Sum(p=>p.produced),w.StepsAI,
            hash=w.StateHash(),scope="One 20 Hz simulation. One seat's filtered view encoded at 10 Hz. No HTTP, renderer, GPU counters or temperature sensor."
        };
        string payload=JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true});
        File.WriteAllText(Path.Combine(output,"summary.json"),payload);
        Console.WriteLine(payload);
    }
}
