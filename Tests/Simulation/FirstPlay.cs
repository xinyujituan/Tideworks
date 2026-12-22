using Tide.Sim;
using System.Text.Json;

internal static partial class Program
{
    private static World Opening(bool guided, int delaySeconds, int level, int seed, out int firstDamage, out int firstAttack, int threshold = 3)
    {
        var c=Pair(0,0,level,seed);
        c.credits=guided?2200:1400;
        c.seats[1].style=1;
        c.seats[0].name="指挥官";
        c.seats[1].name="渡鸥";
        c.tutorial=guided;c.victory=1;
        var w=new World(c);
        const int hz=World.Hz;
        int seq=0;
        Cmd human(Op op,Kind k=Kind.None,int[] ids=null,float x=0,float z=0,int target=0)
            => new Cmd { op=op,kind=k,ids=ids,x=x,z=z,target=target,seq=++seq,tick=w.Tick };
        bool accepted(Cmd cmd)=>w.Submit(0,cmd)=="";
        int stage=0,ready=0,lastQueue=0,lastAdvance=0;
        firstDamage=-1;firstAttack=-1;
        var v=w.View(0);
        int delay=delaySeconds*hz;
        while(!w.Ended && w.Tick<900*hz)
        {
            w.Step();
            if(w.Tick%hz!=0)continue;
            w.FillView(0,v);
            if(firstDamage<0 && v.entities.Any(e=>e.owner==0&&Catalog.Get(e.kind).building&&e.lastHit>=0))
                firstDamage=w.Tick;
            if(delaySeconds<0||w.Ended||v.players[0].eliminated)continue;
            if(stage==0&&v.players[0].gathered>0){ready=w.Tick+delay;stage=1;}
            if(w.Tick<ready)continue;
            if(stage==1)
            {
                if(!accepted(human(Op.Build,Kind.Turbine,null,16,10)))continue;
                stage=2;ready=w.Tick+Catalog.Get(Kind.Turbine).ticks+delay;
                continue;
            }
            if(stage==2)
            {
                if(!accepted(human(Op.Build,Kind.Barracks,null,11,16)))continue;
                stage=3;ready=w.Tick+Catalog.Get(Kind.Barracks).ticks+delay;
                continue;
            }
            if(stage==3)
            {
                if(!accepted(human(Op.Build,Kind.Yard,null,11,6)))continue;
                stage=4;ready=w.Tick+Catalog.Get(Kind.Yard).ticks+delay;
                continue;
            }
            if(stage<4)continue;
            if(w.Tick-lastQueue>=12*hz)
            {
                foreach(var kind in new[]{Kind.Guard,Kind.Guard,Kind.Lancer})
                {
                    var field=v.entities.FirstOrDefault(e=>e.owner==0&&e.kind==Catalog.Get(kind).producer&&e.progress==1000);
                    if(field.id!=0&&Rules.CanTrain(w.View(0),field.id,kind)=="")
                        Check(accepted(human(Op.Train,kind,new[]{field.id})),"tutorial producer");
                }
                lastQueue=w.Tick;
            }
            if(stage==4&&v.players[0].produced>0){stage=5;ready=w.Tick+delay;}
            if(stage<5||w.Tick<ready||w.Tick-lastAdvance<15*hz)continue;
            var roster=v.entities.Where(e=>e.owner==0&&!Catalog.Get(e.kind).building&&e.kind!=Kind.Harvester).ToArray();
            if(roster.Length<threshold)continue;
            var objective=v.entities.Where(e=>e.owner==1&&Catalog.Get(e.kind).building).OrderByDescending(e=>e.kind==Kind.Core).FirstOrDefault();
            var ids=roster.Select(e=>e.id).ToArray();
            if(objective.id!=0) accepted(human(Op.Attack,Kind.None,ids,0,0,objective.id));
            else accepted(human(Op.AttackMove,Kind.None,ids,53,53));
            if(firstAttack<0)firstAttack=w.Tick;
            lastAdvance=w.Tick;
        }
        return w;
    }

    private static void FirstPlay(string dir)
    {
        Directory.CreateDirectory(dir);
        using var csv=new StreamWriter(Path.Combine(dir,"first.csv")){AutoFlush=true};
        csv.WriteLine("guided,difficulty,delaySeconds,seed,firstDamageSec,firstAttackSec,winner,durationSec,producedHuman,producedAI,gatheredHuman,gatheredAI,hash,replayVerified");
        for(int mode=0;mode<4;++mode)
        foreach(int reaction in new[]{-1,5,15,30,45})
        {
            bool guided=mode==0;
            int level=Math.Max(1,mode);
            var w=Opening(guided,reaction,level,42,out int hit,out int attack);
            var v=w.View(-1);
            var record=w.Replay();
            var player=new ReplayPlayer(record);
            while(player.Step()){}
            var row=$"{guided},{level},{reaction},42,{(hit<0?-1:hit/20.0):F2},{(attack<0?-1:attack/20.0):F2},{w.Winner},{w.Tick/20.0:F2},{v.players[0].produced},{v.players[1].produced},{v.players[0].gathered},{v.players[1].gathered},{w.StateHash()},{player.Verified}";
            csv.WriteLine(row);
            Console.WriteLine(row);
            Check(player.Verified,"starter replay mismatch");
            if(reaction==15&&w.Winner==0&&mode<=1)
                File.WriteAllText(Path.Combine(dir,guided?"guided-win.tide":"skirmish-win.tide"),JsonSerializer.Serialize(record,JSON));
        }
    }

    private static void Formations(string dir)
    {
        Directory.CreateDirectory(dir);
        using var csv=new StreamWriter(Path.Combine(dir,"formations.csv")){AutoFlush=true};
        csv.WriteLine("threshold,reaction,firstDamageSec,firstAttackSec,winner,durationSec,production,hash");
        foreach(int threshold in new[]{3,8,10,12,14,16})
        foreach(int reaction in new[]{5,15,30})
        {
            var w=Opening(false,reaction,1,42,out int hit,out int attack,threshold);
            var p=w.View(0).players[0];
            var row=$"{threshold},{reaction},{(hit<0?-1:hit/20.0):F2},{(attack<0?-1:attack/20.0):F2},{w.Winner},{w.Tick/20.0:F2},{p.produced},{w.StateHash()}";
            csv.WriteLine(row);
            Console.WriteLine(row);
            if(w.Winner!=0||reaction!=15)continue;
            var data=w.Replay();
            var replay=new ReplayPlayer(data);
            while(replay.Step()){}
            Check(replay.Verified,"unreproducible formation win");
            File.WriteAllText(Path.Combine(dir,$"formation-{threshold}.tide"),JsonSerializer.Serialize(data,JSON));
        }
    }
}
