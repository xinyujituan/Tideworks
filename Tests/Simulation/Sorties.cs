using Tide.Sim;
using System.Text.Json;

internal static partial class Program
{
    // A reproducible player strategy. No AI controller, hidden observation,
    // predeployment, direct damage, fixture injection or instruction retries.
    private sealed class SortiePilot
    {
        internal int commands,defences,waves,firstLaunch=-1,largest;
        private int nextOrder, trained, lastReceipt, lastIncome;
        private readonly int delay;
        private readonly HashSet<int> forwarded=new();
        internal SortiePilot(int pause) { delay=pause*World.Hz; }

        internal void Decide(World world)
        {
            if(world.Tick<nextOrder)return;
            nextOrder=world.Tick+delay;
            var v=world.View(0);
            var p=v.players[0];
            if(p.eliminated)return;
            var own=v.entities.Where(e=>e.owner==0).ToArray();
            var enemy=v.entities.Where(e=>e.owner==1).ToArray();
            var troops=own.Where(e=>!Catalog.Get(e.kind).building&&e.kind!=Kind.Harvester).ToArray();
            var yards=own.Where(e=>e.kind==Kind.Yard).ToArray();
            var miners=own.Count(e=>e.kind==Kind.Harvester);
            var core=own.FirstOrDefault(e=>e.kind==Kind.Core);
            if(core.id==0)return;
            if(lastIncome!=p.gathered){lastReceipt=v.tick;lastIncome=p.gathered;}
            bool dry=v.tick-lastReceipt>40*World.Hz;

            bool order(Cmd c)
            {
                c.tick=v.tick;
                c.seq=p.lastSeq+1;
                Send(world,c);
                commands++;
                return true;
            }
            bool build(Kind kind,int x,int z)
            {
                if(Rules.CanBuild(world.Map,v,kind,x,z)!="")return false;
                return order(new Cmd{op=Op.Build,kind=kind,x=x,z=z});
            }
            bool train(EntityState b,Kind kind)
            {
                if(Rules.CanTrain(v,b.id,kind)!="")return false;
                return order(new Cmd{op=Op.Train,ids=new[]{b.id},kind=kind});
            }
            if(!own.Any(e=>e.kind==Kind.Turbine)&&build(Kind.Turbine,16,10))return;
            if(!own.Any(e=>e.kind==Kind.Barracks)&&build(Kind.Barracks,11,16))return;
            if(yards.Length==0&&build(Kind.Yard,11,6))return;
            if(!dry&&miners+core.queue.Count(k=>k==Kind.Harvester)<4&&train(core,Kind.Harvester))return;
            if(!own.Any(e=>e.kind==Kind.Spire)&&build(Kind.Spire,18,15))return;
            if(yards.Length==1&&p.credits>=390&&build(Kind.Yard,5,6))return;
            if(own.Any(e=>e.kind==Kind.Spire&&e.hp*2<e.maxHp&&!e.repairing&&e.progress==1000)&&p.credits>20)
            {
                var damaged=own.First(e=>e.kind==Kind.Spire&&e.hp*2<e.maxHp&&!e.repairing&&e.progress==1000);
                if(order(new Cmd{op=Op.Repair,ids=new[]{damaged.id}}))return;
            }
            var target=enemy.FirstOrDefault(e=>e.kind==Kind.Core);
            if(target.id!=0)
            {
                var ids=troops.Where(e=>forwarded.Contains(e.id)&&Catalog.CanHit(e.kind,Kind.Core)&&e.order!=Op.Attack
                    &&Math.Abs(e.x-target.x)<13&&Math.Abs(e.z-target.z)<13).Select(e=>e.id).ToArray();
                if(ids.Length>=2&&order(new Cmd{op=Op.Attack,target=target.id,ids=ids}))return;
            }
            var home=troops.Where(e=>!forwarded.Contains(e.id)).ToArray();
            var threats=enemy.Where(e=>!Catalog.Get(e.kind).building&&e.kind!=Kind.Scout&&e.x<28&&e.z<28).ToArray();
            if(threats.Length>=2)
            {
                var guards=home.Where(e=>e.idle).ToArray();
                if(guards.Length>=2)
                {
                    defences++;
                    if(order(new Cmd{op=Op.AttackMove,x=threats[0].x,z=threats[0].z,ids=guards.Select(e=>e.id).ToArray()}))return;
                }
            }
            int defenders=dry?0:3;
            int minimum=dry?1:waves==0?12:p.losses>p.kills?9:7;
            if(home.Length>=minimum+defenders&&threats.Length<=3)
            {
                int[] group=home.Skip(defenders).Select(e=>e.id).ToArray();
                if(firstLaunch<0)firstLaunch=v.tick;
                largest=Math.Max(largest,group.Length);
                foreach(int unit in group)forwarded.Add(unit);
                waves++;
                if(order(new Cmd{op=Op.AttackMove,ids=group,x=world.Map.spawnX[1],z=world.Map.spawnZ[1]}))return;
            }
            foreach(var yard in yards)
                if(yard.progress==1000&&yard.dx==yard.x&&yard.dz==yard.z&&
                    order(new Cmd{op=Op.Rally,ids=new[]{yard.id},x=16,z=16}))return;
            if(enemy.Any(e=>Catalog.Get(e.kind).air)&&!own.Any(e=>e.kind==Kind.Workshop)&&build(Kind.Workshop,15,20))return;
            var shop=own.FirstOrDefault(e=>e.kind==Kind.Workshop);
            if(shop.id!=0&&own.Count(e=>e.kind==Kind.Weaver)<2&&train(shop,Kind.Weaver))return;
            var lab=own.FirstOrDefault(e=>e.kind==Kind.Lab);
            if(!dry&&p.tech==0&&waves>0&&threats.Length<2&&p.power-p.used>=12)
            {
                if(lab.id==0&&p.credits>=Catalog.Get(Kind.Lab).cost&&build(Kind.Lab,19,10))return;
                if(lab.id!=0&&lab.progress==1000&&p.credits>=Catalog.ResearchCost&&
                    order(new Cmd{op=Op.Research,ids=new[]{lab.id},index=1}))return;
                if(home.Length>=5&&(lab.id==0||lab.progress==1000))return;
            }
            foreach(var yard in own.Where(e=>e.kind==Kind.Barracks||e.kind==Kind.Yard).OrderBy(e=>e.queue.Length))
            {
                if(yard.queue.Length>=3||yard.blocked)continue;
                var kind=trained%8==7?Kind.Mender:trained%4==3?Kind.Lancer:Kind.Guard;
                if(Catalog.Get(kind).producer==yard.kind&&train(yard,kind)){trained++;return;}
            }
            if(p.power-p.used<15&&!own.Any(e=>e.kind==Kind.Turbine&&e.progress<1000)&&build(Kind.Turbine,11,20))return;
            if(own.Count(e=>e.kind==Kind.Spire)<2&&p.credits>400)build(Kind.Spire,15,20);
        }
    }

    private static (World w,SortiePilot pilot) Sortie(int map,int faction,int level,int delay,int seed=42)
    {
        var cfg=Pair(map,0,level,seed);
        cfg.seats[0].faction=faction;
        cfg.seats[1].faction=1-faction;
        cfg.seats[0].name="岸线演练";
        cfg.seats[1].name="领航员";
        cfg.seats[1].style=1;
        cfg.credits=1400;
        cfg.timeLimit=900;
        var w=new World(cfg);
        var pilot=new SortiePilot(delay);
        while(!w.Ended)
        {
            pilot.Decide(w);
            w.Step();
        }
        var final=w.View(-1);
        Check(final.players[0].lastSeq==pilot.commands&&final.players.All(p=>p.credits==cfg.credits+p.gathered-p.spent),
            "invalid command sequence or budget in skirmish");
        return (w,pilot);
    }

    private static void Sorties(string output)
    {
        Directory.CreateDirectory(output);
        using var report=new StreamWriter(Path.Combine(output,"sorties.csv")){AutoFlush=true};
        report.WriteLine("map,faction,difficulty,decisionSeconds,seed,firstGroupSec,waves,largestGroup,defendOrders,commands,commandsPerMinute,produced,kills,losses,winner,durationSec,hash,verified");
        for(int map=0;map<=1;++map)
        for(int faction=0;faction<=1;++faction)
        for(int level=2;level<=3;++level)
        foreach(int delay in new[]{1,2,3})
        {
            var (w,pilot)=Sortie(map,faction,level,delay);
            var p=w.View(0).players[0];
            var data=w.Replay();
            var replay=new ReplayPlayer(data);
            while(replay.Step()){}
            var row=$"{map},{faction},{level},{delay},42,{(pilot.firstLaunch<0?-1:pilot.firstLaunch/20d):F1},{pilot.waves},{pilot.largest},{pilot.defences},{pilot.commands},{pilot.commands*1200d/w.Tick:F1},{p.produced},{p.kills},{p.losses},{w.Winner},{w.Tick/20d:F1},{w.StateHash()},{replay.Verified}";
            Console.WriteLine(row);
            report.WriteLine(row);
            if(w.Winner==0&&delay==2)
                File.WriteAllText(Path.Combine(output,$"map{map}-side{faction}-ai{level}.tide"),JsonSerializer.Serialize(data,JSON));
            Check(replay.Verified,"sortie replay mismatch");
        }
    }
}
