using Tide.Sim;
using System.Text.Json;

internal static partial class Program
{
    private static void OrdersTest()
    {
        var w=Open();
        int a=Find(w,0,Kind.Guard), b=Find(w,1,Kind.Guard), building=Find(w,0,Kind.Core);
        Deny(w,new Cmd{op=Op.Move,ids=new[]{a,b},x=21,z=20});
        Check(w.View(0).Find(a).idle,"mixed selection changed state");
        Deny(w,new Cmd{op=Op.Move,ids=new[]{a,a},x=21,z=20});
        Deny(w,new Cmd{op=Op.Move,ids=new[]{building},x=21,z=20});
        Deny(w,new Cmd{op=Op.Follow,ids=new[]{a},target=b});
        Deny(w,new Cmd{op=Op.Harvest,ids=new[]{a},target=Find(w,-1,Kind.Ore)});
        Send(w,new Cmd{op=Op.Move,ids=new[]{a},x=23,z=21});
        Run(w,140);
        var e=w.View(0).Find(a);
        Check(Math.Abs(e.x-23)<1 && Math.Abs(e.z-21)<1,"point movement");
        Send(w,new Cmd{op=Op.Hold,ids=new[]{a}});
        Run(w,20);
        Check(w.View(0).Find(a).order==Op.Hold,"not holding");
        Send(w,new Cmd{op=Op.Retreat,ids=new[]{a}});
        Run(w,180);
        e=w.View(0).Find(a);
        Check(Math.Abs(e.x-11)<=4 && Math.Abs(e.z-11)<=4,"retreat did not return near base");
        Send(w,new Cmd{op=Op.Patrol,ids=new[]{a},x=19,z=18});
        Run(w,210);
        Check(w.View(0).Find(a).order==Op.Patrol,"patrol not persistent");
        Send(w,new Cmd{op=Op.Stop,ids=new[]{a}});
        Check(w.View(0).Find(a).idle,"stop not instant");
    }

    private static void QueueTest()
    {
        var w=Open();
        int a=Find(w,0,Kind.Scout);
        Send(w,new Cmd{op=Op.Move,ids=new[]{a},x=23,z=22});
        Send(w,new Cmd{op=Op.Move,ids=new[]{a},x=10,z=19,append=true});
        Run(w,150);
        var e=w.View(0).Find(a);
        Check(e.idle && Math.Abs(e.x-10)<1 && Math.Abs(e.z-19)<1,"queue order");
        Send(w,new Cmd{op=Op.Move,ids=new[]{a},x=22,z=23});
        for (int j=0;j<Catalog.CommandLimit;++j)
            Send(w,new Cmd{op=Op.Move,ids=new[]{a},x=22,z=24,append=true});
        Deny(w,new Cmd{op=Op.Move,ids=new[]{a},x=25,z=22,append=true});
        Send(w,new Cmd{op=Op.Stop,ids=new[]{a}});
        Run(w,40);
        Check(w.View(0).Find(a).idle,"stop did not cancel queue");
    }

    private static void BlockedTest()
    {
        var w=Open();
        InfantryAccess(w);
        int yard=Build(w,Kind.Yard,11,6);
        List<int> blockers=new();
        for(int x=8;x<=14;++x)
        for(int z=3;z<=9;++z)
            if(Math.Abs(x-11)==3||Math.Abs(z-6)==3) blockers.Add(w.Spawn(0,Kind.Guard,x,z).id);
        Send(w,new Cmd{op=Op.Train,ids=new[]{yard},kind=Kind.Lancer});
        Run(w,100);
        Check(w.View(0).Find(yard).blocked && w.View(0).players[0].produced==0,"blocked exit");
        Send(w,new Cmd{op=Op.Move,ids=new[]{blockers[0]},x=5,z=5});
        Run(w,30);
        Check(!w.View(0).Find(yard).blocked && w.View(0).players[0].produced==1,"exit unblock");
    }

    private static void VictoryTest()
    {
        var w=Open();
        Send(w,new Cmd{op=Op.Surrender},1);
        Check(w.Ended && w.Winner==0,"surrender not counted");
        Deny(w,new Cmd{op=Op.Surrender},0);
        w=Open();
        w.Get(Find(w,0,Kind.Core)).pendingDamage=10000;
        w.Get(Find(w,1,Kind.Core)).pendingDamage=10000;
        w.Step();
        Check(w.Ended&&w.Winner==-1,"simultaneous defeat should be draw");
        var c=Pair(0,0,0); c.timeLimit=60; c.victory=1;
        w=new World(c);
        w.Get(Find(w,0,Kind.Core)).pendingDamage=10000;
        w.Step();
        Check(!w.Ended,"all-building rule eliminated remaining depot");
        Run(w,1200);
        Check(w.Ended&&w.Winner==-1&&w.Tick==1200,"stalemate clock");
        var teams = new World(new MatchConfig { map=2, seats=new[]{new Seat{team=2},new Seat{team=2},new Seat{team=3}} });
        Send(teams,new Cmd{op=Op.Surrender});
        Check(!teams.Ended,"ally incorrectly eliminated");
        Send(teams,new Cmd{op=Op.Surrender},2);
        Check(teams.Winner==2,"winner not team id");
    }

    private static void TransferTest()
    {
        var w=Open();
        var mine=w.Get(Find(w,-1,Kind.Ore));
        mine.hp=12;
        Run(w,350);
        var v=w.View(0);
        Check(v.Find(mine.id).id==0,"depleted ore still visible");
        Check(v.players[0].gathered>12,"no transfer after exhaustion");
        Check(v.entities.Where(e=>e.kind==Kind.Harvester).All(e=>e.target!=mine.id),"old target retained");
    }

    private static void ReplayTest()
    {
        for(int m=0;m<6;++m)
        {
            var w=Open(m,2,2);
            Run(w,1800);
            var data=JsonSerializer.Deserialize<ReplayData>(JsonSerializer.SerializeToUtf8Bytes(w.Replay(),JSON),JSON);
            var p=new ReplayPlayer(data);
            while(p.Step()){}
            Check(p.Verified,$"map {m} replay mismatch {p.World.StateHash()} vs {w.StateHash()}");
        }
    }

    private static void FramesTest()
    {
        long full=0,delta=0,frames=0;
        for(int map=0;map<6;++map)
        {
            var w=Open(map,2,2);
            var current=w.View(0);
            var bytes=FrameCodec.Encode(current);
            Snapshot previous=FrameCodec.Decode(bytes);
            Check(bytes.SequenceEqual(FrameCodec.Encode(previous)),"full frame mismatch");
            ExpectInvalid(()=>FrameCodec.Decode(bytes[..^1]),"accepted incomplete frame");
            ExpectInvalid(()=>FrameCodec.Decode(bytes,previous),"accepted baseline for full frame");
            ExpectInvalid(()=>FrameCodec.Encode(current,w.View(1)),"cross-seat baseline");
            int i=0;
            while(!w.Ended&&i++<220)
            {
                Run(w,2+i%11);
                current=w.View(0);
                byte[] reference=FrameCodec.Encode(current), compressed=FrameCodec.Encode(current,previous);
                var after=FrameCodec.Decode(compressed,previous);
                Check(reference.SequenceEqual(FrameCodec.Encode(after)),$"delta mismatch map={map} tick={w.Tick}");
                ExpectInvalid(()=>FrameCodec.Decode(compressed),"unrecognized delta baseline");
                ExpectInvalid(()=>FrameCodec.Decode(compressed,current),"accepted wrong tick");
                if(i%5!=0)previous=after;
                full+=reference.Length;delta+=compressed.Length;frames++;
            }
        }
        Console.WriteLine($"frames={frames} full bytes={full} delta bytes={delta} ratio={delta*1.0/full:F3}");
        Check(delta<full,"no compression in ordinary matches");
    }

    private static void ResumeTest()
    {
        var w=Open(1,0,0);
        int s=Find(w,0,Kind.Scout);
        Run(w,2040);
        Send(w,new Cmd{op=Op.Move,ids=new[]{s},x=35,z=35,seq=1});
        Send(w,new Cmd{op=Op.Move,ids=new[]{s},x=9,z=18,seq=2,append=true});
        Run(w,45);
        var data=JsonSerializer.Deserialize<ReplayData>(JsonSerializer.SerializeToUtf8Bytes(w.Replay(),JSON),JSON);
        Check(data.keys.Length>=3,"missing periodic replay checkpoint");
        var restored=World.Restore(data);
        Check(w.StateHash()==restored.StateHash(),"state mismatch at resume");
        Run(w,360);Run(restored,360);
        Check(w.StateHash()==restored.StateHash(),"orders or tide lost after resume");
        var replay=new ReplayPlayer(restored.Replay());
        while(replay.Step()){}
        Check(replay.Verified,"resumed replay incomplete");
        Check(replay.KeyFrame(0).tick==0,"initial checkpoint missing");
        data.keys[1].hash++;
        ExpectInvalid(()=>World.Restore(data),"corrupt checkpoint accepted");
    }

    private static void ControlTest()
    {
        var w=Open();
        Run(w,10);
        int core=Find(w,0,Kind.Core);
        w.SetAI(0,2);
        Deny(w,new Cmd{op=Op.Train,ids=new[]{core},kind=Kind.Harvester,seq=1});
        Run(w,240);
        Check(w.View(0).players[0].spent>0,"AI never took control");
        w.SetAI(0,0);
        Send(w,new Cmd{op=Op.Train,ids=new[]{core},kind=Kind.Harvester,seq=1});
        Run(w,40);
        Send(w,new Cmd{op=Op.Surrender,seq=2});
        var player=new ReplayPlayer(w.Replay());
        while(player.Step()){}
        Check(player.Verified&&player.World.Winner==1,"AI takeover not reproducible");
    }

    private static void TideTest()
    {
        var w=Open(1);
        Run(w,900);
        Check(w.TideOpen,"low tide failed");
        int k=Array.IndexOf(w.Map.cells,TerrainKind.Tide);
        var a=w.Spawn(0,Kind.Scout,k%w.Map.width,k/w.Map.width);
        var b=w.Spawn(0,Kind.Wisp,k%w.Map.width,k/w.Map.width);
        Run(w,500);
        Check(w.View(0).events.Any(e=>e.kind==EventKind.TideWarning),"warning missing");
        Run(w,200);
        Check(!w.TideOpen,"flood failed");
        Check(w.Map.Walkable(a.cx,a.cz),"ground unit stranded");
        Check(w.Map.cells[b.cz*w.Map.width+b.cx]==TerrainKind.Tide,"air unit displaced by tide");
        Check(a.hp==a.d.hp,"evacuation damage");
    }

    private static void PathsTest()
    {
        for(int m=0;m<6;m++)
        {
            var w=Open(m);
            int scout=Find(w,0,Kind.Scout);
            int edge=w.Map.width-20;
            Send(w,new Cmd{op=Op.Move,ids=new[]{scout},x=edge,z=edge});
            int steps=0;
            while(steps++<1200)
            {
                w.Step();
                var a=w.Get(scout);
                Check(a!=null,$"scout unexpectedly lost on map {m}");
                Check(w.Map.Walkable(a.cx,a.cz,w.TideOpen),"stepped on closed cell");
                if(a.idle)break;
            }
            var e=w.View(0).Find(scout);
            Check(Math.Abs(e.x-edge)<5&&Math.Abs(e.z-edge)<5,$"map {m} path failed {e.x},{e.z} vs {edge}");
            Send(w,new Cmd{op=Op.Move,ids=new[]{scout},x=0,z=0});
            Run(w,1000);
            var tail=w.Get(scout);
            Check(tail!=null&&tail.idle,$"unreachable destination stuck on map {m} ({tail?.cx},{tail?.cz}) with {w.Deadlocks} failed paths");
        }
    }

    private static void CrowdTest()
    {
        foreach(int n in new[]{250,500,1000,2000})
        {
            var w=World.Benchmark(n,n/5);
            var v=w.View(-1);
            Check(v.players.Sum(p=>p.units)==n&&v.players.Sum(p=>p.buildings)==n/5,
                $"initial stress roster {n}/{n/5}, actual {v.players.Sum(p=>p.units)}/{v.players.Sum(p=>p.buildings)}");
            Run(w,180);
            Check(w.Damage>0&&w.Movement>0&&w.VisionUpdates>n,"no active combat simulation");
            Check(w.View(-1).players.Sum(p=>p.produced)>0,"stress production blocked");
        }
    }

    private static void AITest()
    {
        var w=Open(0,2);
        Run(w,60);
        Check(w.Replay().actions.All(a=>a.seat!=0||a.cmd.op!=Op.Attack),"AI locked unseen enemy");
        var contact=w.Spawn(1,Kind.Glider,22,11);
        Run(w,40);
        Check(w.Strategy(0)=="回防"||w.Strategy(0)=="防空","AI failed home defense");
        contact.x=32*128;contact.z=32*128;
        Run(w,55);
        Check(w.Strategy(0)=="防空","AI ignored observed air force");
        var w2=Open(0,3);
        var scout=w2.Spawn(0,Kind.Wisp,35,36);
        for(int i=0;i<13;i++)w2.Spawn(1,Kind.Guard,38+i%3,36+i/3);
        Run(w2,20);
        Check(w2.Replay().actions.Any(a=>a.seat==0&&a.cmd.op==Op.Retreat),"AI never disengaged");
    }

    private static void BattleTest()
    {
        var w=Open(0,2,2,1200);
        Run(w,18000);
        Check(w.Ended && w.Winner>=0,"cannot finish starter map");
        Check(w.Damage>0 && w.View(-1).players.All(p=>p.gathered>0&&p.produced>0),"no productive battle");
        Console.WriteLine($"AI battle winner={w.Winner} tick={w.Tick} hash={w.StateHash()}");
    }
}
