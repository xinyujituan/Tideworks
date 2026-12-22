using Tide.Sim;

internal static partial class Program
{
    static partial void AddExtendedTests(List<(string name, Action run)> tests)
    {
        tests.Add(("exhausted", EconomyDrawTest));
        tests.Add(("safeguards", EconomyGuardsTest));
        tests.Add(("coast", CoastTest));
    }

    private static void CoastTest()
    {
        var w=Open(0);
        int width=w.Map.width;
        string file="v1.2.0-coast.json.gz";
        string path=Path.Combine("Tests","Simulation","Fixtures",file);
        if(!File.Exists(path))path=Path.Combine(AppContext.BaseDirectory,"Fixtures",file);
        using var zip=new System.IO.Compression.GZipStream(File.OpenRead(path),System.IO.Compression.CompressionMode.Decompress);
        var data=System.Text.Json.JsonSerializer.Deserialize<ReplayData>(zip,JSON);
        var old=new ReplayPlayer(data);
        Check(old.World.Map.id==0&&data.simulation=="1.2.0","coast fixture version");
        int a=0,b=0;
        for(int k=0;k<w.Map.cells.Length;++k)
        {
            if(old.World.Map.cells[k]==w.Map.cells[k])continue;
            Check(w.Map.cells[k]==TerrainKind.Cliff&&old.World.Map.cells[k]==TerrainKind.Ground,"unexpected ground transition");
            Check(w.Map.cells[w.Map.cells.Length-1-k]==TerrainKind.Cliff,"asymmetric starter ridge");
            int x=k%width,z=k/width;
            if(x>width/2){x=width-1-x;z=width-1-z;}
            if(x is >=6 and <=14&&z is >=21 and <=24)a++;
            else if(x is >=23 and <=25&&z is >=6 and <=10)b++;
            else throw new Exception("ridge touched protected tile");
        }
        Check(a==34&&b==24,"ridge count changed");
        var fresh=w.View(-1);
        var previous=old.World.View(-1);
        Check(fresh.entities.Select(e=>(e.id,e.kind,e.x,e.z)).SequenceEqual(previous.entities.Select(e=>(e.id,e.kind,e.x,e.z))),
            "starter terrain moved resource or deployment");
        while(old.Step()){}
        Check(old.Verified&&old.World.Winner==0,"1.2 starter replay changed");
        int[] guards=w.View(0).entities.Where(e=>e.kind==Kind.Guard).Select(e=>e.id).ToArray();
        Send(w,new Cmd{op=Op.Move,ids=guards,x=7,z=27});
        for(int t=0;t<300;t++)
        {
            w.Step();
            foreach(int id in guards)
            {
                var e=w.Get(id);
                Check(e!=null&&w.Map.Walkable(e.cx,e.cz),"crossed ridge");
            }
        }
        Check(guards.All(id=>w.Get(id).idle&&w.Get(id).cz>=26),"northern exit blocked");
        Send(w,new Cmd{op=Op.Move,ids=guards,x=27,z=9});
        Run(w,400);
        Check(guards.All(id=>w.Get(id).idle&&w.Get(id).cx>=26),"eastern exit blocked");
        Console.WriteLine($"Coast changed={a+b} cells, first={a/2}, second={b/2}, legacy={data.hash}, fixed deployment");
    }

    private static World DepletedHarbour(bool yards=false,int credits=300)
    {
        var w=Open(0,0,0,credits+320);
        InfantryAccess(w,both:true,stopMining:true);
        Send(w,new Cmd{op=Op.Build,kind=Kind.Yard,x=11,z=6});
        Send(w,new Cmd{op=Op.Build,kind=Kind.Yard,x=53,z=58},1);
        foreach(var e in w.View(-1).entities)
        {
            if(e.owner<0||e.kind==Kind.Core||yards&&e.kind==Kind.Yard) continue;
            w.Get(e.id).pendingDamage=5000;
        }
        w.Step();
        Check(w.LivingUnits==0&&w.View(-1).players.All(p=>p.credits==credits-280),"bad exhaustion scenario");
        return w;
    }

    private static void EconomyDrawTest()
    {
        var w=DepletedHarbour();
        Run(w,600);
        Check(!w.Ended&&w.View(0).events.All(e=>e.kind!=EventKind.EconomyWarning),"warning too early");
        w.Step();
        int warningAt=w.Tick;
        for(int i=0;i<2;i++)
        {
            var v=FrameCodec.Decode(FrameCodec.Encode(w.View(i)));
            Check(v.events.Single(e=>e.kind==EventKind.EconomyWarning).tick==warningAt,"missing public warning");
        }
        Run(w,599);
        Check(!w.Ended,"draw before grace period");
        w.Step();
        Check(w.Ended&&w.Tick==warningAt+600&&w.Winner==-1,"bankruptcy draw missed");
        var events=w.View(0).events;
        Check(events[^2].kind==EventKind.EconomyDraw&&events[^1].kind==EventKind.Victory,"result order");
        var buffer=new SimEvent[128];
        int n=w.ReadEvents(1,0,buffer);
        Check(buffer.Take(n).Count(e=>e.kind==EventKind.EconomyWarning)==1,"warning spam");
    }

    private static void EconomyGuardsTest()
    {
        var w=DepletedHarbour(true);
        Run(w,1500);
        Check(!w.Ended,"ignored salvage value of usable facilities");
        var yard=w.Get(Find(w,0,Kind.Yard));
        var other=w.Get(Find(w,1,Kind.Yard));
        yard.pendingDamage=yard.hp-180;
        other.pendingDamage=other.hp-180;
        Run(w,602);
        Check(w.View(0).events.Any(e=>e.kind==EventKind.EconomyWarning),"damaged facilities valued at full health");
        Send(w,new Cmd{op=Op.Sell,ids=new[]{yard.id}});
        Check(w.View(1).events.Any(e=>e.kind==EventKind.EconomyResumed),"sale did not restart clock");
        Run(w,610);
        other.pendingDamage=20;
        w.Step();
        Check(w.View(1).events.Any(e=>e.kind==EventKind.EconomyResumed),"damage did not cancel draw");
        Run(w,610);
        other.pendingRepair=10;
        w.Step();
        Check(w.View(1).events.Any(e=>e.kind==EventKind.EconomyResumed),"healing did not cancel draw");
        Run(w,610);
        Send(w,new Cmd{op=Op.Repair,ids=new[]{other.id}},1);
        w.Step();
        Check(w.View(0).events.Any(e=>e.kind==EventKind.EconomyResumed),"repair mode did not cancel draw");
        Run(w,1250);
        Check(!w.Ended,"timer failed to restart after repairs");

        var stranded=DepletedHarbour(false,345);
        Run(stranded,1450);
        Check(stranded.Ended&&stranded.Winner==-1,"core without barracks cannot spend 65 on a scout");
        var spare=DepletedHarbour(false,440);
        Run(spare,1450);
        Check(!spare.Ended,"exact harvester cost prematurely declared draw");
        int core=Find(spare,0,Kind.Core);
        Send(spare,new Cmd{op=Op.Train,ids=new[]{core},kind=Kind.Harvester});
        Send(spare,new Cmd{op=Op.Train,ids=new[]{Find(spare,1,Kind.Core)},kind=Kind.Harvester},1);
        Run(spare,1300);
        Check(!spare.Ended&&spare.LivingUnits==2,"funded queues lost");
    }
}
