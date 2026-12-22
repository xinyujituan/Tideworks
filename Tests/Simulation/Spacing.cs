using Tide.Sim;
using System.Text.Json;
using System.IO.Compression;
using System.Diagnostics;

internal static partial class Program
{
    private static ReplayData ContactRecording()
    {
        const string file="v1.2.1-contact.json.gz";
        string path=Path.Combine("Tests","Simulation","Fixtures",file);
        if(!File.Exists(path))path=Path.Combine(AppContext.BaseDirectory,"Fixtures",file);
        using var zip=new GZipStream(File.OpenRead(path),CompressionMode.Decompress);
        var record=JsonSerializer.Deserialize<ReplayData>(zip,JSON);
        Check(record.simulation=="1.2.1"&&record.actions.Length==39&&record.hash==-57575525,"unexpected Windows recording");
        return record;
    }

    private static void WindowsReplayTest()
    {
        var replay=new ReplayPlayer(ContactRecording());
        while(replay.Step()){}
        Check(replay.Verified&&replay.World.Tick==1513,"Windows contact replay differs on headless runtime");
    }

    private static void SeparationTest()
    {
        var rec=ContactRecording();
        // Historical commands include a tick-zero vehicle factory and
        // production IDs from before the barracks was introduced.
        var w=new World(rec.config,"1.3.0");
        int commands=0,samples=0,crowded=0,captured=0;
        while(w.Tick<1378)
        {
            while(commands<rec.actions.Length&&rec.actions[commands].tick==w.Tick)
            {
                var action=rec.actions[commands++];
                Send(w,action.cmd,action.seat);
            }
            w.Step();
            if(w.Tick<1290)continue;
            var ground=w.View(-1).entities.Where(e=>e.owner>=0&&!Catalog.Get(e.kind).building&&!Catalog.Get(e.kind).air&&e.kind!=Kind.Harvester).ToArray();
            foreach(var e in ground)
            {
                Check(w.Map.Walkable((int)(e.x+.5f),(int)(e.z+.5f)),"contact spacing entered blocked terrain");
                samples++;
                if(!ground.Any(b=>b.id!=e.id&&b.owner==e.owner&&(e.x-b.x)*(e.x-b.x)+(e.z-b.z)*(e.z-b.z)<1f))continue;
                crowded++;
                if(w.Tick==1324)captured++;
            }
        }
        Console.WriteLine($"Recorded Windows contact in {w.Replay().simulation} below one cell={crowded}/{samples}, at 1324={captured} damage={w.Damage}");
        Check(samples>1000&&w.Damage>500&&w.Deadlocks==0,"contact fixture inactive");
        if(w.Replay().simulation==rec.simulation)
            Check(crowded==1210&&captured==14,"historic spacing baseline changed");
        else Check(crowded*10<samples&&captured<=2,"collision recovery regressed");
        ClassicContactTest();
    }

    private static void ClassicContactTest()
    {
        var w=Open(6);
        InfantryAccess(w,both:true);
        for(int s=0;s<2;s++)
        {
            Send(w,new Cmd{op=Op.Build,kind=Kind.Yard,x=s==0?11:53,z=s==0?6:58},s);
            int barracks=Find(w,s,Kind.Barracks);
            for(int n=0;n<6;n++)Send(w,new Cmd{op=Op.Train,kind=Kind.Guard,ids=new[]{barracks}},s);
        }
        Run(w,Catalog.Get(Kind.Yard).ticks);
        for(int s=0;s<2;s++)
            for(int n=0;n<4;n++)Send(w,new Cmd{op=Op.Train,kind=Kind.Lancer,ids=new[]{Find(w,s,Kind.Yard)}},s);
        Run(w,410);
        for(int s=0;s<2;s++)
        {
            int[] ids=w.View(s).entities.Where(e=>e.owner==s&&!Catalog.Get(e.kind).building&&e.kind!=Kind.Harvester).Select(e=>e.id).ToArray();
            Check(ids.Length==14,"classic test force did not train");
            Send(w,new Cmd{op=Op.AttackMove,ids=ids,x=32,z=32},s);
        }
        int samples=0,crowded=0;
        for(int t=0;t<350;t++)
        {
            w.Step();
            if(w.Damage==0)continue;
            var v=w.View(-1).entities.Where(e=>e.owner>=0&&!Catalog.Get(e.kind).building&&e.kind!=Kind.Harvester).ToArray();
            foreach(var e in v)
            {
                Check(w.Map.Walkable(Rules.Snap(e.x),Rules.Snap(e.z)),"classic contact off terrain");
                samples++;
                if(v.Any(o=>o.owner==e.owner&&o.id!=e.id&&(o.x-e.x)*(o.x-e.x)+(o.z-e.z)*(o.z-e.z)<1))crowded++;
            }
        }
        Console.WriteLine($"Classic contact {w.Replay().simulation} below one cell={crowded}/{samples} damage={w.Damage}");
        Check(samples>1000&&w.Damage>500&&crowded*10<samples&&w.Deadlocks==0,"classic contact regressed");
        var replay=new ReplayPlayer(w.Replay());
        while(replay.Step()){}
        Check(replay.Verified,"classic contact replay");
    }

    private static void AnchorsTest()
    {
        var cfg=Pair(5,0,0);
        cfg.seats=new[]{cfg.seats[0],new Seat{team=0},cfg.seats[1]};
        var w=new World(cfg);
        for(int z=39;z<=52;z++)
        for(int x=31;x<=46;x++)
            w.Map.cells[z*w.Map.width+x]=TerrainKind.Ground;
        var guard=w.Spawn(0,Kind.Guard,39,45);
        var ally=w.Spawn(1,Kind.Guard,41,45);
        var first=w.Spawn(0,Kind.Guard,34,45);
        var second=w.Spawn(0,Kind.Guard,34,47);
        var original=(guard.x,guard.z,ally.x,ally.z);
        Send(w,new Cmd{op=Op.Hold,ids=new[]{guard.id}});
        Send(w,new Cmd{op=Op.AttackMove,ids=new[]{first.id},x=39,z=45});
        Send(w,new Cmd{op=Op.AttackMove,ids=new[]{second.id},x=41,z=45});
        for(int t=0;t<220;t++)
        {
            var ax=first.x;var az=first.z;var bx=second.x;var bz=second.z;
            w.Step();
            Check(original==(guard.x,guard.z,ally.x,ally.z),"arrival displaced garrison or another player's idle unit");
            double step=first.d.step+1;
            Check((first.x-ax)*(first.x-ax)+(first.z-az)*(first.z-az)<step*step&&
                  (second.x-bx)*(second.x-bx)+(second.z-bz)*(second.z-bz)<step*step,"local steering exceeded movement budget");
        }
        Check(first.idle&&second.idle&&w.Deadlocks==0,"arrivals did not settle");
    }

    private static void Spacing(string output)
    {
        Directory.CreateDirectory(output);
        var rec=ContactRecording();
        // Historical commands include a tick-zero vehicle factory and
        // production IDs from before the barracks was introduced.
        var w=new World(rec.config,"1.3.0");
        int pos=0,total=0,close=0,touching=0,coincident=0,battle=0,engaged=0;
        double sum=0,peakSpeedRatio=0,maxStepExcess=0;
        var previous=new Dictionary<int,EntityState>();
        WindowsReplayTest();
        using var csv=new StreamWriter(Path.Combine(output,"spacing.csv"));
        csv.WriteLine("tick,side,count,engaged,minDistance,p50Distance,below065,below100,below125,below150,kills,losses,damage");
        using var actors=new StreamWriter(Path.Combine(output,"positions.csv"));
        actors.WriteLine("tick,side,id,kind,x,z,nearestId,distance,target");
        int[] captures={1010,1290,1302,1312,1318,1322,1324,1336,1378,1410,1493};
        while(w.Tick<rec.tick)
        {
            while(pos<rec.actions.Length&&rec.actions[pos].tick==w.Tick)
            {
                var a=rec.actions[pos++];
                Send(w,a.cmd,a.seat);
            }
            w.Step();
            bool capture=captures.Contains(w.Tick);
            var v=w.View(-1);
            foreach(var e in v.entities)
            {
                if(e.owner<0||Catalog.Get(e.kind).building)continue;
                var spec=Catalog.Get(e.kind,v.players[e.owner].faction);
                int step=spec.step;
                if(v.players[e.owner].tech==2)step+=step*15/100;
                if(previous.TryGetValue(e.id,out var last))
                {
                    double moved=Math.Sqrt((e.x-last.x)*(e.x-last.x)+(e.z-last.z)*(e.z-last.z))*128;
                    maxStepExcess=Math.Max(maxStepExcess,moved-step);
                    peakSpeedRatio=Math.Max(peakSpeedRatio,moved/step);
                }
                previous[e.id]=e;
            }
            if(w.Tick<1290&&!capture)continue;
            for(int side=0;side<2;side++)
            {
                var vehicles=v.entities.Where(e=>e.owner==side&&!Catalog.Get(e.kind).building&&!Catalog.Get(e.kind).air&&e.kind!=Kind.Harvester).ToArray();
                if(vehicles.Length<2)continue;
                var nearest=new List<double>();
                int fighting=0;
                foreach(var a in vehicles)
                {
                    double minimum=double.PositiveInfinity;
                    int id=0;
                    foreach(var b in vehicles)
                    {
                        if(a.id==b.id)continue;
                        double d=Math.Sqrt((a.x-b.x)*(a.x-b.x)+(a.z-b.z)*(a.z-b.z));
                        if(d<minimum){minimum=d;id=b.id;}
                    }
                    if(a.target>0)fighting++;
                    nearest.Add(minimum);
                    if(capture)actors.WriteLine($"{w.Tick},{side},{a.id},{a.kind},{a.x:F4},{a.z:F4},{id},{minimum:F4},{a.target}");
                }
                nearest.Sort();
                int overlaps=nearest.Count(x=>x<0.65);
                int near=nearest.Count(x=>x<1);
                int packed=nearest.Count(x=>x<1.25);
                string row=$"{w.Tick},{side},{vehicles.Length},{fighting},{nearest[0]:F4},{nearest[nearest.Count/2]:F4},{overlaps},{near},{packed},{nearest.Count(x=>x<1.5)},{v.players[side].kills},{v.players[side].losses},{w.Damage}";
                csv.WriteLine(row);
                if(capture)Console.WriteLine(row);
                if(w.Tick>=1290&&w.Tick<=1378)
                {
                    total+=nearest.Count;
                    close+=packed;
                    touching+=near;
                    coincident+=overlaps;
                    sum+=nearest.Sum();
                    engaged+=fighting;
                    if(fighting>0)battle++;
                }
            }
        }
        Check(pos==rec.actions.Length,"incomplete recording");
        Check(maxStepExcess<1,$"speed limit exceeded by {maxStepExcess} fixed units");
        var data=w.Replay();
        var replay=new ReplayPlayer(data);
        while(replay.Step()){}
        Check(replay.Verified,"alternative contact recording failed verification");
        if(data.simulation==rec.simulation)Check(data.hash==rec.hash,"reissued original commands drifted");
        File.WriteAllText(Path.Combine(output,"contact.tide"),JsonSerializer.Serialize(data,JSON));
        var final=w.View(-1).players;
        var summary=new { version=data.simulation,source=rec.simulation,commands=pos,ticks=w.Tick,window="1290..1378",
            observations=total,contactFrames=battle,engaged,meanDistance=sum/total,
            below065=coincident,below100=touching,below125=close,
            percentBelow065=100d*coincident/total,percentBelow100=100d*touching/total,percentBelow125=100d*close/total,
            damage=w.Damage,losses0=final[0].losses,losses1=final[1].losses,deadlocks=w.Deadlocks,hash=data.hash,replayed=replay.Verified,peakSpeedRatio,maxStepExcess };
        string json=JsonSerializer.Serialize(summary,new JsonSerializerOptions {WriteIndented=true});
        File.WriteAllText(Path.Combine(output,"summary.json"),json);
        Console.WriteLine(json);
    }

    private static void SpacingCost(int ticks)
    {
        if(ticks<200||ticks>7200)throw new ArgumentOutOfRangeException(nameof(ticks));
        // Pay the one-time JIT and initial array setup outside the measured game.
        var warm=World.Benchmark(500,100,42,0);
        warm.MaintainBenchmark=true;
        Run(warm,200);
        using var process=Process.GetCurrentProcess();
        var samples=new long[ticks];
        Console.WriteLine("version,units,buildings,scenario,steps,minUnits,finalUnits,p50_ms,p95_ms,p99_ms,max_ms,cpuPerTick_ms,allocPerTick_B,movement,damage,gathered,produced,vision,routeCells,deadlocks,reinforcements,hash");
        foreach(int n in new[]{1000,2000})
        foreach(int scenario in new[]{0,3})
        {
            var w=World.Benchmark(n,n/5,42,scenario);
            w.MaintainBenchmark=true;
            int minimum=n;
            var cpu=process.TotalProcessorTime;
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<samples.Length;i++)
            {
                long t=Stopwatch.GetTimestamp();
                w.Step();
                samples[i]=Stopwatch.GetTimestamp()-t;
                minimum=Math.Min(minimum,w.LivingUnits);
            }
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            double cpuMs=(process.TotalProcessorTime-cpu).TotalMilliseconds;
            Array.Sort(samples);
            double P(int pct)=>samples[(int)Math.Ceiling(ticks*pct/100d)-1]*1000d/Stopwatch.Frequency;
            Check(w.Tick==ticks&&w.LivingBuildings==n/5,"benchmark ended prematurely");
            Console.WriteLine($"{World.RulesVersion},{n},{n/5},{scenario},{w.Tick},{minimum},{w.LivingUnits},{P(50):F4},{P(95):F4},{P(99):F4},{P(100):F4},{cpuMs/ticks:F4},{(double)allocated/ticks:F1},{w.Movement},{w.Damage},{w.Gathered},{w.Produced},{w.VisionUpdates},{w.RouteCells},{w.Deadlocks},{w.BenchmarkReinforcements},{w.StateHash()}");
        }
    }
}
