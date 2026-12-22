using Tide.Sim;
using System.Diagnostics;

internal static partial class Program
{
    static partial void AddAdvancedTests(List<(string name, Action run)> tests)
    {
        tests.Add(("rosters", RosterTest));
        tests.Add(("formation", FormationTest));
        tests.Add(("march", () => ColumnTest(Op.AttackMove)));
        tests.Add(("strait", StraitTest));
        tests.Add(("rescue", RescueTest));
        tests.Add(("allies", AlliesTest));
        tests.Add(("expansion", ExpansionTest));
        tests.Add(("events", EventsTest));
        tests.Add(("sustain", SustainTest));
        tests.Add(("legacy", LegacyTest));
        tests.Add(("resumeai", ResumeAITest));
        tests.Add(("blockedai", BlockedAITest));
        tests.Add(("firstwin", FirstWinTest));
        tests.Add(("repairs", RepairTest));
        tests.Add(("energyai", EnergyAITest));
        tests.Add(("visibilityai", BlindAITest));
        tests.Add(("casualties", CasualtyTest));
        tests.Add(("delayed", DelayedOrdersTest));
        tests.Add(("contact", ContactTest));
        tests.Add(("adaptation", AdaptationTest));
        tests.Add(("insolvent", LastFacilityTest));
        tests.Add(("pooled", PooledViewTest));
        tests.Add(("stableids", StableIdTest));
        tests.Add(("technology", TechnologyTest));
        tests.Add(("counters", CountersTest));
        tests.Add(("terrain", TerrainThresholdTest));
        tests.Add(("tidalfleet", TidalCohortsTest));
        tests.Add(("winrecord", WindowsReplayTest));
        tests.Add(("separation", SeparationTest));
        tests.Add(("anchors", AnchorsTest));
        tests.Add(("aibudget", AIBudgetTest));
        tests.Add(("hiddenincome", HiddenEconomyTest));
    }

    private static void RosterTest()
    {
        foreach (int count in new[] { 2, 4, 6, 8 })
        {
            Seat[] seats = Enumerable.Range(0, count).Select(i=>new Seat {
                name="压测 "+i, team=i<count/2?1:3, faction=i%2, ai=i==1?2:0
            }).ToArray();
            var config = new MatchConfig { seats=seats, credits=10000 };
            var w=World.BenchmarkMatch(config,count*125,count*25);
            var v=w.View(-1);
            Check(v.map==5 && v.players.Length==count,"wrong stress roster");
            Check(v.players.All(p=>p.units==125 && p.buildings==25),"roster not populated");
            Check(v.players[1].ai==2&&v.players[0].team==1&&v.players[count-1].team==3,"roster not preserved");
            var batch=w.View(0).entities.Where(e=>e.owner==0&&e.kind==Kind.Guard).Take(30).Select(e=>e.id).ToArray();
            Send(w,new Cmd{seq=1,op=Op.AttackMove,x=64,z=64,ids=batch});
            Run(w,120);
            Check(w.Damage>0 && w.Movement>0 && w.StepsAI>0,"inactive stress setup");
            Check(w.View(0).players[0].lastSeq==1,"input lost");
        }
    }

    private static (World w, Func<int,int,int,int[]> deploy) Channel(int gap)
    {
        var w=Open(5);
        int width=w.Map.width;
        for(int z=35;z<=94;z++)
        for(int x=5;x<=120;x++)
            w.Map.cells[z*width+x]=(x>=52&&x<=55&&Math.Abs(z-64)>gap)? TerrainKind.Water:TerrainKind.Ground;
        var used=new HashSet<int>();
        foreach(var e in w.View(-1).entities)
        {
            int r=Catalog.Get(e.kind).size/2;
            for(int x=(int)e.x-r;x<=(int)e.x+r;x++)
            for(int z=(int)e.z-r;z<=(int)e.z+r;z++)
                used.Add(z*width+x);
        }
        int[] Spawn(int x, int z, int quantity)
        {
            int span=(int)Math.Ceiling(Math.Sqrt(quantity))+1;
            List<int> ids=new();
            for(int i=0;ids.Count<quantity;i++)
            {
                int ax=x+i%span,az=z+i/span;
                if(!used.Add(az*width+ax))continue;
                ids.Add(w.Spawn(0,Kind.Guard,ax,az).id);
            }
            return ids.ToArray();
        }
        return (w, Spawn);
    }

    private static void FormationTest() => ColumnTest(Op.Move);

    private static void ColumnTest(Op operation)
    {
        var (world,deploy)=Channel(3);
        int[] ids=deploy(10,48,1000);
        var timer=Stopwatch.StartNew();
        Send(world,new Cmd{op=operation,seq=1,ids=ids,x=83,z=64});
        Console.WriteLine($"1000 batched {operation} submit={timer.Elapsed.TotalMilliseconds:F3} ms");
        Run(world,1600);
        var arr=ids.Select(i=>world.Get(i)).ToArray();
        int across=arr.Count(a=>a.cx>56),arrived=arr.Count(a=>Math.Abs(a.cx-83)<=18&&Math.Abs(a.cz-64)<=18),idle=arr.Count(a=>a.idle);
        int unique=arr.Select(a=>a.cx+world.Map.width*a.cz).Distinct().Count();
        Console.WriteLine($"1000 crowd tick={world.Tick} crossed={across} arrived={arrived} idle={idle} unique={unique} deadlocks={world.Deadlocks} routeCells={world.RouteCells} movement={world.Movement}");
        Check(across==1000&&arrived==1000&&idle==1000&&unique==1000&&world.Deadlocks==0,"thousand-unit formation stalled");
        Send(world,new Cmd{op=operation,seq=2,ids=ids,x=93,z=72});
        Run(world,600);
        int regrouped=arr.Count(a=>Math.Abs(a.cx-93)<=18&&Math.Abs(a.cz-72)<=18&&a.idle);
        Console.WriteLine($"Regrouped at 600 steps={regrouped}");
        if(regrouped<1000)
        {
            Run(world,600);
            regrouped=arr.Count(a=>Math.Abs(a.cx-93)<=18&&Math.Abs(a.cz-72)<=18&&a.idle);
            Console.WriteLine($"Regrouped at 1200 steps={regrouped}");
        }
        foreach(var a in arr.Where(a=>!a.idle||Math.Abs(a.cx-93)>18||Math.Abs(a.cz-72)>18).Take(5))
            Console.WriteLine($"unit={a.id} x={a.x/128f} z={a.z/128f} slot={(a.order.x+a.order.slotX)/128f},{(a.order.z+a.order.slotZ)/128f} order={a.order.op} stuck={a.stuck} wait={a.routeWait}");
        Check(regrouped==1000,"regrouping failed");
    }

    private static void StraitTest()
    {
        var (world,deploy)=Channel(1);
        int[] east=deploy(20,57,100),west=deploy(77,57,100);
        Send(world,new Cmd{op=Op.Move,ids=east,x=84,z=63});
        Send(world,new Cmd{op=Op.Move,ids=west,x=26,z=63});
        Run(world,1300);
        int e=east.Count(i=>world.Get(i).cx>62),w=west.Count(i=>world.Get(i).cx<47);
        Console.WriteLine($"Strait crossed east={e} west={w}, deadlocks={world.Deadlocks} cells={world.RouteCells}");
        Check(e==100&&w==100&&world.Deadlocks==0,"bidirectional congestion");
    }

    private static void RescueTest()
    {
        var w=Open(0,0,0,620);
        InfantryAccess(w,stopMining:true);
        Send(w,new Cmd{op=Op.Build,kind=Kind.Yard,x=11,z=6});
        foreach (var miner in w.View(0).entities.Where(e=>e.kind==Kind.Harvester))
            w.Get(miner.id).pendingDamage=500;
        w.Spawn(0,Kind.Lab,20,11);
        w.SetAI(0,3);
        Run(w,1100);
        var p=w.View(0).players[0];
        Check(w.Replay().actions.Any(a=>a.cmd?.op==Op.Sell),"failed to sell spare facility");
        Check(p.gathered>0,"no recovery after loss of final harvester");
        Check(p.credits==620+p.gathered-p.spent,"AI created cash");
    }

    private static void AlliesTest()
    {
        var w = new World(new MatchConfig{map=2,seats=new[]{new Seat{team=0,ai=2},new Seat{team=0},new Seat{team=1}}});
        var core=w.Get(Find(w,1,Kind.Core));
        core.pendingDamage=5;
        Run(w,60);
        Check(w.Replay().actions.Any(a=>a.cmd?.op==Op.AttackMove&&a.seat==0&&a.cmd.x==core.cx&&a.cmd.z==core.cz),"no ally response");
    }

    private static void ExpansionTest()
    {
        var w=Open(5,3,0,4000);
        foreach(var e in w.View(0).entities.Where(e=>e.kind==Kind.Ore))w.Get(e.id).hp=50;
        var extra=w.Spawn(0,Kind.Wisp,43,40);
        Run(w,2800);
        var log=w.Replay().actions;
        Check(log.Any(a=>a.seat==0&&a.cmd?.op==Op.Build&&(a.cmd.kind==Kind.Beacon||a.cmd.kind==Kind.Depot)),"no expansion toward remote resource");
    }

    private static void EventsTest()
    {
        var w=Open();
        SimEvent[] buffer=new SimEvent[3];
        Send(w,new Cmd{op=Op.Ping,x=10,z=11},1);
        Check(w.ReadEvents(0,0,buffer)==0,"event stream exposed enemy location");
        for(int i=0;i<5;i++)Send(w,new Cmd{op=Op.Ping,x=12+i,z=20});
        Check(w.ReadEvents(0,0,buffer)==3 && buffer[0].id==1 && buffer[2].id==3,"hidden event exposed by sequence or wrong window");
        Check(w.ReadEvents(0,3,buffer)==2 && buffer[1].id==5,"cursor skipped");
        Check(w.ReadEvents(0,5,buffer)==0,"duplicate stream results");
        ExpectInvalid(()=>w.ReadEvents(-1,0,buffer),"spectator used for online event cursor");
        Run(w,50);
        Check(w.View(0).events.All(e=>e.kind!=EventKind.Ping),"stale HUD message");
        Check(w.ReadEvents(0,0,buffer)==3,"short reconnect catch-up lost");
    }

    private static void SustainTest()
    {
        var plain=Open();
        plain.MaintainBenchmark=true;
        Check(!plain.IsBenchmark&&!plain.MaintainBenchmark,"fixture enabled in regular game");
        var w=World.Benchmark(1000,200,42,0);
        w.MaintainBenchmark=true;
        int lowest=1000;
        for(int tick=0;tick<900;tick++)
        {
            w.Step();
            if(tick%20!=0)continue;
            var v=w.View(-1);
            lowest=Math.Min(lowest,v.players.Sum(p=>p.units));
            Check(v.players.Sum(p=>p.buildings)==200,"stress campus lost");
        }
        int trained=w.View(-1).players.Sum(p=>p.produced);
        Console.WriteLine($"Sustain tick={w.Tick} min={lowest} damage={w.Damage} reinforcements={w.BenchmarkReinforcements} production={trained}");
        Check(w.Tick==900&&lowest>=920&&w.BenchmarkReinforcements>500&&trained>0&&w.Damage>100000,"stress replacement failed");
    }

    private static void LegacyTest()
    {
        foreach(var (file,version,hash) in new[]{("v1-save.json.gz","1.0.0",-1532134840),("v1.1-save.json.gz","1.1.0",1812374315),
            ("v1.1.1-save.json.gz","1.1.1",-956897947),("v1.2.0-save.json.gz","1.2.0",-1920912261),
            ("v1.2.1-save.json.gz","1.2.1",-1920912261),("v1.2.2-save.json.gz","1.2.2",798514166),
            ("v1.2.3-save.json.gz","1.2.3",798514166)})
        {
            string path=Path.Combine("Tests","Simulation","Fixtures",file);
            if(!File.Exists(path))path=Path.Combine(AppContext.BaseDirectory,"Fixtures",file);
            using var zip=new System.IO.Compression.GZipStream(File.OpenRead(path),System.IO.Compression.CompressionMode.Decompress);
            var data=System.Text.Json.JsonSerializer.Deserialize<ReplayData>(zip,JSON);
            Check(data.simulation==version&&data.hash==hash,"wrong legacy fixture");
            var w=World.Restore(data);
            Check(w.StateHash()==data.hash&&w.View(0).players[0].lastSeq==2,"lost original sequence");
            Deny(w,new Cmd{seq=2,op=Op.Ping,x=10,z=10});
            Send(w,new Cmd{seq=3,op=Op.Ping,x=10,z=10});
            Run(w,400);
            var replay=new ReplayPlayer(w.Replay());
            while(replay.Step()){}
            Check(replay.Verified,"legacy replay after resume failed");
            Check(w.Replay().simulation==version,"continued save changed movement rules");
        }
    }

    private static void ResumeAITest()
    {
        var w=Open(0,0,2,1200);
        Send(w,new Cmd{seq=1,op=Op.Build,kind=Kind.Turbine,x=16,z=10});
        Run(w,135);
        var resumed=World.Restore(w.Replay());
        Check(resumed.View(0).players[0].lastSeq==1,"sequence not restored");
        Send(resumed,new Cmd{seq=2,op=Op.Build,kind=Kind.Barracks,x=11,z=16});
        Run(resumed,400);
        Check(resumed.StepsAI>0&&resumed.Replay().actions.Any(a=>a.seat==1&&a.tick>135),"AI planning did not resume");
        var replay=new ReplayPlayer(resumed.Replay());
        while(replay.Step()){}
        Check(replay.Verified,"AI replay after resume failed");
    }

    private static void BlockedAITest()
    {
        var w=Open();
        InfantryAccess(w);
        int yard=Build(w,Kind.Yard,11,6);
        for(int x=8;x<=14;x++)
        for(int z=3;z<=9;z++)
            if(Math.Abs(x-11)==3||Math.Abs(z-6)==3)w.Spawn(0,Kind.Guard,x,z);
        Send(w,new Cmd{op=Op.Train,kind=Kind.Lancer,ids=new[]{yard}});
        Run(w,100);
        Check(w.View(0).Find(yard).blocked,"bad blocked scenario");
        w.SetAI(0,2);
        Run(w,80);
        Check(!w.View(0).Find(yard).blocked,"AI failed to clear exit");
        Check(w.Replay().actions.Any(a=>a.cmd?.op==Op.Move&&a.cmd.ids?.Length>=12),"AI did not issue an exit-clearing order");
    }

    private static void FirstWinTest()
    {
        foreach(int delay in new[]{5,15,30,45})
        {
            var guided=Opening(true,delay,1,42,out _,out _);
            Check(guided.Ended && guided.Winner==0,"guided start failed with "+delay+"s reaction delay");
        }
        var normal=Opening(false,15,1,42,out _,out _,10);
        Check(normal.Ended&&normal.Winner==0,"starter skirmish not winnable");
        var unattended=Opening(true,-1,1,42,out int hit,out _);
        Check(unattended.Ended&&unattended.Winner==1&&hit>180*World.Hz,"unattended tutorial should lose after teaching window");
    }

    private static void RepairTest()
    {
        var w=Open();
        int b=Find(w,0,Kind.Depot);
        var a=w.Get(b);
        a.pendingDamage=45;
        w.Step();
        Send(w,new Cmd{op=Op.Repair,ids=new[]{b}});
        Run(w,30);
        var v=w.View(0);
        Check(v.Find(b).hp==a.d.hp&&!v.Find(b).repairing&&v.players[0].spent==5,"incorrect repair cost or stop");
        Deny(w,new Cmd{op=Op.Repair,ids=new[]{b}});
        InfantryAccess(w);
        int yard=Build(w,Kind.Yard,11,6);
        Send(w,new Cmd{op=Op.Train,kind=Kind.Lancer,ids=new[]{yard}});
        w.Get(yard).pendingDamage=10000;
        w.Step();
        v=w.View(0);
        Check(v.Find(yard).id==0&&v.players[0].spent==Catalog.Get(Kind.Turbine).cost+Catalog.Get(Kind.Barracks).cost+Catalog.Get(Kind.Yard).cost+5,"destroyed factory lost escrow");
    }

    private static void EnergyAITest()
    {
        var w=Open();
        InfantryAccess(w);
        Build(w,Kind.Yard,11,6);
        Send(w,new Cmd{op=Op.Sell,ids=new[]{Find(w,0,Kind.Turbine)}});
        Check(w.View(0).players[0].used>w.View(0).players[0].power,"bad deficit setup");
        w.SetAI(0,3);Run(w,140);
        var p=w.View(0).players[0];
        Check(p.power>=p.used&&p.power>28,"AI did not rebuild energy supply");
    }

    private static void BlindAITest()
    {
        World w1=Open(5,2),w2=Open(5,2);
        for(int i=0;i<10;++i)w2.Spawn(1,Kind.Tempest,110+i,100);
        Run(w1,100);Run(w2,100);
        var one=w1.Replay().actions.Where(a=>a.seat==0).ToArray();
        var two=w2.Replay().actions.Where(a=>a.seat==0).ToArray();
        Check(System.Text.Json.JsonSerializer.Serialize(one,JSON)==System.Text.Json.JsonSerializer.Serialize(two,JSON),"AI reacted to units outside fog");
        Check(one.All(a=>a.cmd.op!=Op.Attack),"blind targeting");
    }

    private static void CasualtyTest()
    {
        var w=Open();
        int live=Find(w,0,Kind.Guard),lost=Find(w,0,Kind.Scout),dep=Find(w,0,Kind.Depot);
        int enemy=Find(w,1,Kind.Guard),lostEnemy=Find(w,1,Kind.Scout);
        w.Get(lost).pendingDamage=9999;
        w.Get(dep).pendingDamage=9999;
        w.Get(lostEnemy).pendingDamage=9999;
        Run(w,2);
        Cmd Move(params int[] ids)=>new Cmd{ids=ids,op=Op.Move,x=19,z=16};
        var invalid=w.Submit(0,Move(live,int.MaxValue));
        Check(invalid!=""&&w.Submit(0,Move(live,enemy))==invalid&&w.Submit(0,Move(live,lostEnemy))==invalid,
              "unauthorized IDs expose status");
        Deny(w,Move(live,dep));
        Deny(w,Move(live,-1));
        Deny(w,Move(live,0));
        Deny(w,Move(live,lost,lost));
        Deny(w,Move(lost));
        Check(w.Get(live).idle,"invalid set mutated surviving unit");
        var cmd=Move(lost,live);
        Send(w,cmd);
        Check(cmd.ids.Length==2&&cmd.ids[0]==lost,"caller-owned command changed");
        Run(w,90);
        Check(w.Get(live).cx==19&&w.Get(live).cz==16&&w.Get(live).idle,"in-flight casualty blocked movement");
    }

    private static void ContactTest()
    {
        var w=new World(new MatchConfig{map=2,seats=new[]{new Seat{team=0},new Seat{team=1},new Seat{team=2}}});
        var outpost=w.Spawn(1,Kind.Spire,34,17);
        var observed=w.Spawn(2,Kind.Guard,39,17);
        w.Spawn(0,Kind.Scout,24,17);
        Run(w,1);
        var first=w.View(0);
        Check(first.Find(outpost.id).id!=0&&first.Find(observed.id).id==0,"bad hidden observer setup");
        while(w.Tick<10&&outpost.lastAction<0)w.Step();
        Check(outpost.lastAction==w.Tick&&observed.lastHit==w.Tick,"primary contact missing");
        var hit=w.View(2);
        Check(hit.Find(outpost.id).target==observed.id,"visible contact not emitted");
        Check(w.View(0).Find(outpost.id).target==0,"hidden victim leaked");
        Check(w.View(1).Find(outpost.id).target==0&&w.View(-1).Find(outpost.id).target==0,"rally overwritten");
        w.Spawn(0,Kind.Scout,39,13);
        Run(w,1);
        Check(w.View(0).Find(observed.id).id>0&&w.View(0).Find(outpost.id).target==0,"contact disclosed retrospectively");
        Run(w,1);
        Check(w.View(2).Find(outpost.id).target==observed.id,"early contact expiration");
        Run(w,1);
        var expired=FrameCodec.Decode(FrameCodec.Encode(w.View(2),hit),hit);
        Check(expired.Find(outpost.id).target==0,"stale contact survived delta");
        while(w.Tick<30&&outpost.lastAction!=w.Tick)w.Step();
        Check(w.View(0).Find(outpost.id).target>0,"visible third party contact missing");
        observed.pendingDamage=9999;
        Run(w,1);
        Check(w.View(0).Find(outpost.id).target==0,"removed target retained");
    }

    private static void AdaptationTest()
    {
        var w=Open(0,3,0,4000);
        w.Spawn(0,Kind.Workshop,16,10);
        w.Spawn(0,Kind.Yard,11,6);
        var left=w.Spawn(1,Kind.Bastion,22,10);
        var right=w.Spawn(1,Kind.Bastion,22,12);
        Run(w,44);
        Check(w.Replay().actions.Any(a=>a.seat==0&&a.cmd?.op==Op.Train&&a.cmd.kind==Kind.Lancer),
            "observed heavy units did not influence training");
        left.pendingDamage=right.pendingDamage=9999;
        w.Spawn(1,Kind.Glider,22,11);
        Run(w,100);
        Check(w.Replay().actions.Any(a=>a.tick>44&&a.seat==0&&a.cmd?.op==Op.Train&&a.cmd.kind==Kind.Weaver),
            "did not change production after observing air units");
        Check(w.View(0).players[0].credits==4000+w.View(0).players[0].gathered-w.View(0).players[0].spent,
            "adaptive production bypassed budget");
    }

    private static void LastFacilityTest()
    {
        var w=Open(0,0,0,680);
        InfantryAccess(w,stopMining:true);
        Send(w,new Cmd{op=Op.Build,kind=Kind.Yard,x=11,z=6});
        foreach(var e in w.View(0).entities)
            if(e.owner==0&&e.kind!=Kind.Core&&e.kind!=Kind.Yard)w.Get(e.id).pendingDamage=9999;
        Run(w,180);
        Check(w.View(0).players[0].credits==80&&w.View(0).players[0].units==0,"bad depleted scenario");
        w.SetAI(0,2);
        Run(w,1150);
        var p=w.View(0).players[0];
        Check(w.Replay().actions.Any(a=>a.cmd?.op==Op.Sell),"last facility was never sold to recover harvesters");
        Check(p.gathered>0&&p.credits==680+p.gathered-p.spent,"last sale did not restore lawful income");
    }

    private static void StableIdTest()
    {
        // The client linearly merges adjacent snapshots to carry interpolation
        // poses forward. A newly visible entity can have a smaller ID than any
        // of its neighbours. Its array index is never a reusable identity.
        var world=World.Benchmark(250,50);
        world.MaintainBenchmark=true;
        var exact=new Snapshot();
        var pooled=new Snapshot();
        var previous=new Snapshot[9];
        int frames=0,ids=0,changedIndex=0,added=0,lost=0;
        for(int n=0;n<32;n++)
        {
            Run(world,10);
            for(int seat=-1;seat<8;seat++)
            {
                var before=previous[seat+1];
                var direct=world.View(seat);
                world.FillView(seat,exact);
                world.FillNetworkView(seat,pooled);
                var decoded=FrameCodec.Decode(FrameCodec.Encode(pooled,before),before);
                int count=direct.EntityCount;
                Check(count==exact.EntityCount&&count==pooled.EntityCount&&count==decoded.EntityCount,"inconsistent entity counts");
                Check(exact.entities.Length==count&&decoded.entities.Length==count&&pooled.entities.Length>=count,"view capacity mismatch");
                int last=0,k=0;
                for(int i=0;i<count;i++)
                {
                    var e=direct.entities[i];
                    int id=e.id;
                    Check(id>last&&id==exact.entities[i].id&&id==pooled.entities[i].id&&id==decoded.entities[i].id,"IDs out of order");
                    Check(pooled.Find(id).owner==e.owner&&decoded.Find(id).id==id&&exact.Find(id).kind==e.kind,"binary search mismatch");
                    if(seat>=0&&seat!=e.owner)Check(decoded.entities[i].queue==null,"stale foreign queue");
                    if(before!=null)
                    {
                        while(k<before.EntityCount&&before.entities[k].id<id){k++;lost++;}
                        if(k<before.EntityCount&&before.entities[k].id==id)
                        {
                            Check(before.entities[k].owner==e.owner,"retained identity changed owner");
                            if(k!=i)changedIndex++;
                            k++;
                        }
                        else added++;
                    }
                    ids++;last=id;
                }
                if(before!=null)lost+=before.EntityCount-k;
                for(int i=count;i<pooled.entities.Length;i++)
                    Check(pooled.entities[i].id==0&&pooled.entities[i].queue==null,"stale pooled identity");
                previous[seat+1]=decoded;
                frames++;
            }
        }
        Check(changedIndex>0&&added>0&&lost>0,"no visibility or roster changes during sorted merge");
        Console.WriteLine($"sorted snapshots={frames} identities={ids} shifted={changedIndex} appeared={added} disappeared={lost}");
    }

    private static void PooledViewTest()
    {
        var w=World.Benchmark(1000,200);
        var target=new Snapshot();
        Snapshot old=null,previous=null;
        int reduced=0;
        for(int i=0;i<25;++i)
        {
            Run(w,4);
            var standard=w.View(0);
            w.FillNetworkView(-1,target);
            w.FillNetworkView(0,target);
            Check(target.EntityCount==standard.entities.Length,"network count mismatch");
            Check(target.entities.Skip(target.EntityCount).All(e=>e.id==0&&e.queue==null),"network tail exposed");
            Check(FrameCodec.Encode(standard).SequenceEqual(FrameCodec.Encode(target)),"network full mismatch");
            var bytes=FrameCodec.Encode(target,previous);
            Check(bytes.SequenceEqual(FrameCodec.Encode(standard,old)),"network delta mismatch");
            var decoded=FrameCodec.Decode(bytes,previous);
            Check(decoded.entities.Length==target.EntityCount&&FrameCodec.Encode(decoded).SequenceEqual(FrameCodec.Encode(standard)),"network decode mismatch");
            if(previous!=null&&target.EntityCount<previous.EntityCount)reduced++;
            old=standard;
            (previous,target)=(target,previous??new Snapshot());
        }
        var all=w.View(-1);
        Check(reduced>0&&w.Gathered==all.players.Sum(p=>p.gathered)&&w.Produced==all.players.Sum(p=>p.produced),"missing shrink or wrong totals");
    }
}
