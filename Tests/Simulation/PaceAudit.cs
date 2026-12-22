using Tide.Sim;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

internal static partial class Program
{
    // A mirrored player script is deliberately separate from the production AI.
    // It uses only its own filtered snapshot and the public, opposite port.
    private sealed class PacePilot
    {
        private static readonly Kind[] Deck={Kind.Guard,Kind.Lancer,Kind.Guard,Kind.Mender,Kind.Guard,Kind.Lancer};
        internal readonly int seat,route,x,z,goalX,goalZ;
        internal readonly bool timed;
        private readonly Snapshot view=new();
        private readonly List<int> ready=new();
        internal int yardReady=-1,labAt=-1,researchAt=-1,firstOrder=-1,firstWave=-1,waveSize,waves,orders,trained,denials;
        private int lastWave=-10000;
        internal int lowPower,yardSeconds,productionBlocked,queuedSeconds,waitingForFunds,commandTicks;

        internal PacePilot(World w,int s,int tech,bool clock)
        {
            seat=s;route=tech;timed=clock;
            var core=w.View(s).entities.Single(e=>e.owner==s&&e.kind==Kind.Core);
            x=(int)core.x;z=(int)core.z;
            goalX=w.Map.width-1-x;goalZ=w.Map.height-1-z;
        }
        private bool Command(World w,Cmd cmd)
        {
            cmd.tick=w.Tick;
            string error=w.Submit(seat,cmd);
            if(error!=""){denials++;return false;}
            orders++;
            return true;
        }
        internal void Think(World w)
        {
            int tick=w.Tick;
            if(tick%World.Hz!=0||w.Ended)return;
            w.FillNetworkView(seat,view);
            var p=view.players[seat];
            if(p.eliminated)return;
            commandTicks++;
            if(p.power<p.used)lowPower++;
            EntityState yard=default,lab=default,barracks=default;
            ready.Clear();
            for(int i=0;i<view.EntityCount;i++)
            {
                var e=view.entities[i];
                if(e.owner!=seat)continue;
                if(e.kind==Kind.Yard)yard=e;
                else if(e.kind==Kind.Barracks)barracks=e;
                else if(e.kind==Kind.Lab)lab=e;
                else if(e.idle&&e.kind is Kind.Guard or Kind.Lancer or Kind.Mender)ready.Add(e.id);
            }
            if(yard.progress==1000)
            {
                if(yardReady<0)yardReady=tick;
                yardSeconds++;
                if(yard.blocked)productionBlocked++;
                if(yard.queue?.Length>0)queuedSeconds++;
            }
            int funds=p.credits;
            if(route!=0&&labAt<0&&lab.id==0&&yard.progress==1000)
            {
                int dx=x<=w.Map.width/2?1:-1,dz=z<=w.Map.height/2?1:-1;
                int lx=x+5*dx,lz=z-5*dz;
                if(Rules.CanBuild(w.Map,view,Kind.Lab,lx,lz)==""&&Command(w,new Cmd{op=Op.Build,kind=Kind.Lab,x=lx,z=lz}))
                {
                    labAt=tick;funds-=Catalog.Get(Kind.Lab).cost;
                }
            }
            if(route!=0&&p.tech==0&&researchAt<0&&lab.progress==1000&&funds>=Catalog.ResearchCost&&p.power>=p.used)
            {
                if(Command(w,new Cmd{op=Op.Research,index=route,ids=new[]{lab.id}}))
                {
                    researchAt=tick;funds-=Catalog.ResearchCost;
                }
            }
            Kind next=Deck[trained%Deck.Length];
            var producer=Catalog.Get(next,p.faction).producer==Kind.Barracks?barracks:yard;
            if(producer.progress==1000&&!producer.blocked&&(producer.queue?.Length??0)<2)
            {
                int hold=route!=0&&researchAt<0?Catalog.ResearchCost:0;
                if(funds<Catalog.Get(next,p.faction).cost+hold)waitingForFunds++;
                else if(Rules.CanTrain(view,producer.id,next)==""&&
                    Command(w,new Cmd{op=Op.Train,ids=new[]{producer.id},kind=next}))
                {
                    trained++;
                    if(firstOrder<0)firstOrder=tick;
                }
            }
            // One doctrine stages waves on a common clock. The other advances
            // whenever the same number of ready units is available to that seat.
            int threshold=waves==0?10:7;
            bool launch=timed?tick>=60*World.Hz&&tick%(20*World.Hz)==0&&ready.Count>=3:
                ready.Count>=threshold&&tick-lastWave>=7*World.Hz;
            if(!launch)return;
            int[] ids=timed?ready.ToArray():ready.Take(threshold).ToArray();
            if(!Command(w,new Cmd{op=Op.AttackMove,x=goalX,z=goalZ,ids=ids}))return;
            if(firstWave<0){firstWave=tick;waveSize=ids.Length;}
            lastWave=tick;waves++;
        }
    }

    private sealed class PaceTrace
    {
        internal readonly int x,z,gx,gz;
        internal int firstFire=-1,firstHit=-1,firstLoss=-1,firstCross=-1,approach=-1,firstCoreHit=-1;
        internal int motionTicks,waitTicks,stuckTicks,maxWait,overlapPairs,activeSoldiers,workerTicks,workerIdle,workerStuck;
        internal int fired,repaired,baseHits,firstContactForce,train30=-1,train60=-1,collected30=-1,collected60=-1;
        private readonly World.Actor home;
        private readonly List<World.Actor> mobile=new();
        private readonly List<int> waits=new();
        private readonly Dictionary<int,int> cells=new();
        internal PaceTrace(World w,int s)
        {
            home=w.Get(Find(w,s,Kind.Core));
            x=home.cx;z=home.cz;gx=w.Map.width-1-x;gz=w.Map.height-1-z;
        }
        internal void Add(World.Actor a)
        {
            if(a.d.building||a.kind==Kind.Scout)return;
            mobile.Add(a);waits.Add(0);
        }
        internal void Track(World w)
        {
            int tick=w.Tick;
            if(home.lastHit==tick)
            {
                if(firstCoreHit<0)firstCoreHit=tick;
                baseHits++;
            }
            cells.Clear();
            int live=0;
            for(int i=0;i<mobile.Count;i++)
            {
                var a=mobile[i];
                if(!a.alive)
                {
                    if(firstLoss<0&&a.kind!=Kind.Harvester)firstLoss=tick;
                    continue;
                }
                if(a.kind==Kind.Harvester)
                {
                    workerTicks++;
                    if(a.idle)workerIdle++;
                    if(a.stuck>0)workerStuck++;
                    continue;
                }
                live++;activeSoldiers++;
                if(!a.d.air)
                {
                    int k=a.cz*w.Map.width+a.cx;
                    int seen=cells.GetValueOrDefault(k);overlapPairs+=seen;cells[k]=seen+1;
                }
                if(a.lastAction==tick)
                {
                    if(a.d.damage>0){fired++;if(firstFire<0)firstFire=tick;}
                    else if(a.kind==Kind.Mender)repaired++;
                }
                if(firstHit<0&&a.lastHit==tick)firstHit=tick;
                int dx=a.cx-x,dz=a.cz-z,bx=a.cx-gx,bz=a.cz-gz;
                int remaining=bx*bx+bz*bz;
                if(firstCross<0&&remaining<=dx*dx+dz*dz)firstCross=tick;
                if(approach<0&&remaining<=16*16)approach=tick;
                bool moving=a.order.op==Op.AttackMove&&a.victim==0&&a.lastAction!=tick;
                if(moving)
                {
                    motionTicks++;
                    if(a.stuck>0)stuckTicks++;
                }
                if(moving&&a.stepStartX==a.x&&a.stepStartZ==a.z)
                {
                    waitTicks++;
                    maxWait=Math.Max(maxWait,++waits[i]);
                }
                else waits[i]=0;
            }
            if(firstHit==tick||firstFire==tick)
                if(firstContactForce==0)firstContactForce=live;
            if(tick==30*World.Hz||tick==60*World.Hz)
            {
                var p=w.View(home.owner).players[home.owner];
                if(tick==30*World.Hz){train30=p.produced;collected30=p.gathered;}
                else{train60=p.produced;collected60=p.gathered;}
            }
        }
        internal string Fields(PacePilot p)
        {
            static double S(int tick)=>tick<0?-1:tick/(double)World.Hz;
            static double Ratio(int n,int denominator)=>100d*n/Math.Max(1,denominator);
            return $"{S(p.yardReady):F2},{S(p.labAt):F2},{S(p.researchAt):F2},{S(p.firstOrder):F2},{S(p.firstWave):F2},{p.waveSize},{p.waves},{p.orders},{p.denials},{p.trained},{p.yardSeconds},{p.productionBlocked},{p.queuedSeconds},{p.waitingForFunds},{p.lowPower},{train30},{train60},{collected30},{collected60},{S(firstCross):F2},{S(approach):F2},{S(firstFire):F2},{S(firstHit):F2},{S(firstLoss):F2},{S(firstCoreHit):F2},{firstContactForce},{fired},{repaired},{baseHits},{motionTicks},{waitTicks},{Ratio(waitTicks,motionTicks):F3},{maxWait},{Ratio(stuckTicks,motionTicks):F3},{overlapPairs},{Ratio(overlapPairs,activeSoldiers):F3},{Ratio(workerStuck,workerTicks):F3},{Ratio(workerIdle,workerTicks):F3}";
        }
    }

    private static void PaceAudit(string directory,int timeLimit)
    {
        if(timeLimit<120||timeLimit>1800)throw new ArgumentOutOfRangeException(nameof(timeLimit));
        Directory.CreateDirectory(directory);
        using var stats=new StreamWriter(Path.Combine(directory,"passives.csv"));
        stats.WriteLine("faction,kind,unitHp,price,trainTicks,step128,periodTicks,ordinaryHits,protectedHits,travelCellsPerSec");
        foreach(int faction in new[]{0,1})
        foreach(var k in Catalog.Units)
        {
            var d=Catalog.Get(k,faction);
            var opposing=Catalog.Get(k,1-faction);
            int attack=Catalog.Impact(opposing,d);
            int Hits(int damage)=>!Catalog.CanHit(k,k)||damage<=0?0:(d.hp+damage-1)/damage;
            stats.WriteLine($"{faction},{k},{d.hp},{d.cost},{d.ticks},{d.step},{d.cooldown},{Hits(attack)},{Hits(attack*88/100)},{d.speed:F3}");
        }
        using var summary=new StreamWriter(Path.Combine(directory,"matches.csv")){AutoFlush=true};
        using var actions=new StreamWriter(Path.Combine(directory,"sides.csv")){AutoFlush=true};
        using var windows=new StreamWriter(Path.Combine(directory,"windows.csv"));
        summary.WriteLine("game,map,mode,tech,left,right,ticks,winnerSeat,winnerFaction,damage,gathered,produced,routeRequests,routeCells,deferrals,routeFailures,vision,hash,verified");
        actions.WriteLine("game,map,mode,tech,seat,faction,opponent,winnerSeat,tick,produced,gathered,credits,spent,kills,losses,yardSec,labSec,researchSec,firstQueueSec,firstWaveSec,waveSize,waves,orders,denials,trainOrders,yardSamples,blockedSamples,queuedSamples,lowFundsSamples,lowPowerSamples,train30,train60,money30,money60,crossSec,approachSec,fireSec,hitSec,lossSec,coreHitSec,contactForce,actions,repairs,baseHits,motionTicks,waitTicks,waitPct,maxWaitTicks,stuckPct,overlapPairs,pairsPer100Ticks,workerStuckPct,workerIdlePct");
        windows.WriteLine("game,seat,tick,gathered,credits,produced,kills,losses,units,buildings,tech,waves,shots,repairs,workerStuck,waitTicks,overlapPairs");
        int cases=0,ties=0,denied=0;
        var clock=Stopwatch.StartNew();
        for(int map=0;map<MapData.Names.Length;map++)
        foreach(string mode in new[]{"clock","count"})
        foreach(int tech in new[]{0,1,2})
        foreach(var (left,right) in new[]{(0,1),(1,0),(0,0),(1,1)})
        {
            var cfg=OpenRoster(map,2,0);
            cfg.seats[0].faction=left;cfg.seats[1].faction=right;
            cfg.credits=2200;cfg.timeLimit=timeLimit;
            var w=new World(cfg);
            var pilots=new PacePilot[2];var units=new PaceTrace[2];
            for(int s=0;s<2;s++)
            {
                HarborOrders(w,s,true,true);
                pilots[s]=new PacePilot(w,s,tech,mode=="clock");
                units[s]=new PaceTrace(w,s);
            }
            int registered=0;
            void Register()
            {
                while(registered<w.Spawned)
                {
                    var a=w.Get(++registered);
                    if(a!=null&&a.owner>=0)units[a.owner].Add(a);
                }
            }
            Register();
            int game=++cases;
            var v=new Snapshot();
            while(!w.Ended)
            {
                HarborConstruction(w,0,left);HarborConstruction(w,1,right);
                pilots[0].Think(w);pilots[1].Think(w);
                w.Step();
                units[0].Track(w);units[1].Track(w);
                Register();
                if(w.Tick%(World.Hz*15)!=0&&!w.Ended)continue;
                w.FillNetworkView(-1,v);
                for(int s=0;s<2;s++)
                {
                    var p=v.players[s];
                    var metrics=units[s];
                    Check(p.credits==cfg.credits+p.gathered-p.spent&&p.credits>=0,"pace ledger mismatch");
                    windows.WriteLine($"{game},{s},{w.Tick},{p.gathered},{p.credits},{p.produced},{p.kills},{p.losses},{p.units},{p.buildings},{p.tech},{pilots[s].waves},{metrics.fired},{metrics.repaired},{metrics.workerStuck},{metrics.waitTicks},{metrics.overlapPairs}");
                }
            }
            var record=w.Replay();
            var player=new ReplayPlayer(record);
            while(player.Step()){}
            int victor=w.Winner<0?-1:cfg.seats[w.Winner].faction;
            if(victor<0)ties++;
            summary.WriteLine($"{game},{map},{mode},{tech},{left},{right},{w.Tick},{w.Winner},{victor},{w.Damage},{w.Gathered},{w.Produced},{w.RouteRequests},{w.RouteCells},{w.DeferredRoutes},{w.Deadlocks},{w.VisionUpdates},{record.hash},{player.Verified}");
            for(int s=0;s<2;s++)
            {
                var p=v.players[s];
                actions.WriteLine($"{game},{map},{mode},{tech},{s},{p.faction},{v.players[1-s].faction},{w.Winner},{w.Tick},{p.produced},{p.gathered},{p.credits},{p.spent},{p.kills},{p.losses},{units[s].Fields(pilots[s])}");
                denied+=pilots[s].denials;
            }
            if(!player.Verified||game%24==1||w.Winner<0&&ties<4)
            {
                using var gzip=new GZipStream(File.Create(Path.Combine(directory,$"game-{game:D3}.json.gz")),CompressionLevel.Fastest);
                JsonSerializer.Serialize(gzip,record,JSON);
            }
            Check(player.Verified,"pace replay mismatch");
            if(game%24==0)Console.WriteLine($"map={map} played={cases} ties={ties} denials={denied} elapsed={clock.Elapsed.TotalSeconds:F2}s");
        }
        Console.WriteLine($"verified={cases} ties={ties} denied={denied} seconds={clock.Elapsed.TotalSeconds:F2}");
    }
}
