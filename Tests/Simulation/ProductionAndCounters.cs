using Tide.Sim;
using System.IO.Compression;
using System.Text.Json;

internal static partial class Program
{
    // Both players build and pay for their facilities. Every item is ordered
    // through the same publicly visible command surface as an online client.
    private static World FullTechnology(int grayRoute,TextWriter rows=null,bool pauseAfterTraining=false)
    {
        var cfg=Pair(0,0,0,7020+grayRoute);
        cfg.credits=10000;
        cfg.timeLimit=480;
        var w=new World(cfg);
        int[] seq={0,0};
        int[] routes={grayRoute,3-grayRoute};
        void Order(int s,Cmd c)
        {
            c.seq=++seq[s];
            c.tick=w.Tick;
            Send(w,c,s);
        }
        int placed=0;
        foreach(Kind kind in new[]{Kind.Turbine,Kind.Barracks,Kind.Yard,Kind.Lab,Kind.Hangar,Kind.Turbine,Kind.Workshop,
            Kind.Relay,Kind.Beacon,Kind.Spire,Kind.Depot})
        {
            for(int s=0;s<2;s++)
            {
                var v=w.View(s);
                var core=v.entities.Single(a=>a.owner==s&&a.kind==Kind.Core);
                bool ordered=false;
                for(int radius=4;radius<=14&&!ordered;radius++)
                for(int z=-radius;z<=radius&&!ordered;++z)
                for(int x=-radius;x<=radius&&!ordered;++x)
                {
                    if(Math.Abs(x)!=radius&&Math.Abs(z)!=radius)continue;
                    float cx=core.x+x*(s==0?1:-1),cz=core.z+z*(s==0?1:-1);
                    if(Rules.CanBuild(w.Map,v,kind,cx,cz)!="")continue;
                    // Leave a service lane around every paid footprint. The
                    // separate blocked-exit tests exercise a sealed campus.
                    if(v.entities.Any(e=>(Catalog.Get(e.kind).building||e.kind==Kind.Ore)&&
                        Math.Max(Math.Abs(e.x-cx),Math.Abs(e.z-cz))<=
                        Catalog.Get(kind).size/2+Catalog.Get(e.kind).size/2+1))continue;
                    Order(s,new Cmd{op=Op.Build,kind=kind,x=cx,z=cz});
                    ordered=true;
                    placed++;
                }
                Check(ordered,$"no legal site for {kind} on faction {s}");
            }
            Run(w,Catalog.Get(kind,0).ticks);
        }
        Check(placed==22&&w.LivingBuildings==26,"missing paid facilities");
        for(int s=0;s<2;s++)
        {
            var v=w.View(s);
            Check(v.players[s].power>=v.players[s].used&&Catalog.Buildings.All(k=>v.entities.Any(e=>e.owner==s&&e.kind==k&&e.progress==1000)),
                "technology campus unpowered or unfinished");
            int lab=v.entities.Single(e=>e.owner==s&&e.kind==Kind.Lab).id;
            Order(s,new Cmd{op=Op.Research,ids=new[]{lab},index=routes[s]});
            Deny(w,new Cmd{op=Op.Research,ids=new[]{lab},index=3-routes[s]},s);
        }
        foreach(var unit in Catalog.Units)
        {
            int[] before=new int[2];
            int[] trainTicks={-1,-1};
            bool[] permitted=new bool[2];
            int active=0;
            for(int s=0;s<2;s++)
            {
                var v=w.View(s);
                var d=Catalog.Get(unit,s);
                int producer=v.entities.Single(e=>e.owner==s&&e.kind==d.producer).id;
                var train=new Cmd{op=Op.Train,ids=new[]{producer},kind=unit};
                before[s]=v.players[s].produced;
                permitted[s]=d.tech==0||d.tech==routes[s];
                Check((Rules.CanTrain(v,producer,unit)=="")==permitted[s],"production preview differs from tech gate");
                if(!permitted[s]){Deny(w,train,s);continue;}
                Order(s,train);
                active++;
            }
            int duration=0;
            while(active>0&&duration<260)
            {
                w.Step();
                duration++;
                for(int s=0;s<2;s++)
                {
                    if(!permitted[s]||trainTicks[s]!=-1)continue;
                    var v=w.View(s);
                    if(v.players[s].produced==before[s])continue;
                    Check(v.entities.Any(e=>e.owner==s&&e.kind==unit),$"trained unit {unit} missing");
                    trainTicks[s]=duration;
                    active--;
                }
            }
            Check(active==0,$"undeliverable production {unit} route={grayRoute} delivered={trainTicks[0]}/{trainTicks[1]}");
            for(int s=0;s<2;s++)
            {
                var d=Catalog.Get(unit,s);
                if(permitted[s])
                    Check(routes[s]==1?trainTicks[s]==d.ticks:trainTicks[s]<d.ticks,"production bonus mismatch");
                rows?.WriteLine($"{s},{routes[s]},{unit},{d.name},{d.producer},{d.cost},{d.ticks},{permitted[s]},{trainTicks[s]}");
            }
        }
        var all=w.View(-1);
        Check(all.players.All(p=>p.produced==11&&p.credits==cfg.credits+p.gathered-p.spent),"full production ledger mismatch");
        if(pauseAfterTraining)return w;
        int startingTick=w.Tick;
        while(!w.Ended&&w.Tick-startingTick<4200)
        {
            if((w.Tick-startingTick)%240==0)
            {
                for(int s=0;s<2;s++)
                {
                    var v=w.View(s);
                    // Both teams field the complete roster above. If the
                    // initial assault stalls, alternate the attacker's side
                    // between the two runs and test paid siege reinforcement
                    // against the standing campus. This is a functional combat
                    // scenario. The symmetric league measures balance.
                    if(w.Tick-startingTick>=720&&s==grayRoute-1)
                        foreach(var unit in new[]{Kind.Rook,Kind.Guard,Kind.Lancer})
                        {
                            var source=v.entities.FirstOrDefault(e=>e.owner==s&&e.kind==Catalog.Get(unit,s).producer);
                            if(source.id==0||source.queue.Length!=0||Rules.CanTrain(w.View(s),source.id,unit)!="")continue;
                            Order(s,new Cmd{op=Op.Train,kind=unit,ids=new[]{source.id}});
                        }
                    var group=v.entities.Where(e=>e.owner==s&&!Catalog.Get(e.kind).building&&e.kind!=Kind.Harvester).Select(e=>e.id).ToArray();
                    if(group.Length==0)continue;
                    var target=v.entities.FirstOrDefault(e=>e.owner==1-s&&e.kind==Kind.Core);
                    if(target.id!=0&&v.entities.Any(e=>e.owner==s&&!Catalog.Get(e.kind).building&&Catalog.CanHit(e.kind,target.kind)))
                        Order(s,new Cmd{op=Op.Attack,ids=group,target=target.id});
                    else Order(s,new Cmd{op=Op.AttackMove,ids=group,x=w.Map.spawnX[1-s],z=w.Map.spawnZ[1-s]});
                }
            }
            w.Step();
        }
        Check(w.Ended&&w.Winner>=0&&w.Damage>0&&w.View(-1).players.All(p=>p.kills>0),$"full technology armies did not resolve {grayRoute} end={w.Ended} damage={w.Damage} produced={w.Produced}");
        var player=new ReplayPlayer(w.Replay());
        while(player.Step()){}
        Check(player.Verified,"full technology replay failed");
        return w;
    }

    private static void TechnologyTest()
    {
        foreach(int route in new[]{1,2})
        {
            var w=FullTechnology(route);
            Console.WriteLine($"Dual tech routes={route}/{3-route} produced={w.Produced} damage={w.Damage} tick={w.Tick} hash={w.StateHash()}");
        }
    }

    private static void TechnologyEvidence(string output)
    {
        Directory.CreateDirectory(output);
        using var rows=new StreamWriter(Path.Combine(output,"technology.csv"));
        rows.WriteLine("faction,route,unit,name,producer,cost,baseTicks,allowed,actualTicks");
        foreach(int route in new[]{1,2})
        {
            var w=FullTechnology(route,rows);
            using var save=new GZipStream(File.Create(Path.Combine(output,$"technology-{route}.json.gz")),CompressionLevel.Optimal);
            JsonSerializer.Serialize(save,w.Replay(),JSON);
            Console.WriteLine($"route={route} totalProduced={w.Produced} damage={w.Damage} winner={w.Winner} hash={w.StateHash()}");
        }
        using var contacts=new StreamWriter(Path.Combine(output,"interactions.csv"));
        contacts.WriteLine("faction,attacker,target,expected,actual");
        InteractionPairs(contacts);
    }

    // Isolated contact fixtures control positions only. Reach, valid target
    // layers, cooldowns, mitigation and effects execute via World's real step.
    private static void InteractionPairs(TextWriter rows=null)
    {
        var cases=new (Kind kind,Kind target,int damage)[]{
            (Kind.Harvester,Kind.Scout,0),(Kind.Scout,Kind.Harvester,13),(Kind.Scout,Kind.Guard,7),
            (Kind.Guard,Kind.Scout,29),(Kind.Guard,Kind.Mender,29),(Kind.Guard,Kind.Guard,19),
            (Kind.Guard,Kind.Glider,0),(Kind.Lancer,Kind.Bastion,49),(Kind.Lancer,Kind.Rook,49),
            (Kind.Lancer,Kind.Guard,26),(Kind.Surge,Kind.Guard,23),(Kind.Mender,Kind.Guard,0),
            (Kind.Bastion,Kind.Yard,58),(Kind.Bastion,Kind.Guard,40),(Kind.Glider,Kind.Guard,17),
            (Kind.Glider,Kind.Wisp,17),(Kind.Wisp,Kind.Guard,0),(Kind.Wisp,Kind.Glider,21),
            (Kind.Tempest,Kind.Bastion,73),(Kind.Tempest,Kind.Yard,73),(Kind.Tempest,Kind.Guard,49),
            (Kind.Tempest,Kind.Glider,0),(Kind.Weaver,Kind.Glider,40),(Kind.Weaver,Kind.Guard,9),
            (Kind.Rook,Kind.Yard,81),(Kind.Rook,Kind.Guard,17)
        };
        for(int s=0;s<2;s++)
        foreach(var pair in cases)
        {
            var w=Open(0);
            var source=w.Spawn(s,pair.kind,28,32);
            var target=w.Spawn(1-s,pair.target,31,32);
            source.cooldown=2;
            int before=target.hp;
            w.Step();
            var cmd=new Cmd{op=Op.Attack,ids=new[]{source.id},target=target.id};
            if(pair.damage==0)Deny(w,cmd,s);
            else Send(w,cmd,s);
            w.Step();
            int actual=before-target.hp;
            rows?.WriteLine($"{s},{pair.kind},{pair.target},{pair.damage},{actual}");
            Check(actual==pair.damage,$"{pair.kind} against {pair.target} expected {pair.damage}, got {actual}");
        }
    }

    private static void CountersTest()
    {
        InteractionPairs();
        for(int s=0;s<2;s++)
        {
            var w=Open(0);
            var support=w.Spawn(s,Kind.Mender,28,32);
            var friend=w.Spawn(s,Kind.Bastion,30,32);
            friend.hp-=60;
            int before=friend.hp;
            Run(w,support.d.cooldown);
            Check(friend.hp-before==(s==0?16:14),"faction sustain mismatch");

            w=Open(0);
            var source=w.Spawn(s,Kind.Surge,28,32);
            var primary=w.Spawn(1-s,Kind.Guard,31,32);
            var adjacent=w.Spawn(1-s,Kind.Guard,31,33);
            var friendly=w.Spawn(s,Kind.Harvester,32,33);
            var above=w.Spawn(1-s,Kind.Glider,32,32);
            source.cooldown=2;
            w.Step();
            Send(w,new Cmd{op=Op.Attack,ids=new[]{source.id},target=primary.id},s);
            w.Step();
            Check(primary.d.hp-primary.hp==23&&adjacent.d.hp-adjacent.hp==11,"resonance did not affect nearby ground target");
            Check(friendly.hp==friendly.d.hp&&above.hp==above.d.hp,"resonance crossed team or air layer");

            w=Open(0);
            var lab=w.Spawn(s,Kind.Lab,8,7);
            Send(w,new Cmd{op=Op.Research,ids=new[]{lab.id},index=1},s);
            var guard=w.Spawn(1-s,Kind.Guard,28,32);
            var armored=w.Spawn(s,Kind.Guard,31,32);
            guard.cooldown=2;
            w.Step();
            Send(w,new Cmd{op=Op.Attack,ids=new[]{guard.id},target=armored.id},1-s);
            w.Step();
            Check(armored.d.hp-armored.hp==16,"defensive technology ignored");

            w=Open(0);
            lab=w.Spawn(s,Kind.Lab,8,7);
            Send(w,new Cmd{op=Op.Research,ids=new[]{lab.id},index=2},s);
            var sprinter=w.Spawn(s,Kind.Guard,28,32);
            int start=sprinter.x;
            Send(w,new Cmd{op=Op.Move,ids=new[]{sprinter.id},x=36,z=32},s);
            Run(w,10);
            int expected=sprinter.d.step+sprinter.d.step*15/100;
            Check(sprinter.x-start==expected*10,"mobility technology ignored");
        }
    }
}
