using Tide.Sim;
using System.IO.Compression;
using System.Text.Json;
using System.Diagnostics;

internal static partial class Program
{
    // Delay just the message. No synthetic kills, and no authority over allies.
    private static void DelayedOrdersTest()
    {
        var w=World.Benchmark();
        w.MaintainBenchmark=true;
        int accepted=0, stale=0, lost=0;
        var batch=new Cmd[8];
        for(int round=1;round<=33;round++)
        {
            for(int seat=0;seat<batch.Length;seat++)
            {
                var ids=w.View(seat).entities.Where(e=>e.owner==seat&&!Catalog.Get(e.kind).building&&e.kind!=Kind.Harvester)
                    .Select(e=>e.id).ToArray();
                batch[seat]=new Cmd { seq=round,tick=w.Tick,op=Op.AttackMove,ids=ids,x=64+round%7-3,z=60+seat };
            }
            Run(w,3);
            for(int seat=0;seat<batch.Length;seat++)
            {
                int casualties=batch[seat].ids.Count(id=>w.Get(id)==null);
                if(casualties>0)stale++;
                lost+=casualties;
                Send(w,batch[seat],seat);
                accepted++;
                Deny(w,batch[seat],seat);
            }
            Run(w,5);
        }
        Console.WriteLine($"Delay=3 ticks orders={accepted} mixed={stale} casualties={lost} duplicatesRejected={accepted}");
        Check(accepted==264&&stale>0&&w.View(-1).players.All(p=>p.lastSeq==33),"delayed orders did not survive losses");
        Check(w.LivingUnits==w.View(-1).players.Sum(p=>p.units)&&w.LivingBuildings==200,"living totals changed with casualty handling");
    }

    private static void TeamTrials(string dir)
    {
        Directory.CreateDirectory(dir);
        var cases=new (string mode,int map,int count,bool solo,bool coop,int victory)[]
        {
            ("2v2",2,4,false,false,0),("2v2",3,4,false,false,0),
            ("3v3",4,6,false,false,0),("3v3",5,6,false,false,0),
            ("4v4",4,8,false,false,0),("4v4",5,8,false,false,0),
            ("FFA4",2,4,true,false,0),("FFA8",5,8,true,false,0),
            ("coop",2,4,false,true,0),("all-buildings",0,2,false,false,1)
        };
        using var csv=new StreamWriter(Path.Combine(dir,"teams.csv")){AutoFlush=true};
        csv.WriteLine("mode,map,seed,seats,teams,scriptedSeats,victory,winner,ticks,maxInactiveTicks,playersGathered,playersProduced,creditsBalanced,damage,aiSteps,aiMsPerTick,actions,hash,replayVerified");
        int game=0;
        foreach(var item in cases)
        {
            var cfg=new MatchConfig{ map=item.map,seed=12261+game++,credits=1400,timeLimit=1800,victory=item.victory,
                seats=Enumerable.Range(0,item.count).Select(i=>new Seat{
                   team=item.solo?i:i%2,faction=(i+i/2)%2,name="席位 "+(i+1),ai=item.coop?(i%2==0?0:1):2+i/2%2
                }).ToArray() };
            World w=new(cfg);
            long activity=0;
            int last=0, gap=0;
            while(!w.Ended)
            {
                if(item.coop&&w.Tick%World.Hz==0)
                {
                    ScriptedPartner(w,0);
                    ScriptedPartner(w,2);
                }
                w.Step();
                long now=w.VisionUpdates+w.Damage+w.Spawned;
                if(activity!=now){activity=now;last=w.Tick;}
                gap=Math.Max(gap,w.Tick-last);
            }
            var v=w.View(-1);
            var data=w.Replay();
            var player=new ReplayPlayer(data);
            while(player.Step()){}
            int gathering=v.players.Count(p=>p.gathered>0);
            int production=v.players.Count(p=>p.produced>0);
            bool balanced=v.players.All(p=>p.credits==cfg.credits+p.gathered-p.spent&&p.credits>=0);
            var row=$"{item.mode},{item.map},{cfg.seed},{item.count},{(item.solo?item.count:2)},{(item.coop?2:0)},{item.victory},{w.Winner},{w.Tick},{gap},{gathering},{production},{balanced},{w.Damage},{w.StepsAI},{w.TimeAI*1000d/Stopwatch.Frequency/w.Tick:F5},{data.actions.Length},{w.StateHash()},{player.Verified}";
            Console.WriteLine(row);
            csv.WriteLine(row);
            using(var zip=new GZipStream(File.Create(Path.Combine(dir,$"{item.mode}-map{item.map}.json.gz")),CompressionLevel.Optimal))
                JsonSerializer.Serialize(zip,data,JSON);
            Check(player.Verified&&balanced&&w.Damage>0&&gathering==item.count&&production==item.count,"team match failed");
            if(item.coop)
            {
                Check(v.players[0].lastSeq>4&&v.players[2].lastSeq>4,"partners were inactive");
                Check(data.actions.Any(a=>a.seat==0&&a.cmd?.op==Op.Ping),"partner ping missing");
            }
        }
    }

    // Two independent public views submit the same normal API as human players.
    // Both consult visible targets, otherwise scout public starting platforms.
    private static void ScriptedPartner(World w,int seat)
    {
        var v=w.View(seat);
        var p=v.players[seat];
        if(p.eliminated)return;
        int second=w.Tick/World.Hz,seq=p.lastSeq;
        var core=v.entities.FirstOrDefault(e=>e.owner==seat&&e.kind==Kind.Core);
        if(core.id==0)return;
        bool order(Cmd c)
        {
            c.tick=w.Tick;
            c.seq=++seq;
            return w.Submit(seat,c)=="";
        }
        int side=core.x<w.Map.width/2?1:-1;
        if(second==0)
        {
            Check(order(new Cmd{op=Op.Build,kind=Kind.Turbine,x=core.x+5*side,z=core.z-1}),"co-op first building");
            Check(order(new Cmd{op=Op.Ping,x=core.x,z=core.z}),"co-op ping");
        }
        if(second==5)Check(order(new Cmd{op=Op.Build,kind=Kind.Barracks,x=core.x,z=core.z+5}),"co-op barracks");
        if(second==11)Check(order(new Cmd{op=Op.Build,kind=Kind.Yard,x=core.x,z=core.z-5}),"co-op yard");
        if(second%4==0)
        {
            var kind=second%12==0?Kind.Lancer:Kind.Guard;
            var yard=v.entities.FirstOrDefault(e=>e.owner==seat&&e.kind==Catalog.Get(kind,p.faction).producer&&e.progress==1000);
            if(yard.id>0&&Rules.CanTrain(v,yard.id,kind)=="") Check(order(new Cmd{op=Op.Train,kind=kind,ids=new[]{yard.id}}),"co-op training");
        }
        if(second%10!=0)return;
        var ids=v.entities.Where(e=>e.owner==seat&&!Catalog.Get(e.kind).building&&e.kind!=Kind.Harvester).Select(e=>e.id).ToArray();
        if(ids.Length<9)return;
        var seen=v.entities.FirstOrDefault(e=>e.kind==Kind.Core&&v.players[e.owner].team!=p.team);
        int slot=2+second/65%2;
        if(seen.id>0) Check(order(new Cmd{op=Op.Attack,ids=ids,target=seen.id}),"partner targeting");
        else Check(order(new Cmd{op=Op.AttackMove,ids=ids,x=w.Map.spawnX[slot],z=w.Map.spawnZ[slot]}),"partner movement");
    }
}
