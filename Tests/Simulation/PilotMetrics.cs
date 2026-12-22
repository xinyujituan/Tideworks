using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using Tide.Sim;

internal static partial class Program
{
    // The actual controller finishes first. All telemetry below runs on the
    // recorded commands, without adding a decision or changing a time budget.
    private sealed class PilotObserver
    {
        internal readonly PortLane lane;
        internal readonly PaceTrace traffic;
        private readonly int seat,initialCredits;
        private readonly Snapshot view=new();
        private readonly List<World.Actor> factories=new();
        private int firstConstruction=-1,firstFactory=-1,firstReady=-1,firstQueue=-1,firstResearch=-1;
        private int firstWave=-1,firstSize,sorties,defences,retreats,allTargets,repairs,orders,expansions,scouts;
        private int fourWorkers=-1,trainIdle,trainBlocked,busy,queued,lacking,lowPower,waitResearch;
        private int lastIncursion=-1,firstEnemy=-1,firstDanger=-1,firstEnemyHub=-1,withRoute1,withRoute2;
        private double forward,offset,laneClearance,deliveryDistance;
        private int yardX=-1,yardZ=-1,yardsBuilt,signal,activeWorkers,underpaid,availableSamples;
        private int trainedGuard,trainedLancer,trainedMender,trainedHarvester,trainedAir,trainedSupport,trainedAdvanced;
        private int liveAtLaunch=-1,onOrderAtLaunch=-1,damagedAtLaunch=-1,creditsAtLaunch=-1;
        private bool launchNow;
        internal PilotObserver(World w,int seat,int start)
        {
            this.seat=seat;initialCredits=start;
            lane=new PortLane(w,seat);
            traffic=new PaceTrace(w,seat);
        }
        internal void Register(World.Actor actor)
        {
            if(actor.kind==Kind.Harvester)lane.fleet.Add(new PortWorker(actor));
            if(actor.kind==Kind.Yard||actor.kind==Kind.Barracks)factories.Add(actor);
            traffic.Add(actor);
        }

        private static double Seconds(int t)=>t<0?-1:t/(double)World.Hz;
        private static double Pct(int n,int d)=>100d*n/Math.Max(1,d);
        private static int Delta(int x,int z)=>x*x+z*z;

        private void LocateFactory(World w,Cmd cmd)
        {
            yardX=Rules.Snap(cmd.x);yardZ=Rules.Snap(cmd.z);
            int hx=traffic.x,hz=traffic.z,dx=traffic.gx-hx,dz=traffic.gz-hz;
            int ux=yardX-hx,uz=yardZ-hz;
            double d=Math.Sqrt(Delta(dx,dz));
            forward=(ux*dx+uz*dz)/d;
            offset=Math.Abs(ux*dz-uz*dx)/d;
            var mine=w.Get(lane.homeOre);
            if(mine==null){laneClearance=deliveryDistance=-1;return;}
            dx=mine.cx-lane.depot.cx;dz=mine.cz-lane.depot.cz;
            ux=yardX-lane.depot.cx;uz=yardZ-lane.depot.cz;
            double progress=Math.Clamp((ux*dx+uz*dz)/(double)Delta(dx,dz),0,1);
            double distX=ux-dx*progress,distZ=uz-dz*progress;
            laneClearance=Math.Sqrt(distX*distX+distZ*distZ)-Catalog.Get(Kind.Yard).size/2;
            deliveryDistance=Math.Sqrt(Delta(dx,dz));
        }

        internal void Applied(World w,ReplayAction action)
        {
            var cmd=action.cmd;
            if(cmd==null)return;
            int tick=action.tick;
            orders++;
            switch(cmd.op)
            {
                case Op.Build:
                    if(firstConstruction<0)firstConstruction=tick;
                    if(cmd.kind==Kind.Yard)
                    {
                        yardsBuilt++;
                        if(firstFactory<0){firstFactory=tick;LocateFactory(w,cmd);}
                    }
                    if(cmd.kind==Kind.Beacon||cmd.kind==Kind.Depot)expansions++;
                    break;
                case Op.Train:
                    if(cmd.kind==Kind.Harvester){trainedHarvester++;break;}
                    if(cmd.kind==Kind.Scout){scouts++;break;}
                    if(firstQueue<0)firstQueue=tick;
                    if(cmd.kind==Kind.Guard)trainedGuard++;
                    if(cmd.kind==Kind.Lancer)trainedLancer++;
                    if(cmd.kind==Kind.Mender)trainedMender++;
                    if(Catalog.Get(cmd.kind).air)trainedAir++;
                    if(cmd.kind==Kind.Rook||cmd.kind==Kind.Weaver)trainedSupport++;
                    if(Catalog.Get(cmd.kind).tech!=0)trainedAdvanced++;
                    break;
                case Op.Research:
                    if(firstResearch<0)firstResearch=tick;
                    break;
                case Op.AttackMove:
                    if(Delta(Rules.Snap(cmd.x)-traffic.x,Rules.Snap(cmd.z)-traffic.z)<17*17){defences++;break;}
                    sorties++;
                    if(firstWave<0){firstWave=tick;firstSize=cmd.ids.Length;launchNow=true;}
                    break;
                case Op.Retreat:retreats++;break;
                case Op.Attack:allTargets++;break;
                case Op.Repair:repairs++;break;
            }
        }

        internal void Observe(World w,TextWriter phases,int game)
        {
            int tick=w.Tick;
            lane.Observe(w);
            bool production=false;
            foreach(var plant in factories)
            {
                if(!plant.alive||!plant.ready)continue;
                if(firstReady<0)firstReady=tick;
                production=true;
                busy++;
                if(plant.blocked)trainBlocked++;
                if(plant.queueCount>0)queued++;else trainIdle++;
            }
            if(!launchNow&&tick%World.Hz!=0&&!w.Ended)return;
            w.FillNetworkView(seat,view);
            var p=view.players[seat];
            int live=0,engaged=0,impaired=0,opponents=0,near=0,baseSight=0,miners=0,labs=0,flying=0;
            for(int i=0;i<view.EntityCount;i++)
            {
                var e=view.entities[i];if(e.owner<0)continue;
                var def=Catalog.Get(e.kind);
                if(e.owner==seat)
                {
                    if(e.kind==Kind.Harvester){miners++;continue;}
                    if(e.kind==Kind.Lab&&e.progress==1000)labs++;
                    if(def.building||e.kind==Kind.Scout)continue;
                    live++;
                    if(def.air)flying++;
                    if(!e.idle)engaged++;
                    if(e.hp*2<e.maxHp)impaired++;
                }
                else if(view.players[e.owner].team!=p.team)
                {
                    opponents++;
                    if(e.kind==Kind.Core)baseSight++;
                    if(def.damage>0&&Delta(Rules.Snap(e.x)-traffic.x,Rules.Snap(e.z)-traffic.z)<17*17)near++;
                }
            }
            if(launchNow)
            {
                liveAtLaunch=live;onOrderAtLaunch=engaged;damagedAtLaunch=impaired;
                creditsAtLaunch=p.credits;launchNow=false;
            }
            if(tick%World.Hz!=0&&!w.Ended)return;
            if(miners>=4&&fourWorkers<0)fourWorkers=tick;
            if(opponents>0){if(firstEnemy<0)firstEnemy=tick;signal++;}
            if(near>0)
            {
                if(firstDanger<0)firstDanger=tick;
                lastIncursion=tick;
            }
            if(baseSight>0&&firstEnemyHub<0)firstEnemyHub=tick;
            if(p.tech==1)withRoute1++;
            if(p.tech==2)withRoute2++;
            if(labs>0&&p.tech==0&&p.credits<Catalog.ResearchCost)waitResearch++;
            if(p.power<p.used)lowPower++;
            if(p.credits<Catalog.Get(Kind.Guard).cost&&production)lacking++;
            if(!p.eliminated)
            {
                availableSamples++;
                if(p.credits<Catalog.Get(Kind.Harvester).cost&&miners==0)underpaid++;
            }
            activeWorkers+=miners;
            Check(p.credits==initialCredits+p.gathered-p.spent&&p.credits>=0,"pilot budget drift");
            if(tick%(5*World.Hz)==0||w.Ended)
                phases.WriteLine($"{game},{seat},{tick},{p.credits},{p.gathered},{p.spent},{p.produced},{p.power},{p.used},{p.tech},{p.kills},{p.losses},{miners},{live},{engaged},{impaired},{flying},{opponents},{near},{baseSight},{trainBlocked},{lane.waiting},{traffic.waitTicks},{traffic.overlapPairs},{sorties},{defences},{orders}");
        }

        internal void Finish(World w,TextWriter stream,int game,int round,int style,int silence)
        {
            var p=w.View(seat).players[seat];
            Check(lane.delivered==p.gathered,"replay cargo ledger mismatch");
            var t=traffic;
            var seconds=Seconds;
            var record=new object[]{
                game,round,w.Map.id,style,seat,p.ai,p.faction,w.Winner==p.faction,w.Winner<0,w.Tick,p.gathered,p.spent,p.credits,p.produced,p.kills,p.losses,
                p.tech,withRoute1,withRoute2,waitResearch,seconds(firstConstruction),seconds(firstFactory),seconds(firstReady),seconds(firstQueue),seconds(firstResearch),
                yardX,yardZ,forward,offset,laneClearance,deliveryDistance,yardsBuilt,expansions,orders,scouts,trainedHarvester,trainedGuard,trainedLancer,
                trainedMender,trainedSupport,trainedAir,trainedAdvanced,seconds(firstWave),firstSize,liveAtLaunch,onOrderAtLaunch,damagedAtLaunch,creditsAtLaunch,
                sorties,defences,retreats,allTargets,repairs,seconds(firstEnemy),seconds(firstDanger),seconds(firstEnemyHub),seconds(lastIncursion),signal,
                seconds(t.firstCross),seconds(t.approach),seconds(t.firstFire),seconds(t.firstHit),seconds(t.firstLoss),seconds(t.firstCoreHit),t.firstContactForce,
                t.fired,t.repaired,t.baseHits,t.train30,t.train60,t.collected30,t.collected60,t.motionTicks,t.waitTicks,Pct(t.waitTicks,t.motionTicks),t.maxWait,
                Pct(t.stuckTicks,t.motionTicks),t.overlapPairs,Pct(t.overlapPairs,t.activeSoldiers),seconds(lane.firstIncome),seconds(fourWorkers),seconds(lane.depotEmpty),
                seconds(lane.change),lane.loads,lane.cargoLost,lane.distance,Pct(lane.waiting,lane.away),lane.maxWait,Pct(lane.stuck,lane.working),
                Pct(lane.idle,lane.working),Pct(lane.packing,lane.working),busy,Pct(trainIdle,busy),Pct(trainBlocked,busy),Pct(queued,busy),lacking,lowPower,
                underpaid,availableSamples,activeWorkers/(double)Math.Max(availableSamples,1),seconds(silence)
            };
            static string Field(object value)=>value is double real?real.ToString("F3"):value.ToString();
            stream.WriteLine(string.Join(',',record.Select(Field)));
        }

        internal const string Names=
            "game,round,map,style,seat,level,faction,won,tied,ticks,gathered,spent,credits,produced,kills,losses,"+
            "tech,routeOneSeconds,routeTwoSeconds,lackedScience,buildSec,factoryStartSec,factorySec,firstTrainSec,researchSec,"+
            "yardX,yardZ,forward,offset,laneClearance,deliveryDistance,yards,expansions,orders,scouts,workers,guards,lancers,"+
            "menders,support,air,advanced,firstWaveSec,waveSize,liveAtLaunch,activeAtLaunch,damagedAtLaunch,cashAtLaunch,"+
            "sorties,defences,retreats,focus,repairs,enemySec,dangerSec,enemyCoreSec,lastDangerSec,enemySamples,"+
            "crossSec,approachSec,fireSec,hitSec,lossSec,coreHitSec,contactForce,shots,heals,baseHits,train30,train60,money30,money60,"+
            "motionTicks,waitTicks,waitPct,maxWaitTicks,stuckPct,overlapPairs,pairsPer100Ticks,firstIncomeSec,worker4Sec,depletedSec,"+
            "retargetSec,loads,lostCargo,distance,workerWaitPct,workerMaxWait,workerStuckPct,workerIdlePct,workerPackedPct,"+
            "factoryTicks,idlePct,blockedPct,queuedPct,lowCash,lowPower,economicRisk,samples,meanWorkers,maxSilenceSec";
    }

    private static void PilotMetrics(string directory,int firstRound,int rounds,int style,bool mixed)
    {
        if(firstRound<0||rounds is <1 or >20||style is <0 or >3)throw new ArgumentOutOfRangeException();
        Directory.CreateDirectory(directory);
        var elapsed=Stopwatch.StartNew();
        using var pilots=new StreamWriter(Path.Combine(directory,"pilots.csv")){AutoFlush=true};
        using var phases=new StreamWriter(Path.Combine(directory,"phases.csv"));
        using var games=new StreamWriter(Path.Combine(directory,"games.csv")){AutoFlush=true};
        pilots.WriteLine(PilotObserver.Names);
        phases.WriteLine("game,seat,tick,credits,gathered,spent,produced,power,used,tech,kills,losses,miners,live,engaged,damaged,air,opponents,near,coreSeen,blockedTicks,mineWaitTicks,waitTicks,overlapPairs,sorties,defences,orders");
        games.WriteLine("game,round,map,seed,swap,unionAI,accordAI,winnerFaction,ticks,damage,orders,routeRequests,routeCells,deferrals,routeFailures,hash,verified");
        int game=0;
        for(int round=firstRound;round<firstRound+rounds;round++)
        for(int map=0;map<6;map++)
        for(int gray=2;gray<=3;gray++)
        for(int wind=2;wind<=3;wind++)
        for(int swap=0;swap<=1;swap++)
        {
            if(mixed&&gray==wind)continue;
            int seed=13921+map*101+gray*13+wind*3+round*104729;
            var cfg=Pair(map,gray,wind,seed);
            if(swap==1)Array.Reverse(cfg.seats);
            foreach(var s in cfg.seats)s.style=style;
            var actual=new World(cfg);
            while(!actual.Ended)actual.Step();
            var data=actual.Replay();
            var replay=new ReplayPlayer(data);
            var w=replay.World;
            var engines=new[]{new PilotObserver(w,0,cfg.credits),new PilotObserver(w,1,cfg.credits)};
            int recorded=0,registered=0;
            game++;
            void Read()
            {
                while(registered<w.Spawned)
                {
                    var a=w.Get(++registered);
                    if(a!=null&&a.owner>=0)engines[a.owner].Register(a);
                }
                while(recorded<data.actions.Length&&data.actions[recorded].tick<=w.Tick)
                {
                    var action=data.actions[recorded++];
                    engines[action.seat].Applied(w,action);
                }
            }
            Read();
            while(replay.Step())
            {
                foreach(var p in engines)p.traffic.Track(w);
                Read();
                foreach(var p in engines)p.Observe(w,phases,game);
            }
            Check(replay.Verified&&recorded==data.actions.Length,"telemetry changed replay state");
            games.WriteLine($"{game},{round},{map},{seed},{swap},{gray},{wind},{actual.Winner},{actual.Tick},{actual.Damage},{recorded},{actual.RouteRequests},{actual.RouteCells},{actual.DeferredRoutes},{actual.Deadlocks},{data.hash},{replay.Verified}");
            for(int s=0;s<2;s++)engines[s].Finish(w,pilots,game,round,style,actual.MaxSilence(s));
            if(game%24==0)Console.WriteLine($"verified={game} map={map} round={round} elapsed={elapsed.Elapsed.TotalSeconds:F2}s");
            if(actual.Winner<0||game<=2)
            {
                using var zip=new GZipStream(File.Create(Path.Combine(directory,$"game-{game:D3}.json.gz")),CompressionLevel.Fastest);
                JsonSerializer.Serialize(zip,data,JSON);
            }
        }
    }
}
