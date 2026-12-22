using Tide.Sim;
using System.Diagnostics;

internal static partial class Program
{
    // This is a measurement-only fixture. No AI receives the omniscient board.
    // All seats receive the same mirrored, legal starting orders when enabled.
    private static MatchConfig OpenRoster(int map,int n,int faction)
    {
        return new MatchConfig{map=map,seed=42,credits=1200,timeLimit=240,
            seats=Enumerable.Range(0,n).Select(i=>new Seat{team=i,name="港口 "+i,faction=faction}).ToArray()};
    }

    private static void HarborOrders(World w,int seat,bool addWorkers,bool build)
    {
        var v=w.View(seat);
        var core=v.entities.Single(e=>e.owner==seat&&e.kind==Kind.Core);
        var depot=v.entities.Single(e=>e.owner==seat&&e.kind==Kind.Depot);
        var worker=v.entities.First(e=>e.owner==seat&&e.kind==Kind.Harvester);
        int dx=Math.Sign(core.x-depot.x),dz=Math.Sign(worker.z-core.z);
        Check(dx!=0&&dz!=0,"ambiguous deployment orientation");
        if(build)
        {
            Send(w,new Cmd{op=Op.Build,kind=Kind.Turbine,x=core.x+5*dx,z=core.z-dz},seat);
            // Start the next stage on the exact completion step. Different
            // faction clocks are part of this experiment.
        }
        if(addWorkers)
            for(int i=0;i<2;i++)Send(w,new Cmd{op=Op.Train,kind=Kind.Harvester,ids=new[]{core.id}},seat);
    }

    private static void HarborConstruction(World w,int seat,int faction)
    {
        int power=Catalog.Get(Kind.Turbine,faction).ticks;
        int barracks=power+Catalog.Get(Kind.Barracks,faction).ticks;
        if(w.Tick!=power&&w.Tick!=barracks)return;
        var view=w.View(seat);
        var core=view.entities.Single(e=>e.owner==seat&&e.kind==Kind.Core);
        int mid=w.Map.width/2,dx=core.x<=mid?1:-1,dz=core.z<=mid?1:-1;
        if(core.z==mid)dz=-dx;
        bool first=w.Tick==power;
        Send(w,new Cmd{op=Op.Build,kind=first?Kind.Barracks:Kind.Yard,
            x=core.x,z=core.z+(first?5:-5)*dz},seat);
    }

    // A four-neighbour distance between service perimeters on the initial
    // terrain. Buildings and deposits are solid. No transient unit positions or
    // AI plans affect this reference. Runtime movement can use diagonals.
    private static int[] HarborDistances(MapData map,EntityState[] all,int seat,bool open)
    {
        int n=map.width,length=n*map.height;
        var cost=Enumerable.Repeat(-1,length).ToArray();
        var solid=new bool[length];
        var queue=new int[length];
        int head=0,tail=0;
        void Visit(int x,int z,int lengthSoFar)
        {
            if(!map.Walkable(x,z,open))return;
            int cell=z*n+x;
            if(solid[cell]||cost[cell]>=0)return;
            cost[cell]=lengthSoFar;queue[tail++]=cell;
        }
        foreach(var e in all)
        {
            var d=Catalog.Get(e.kind);
            if(!d.building&&e.kind!=Kind.Ore)continue;
            int r=d.size/2;
            for(int z=(int)e.z-r;z<=e.z+r;z++)
            for(int x=(int)e.x-r;x<=e.x+r;x++)solid[z*n+x]=true;
        }
        foreach(var e in all)
        {
            if(e.owner!=seat||(e.kind!=Kind.Core&&e.kind!=Kind.Depot))continue;
            int r=Catalog.Get(e.kind).size/2+1;
            for(int z=(int)e.z-r;z<=e.z+r;z++)
            for(int x=(int)e.x-r;x<=e.x+r;x++)Visit(x,z,0);
        }
        while(head<tail)
        {
            int k=queue[head++],x=k%n,z=k/n,c=cost[k]+1;
            Visit(x-1,z,c);Visit(x,z-1,c);Visit(x+1,z,c);Visit(x,z+1,c);
        }
        return cost;
    }

    private static int LandingDistance(MapData map,int[] cost,EntityState site)
    {
        int radius=Catalog.Get(site.kind).size/2+1;
        int minimum=int.MaxValue;
        for(int z=(int)site.z-radius;z<=site.z+radius;z++)
        for(int x=(int)site.x-radius;x<=site.x+radius;x++)
        {
            if(!map.Inside(x,z))continue;
            int d=cost[z*map.width+x];
            if(d>=0&&d<minimum)minimum=d;
        }
        return minimum==int.MaxValue?-1:minimum;
    }

    private static void OpenGeometry(World w,int n,TextWriter sites,TextWriter distances)
    {
        var map=w.Map;
        var all=w.View(-1).entities;
        var deposits=all.Where(e=>e.kind==Kind.Ore).ToArray();
        var cores=all.Where(e=>e.kind==Kind.Core).OrderBy(e=>e.owner).ToArray();
        var terrain=map.cells;
        int asymmetry=Enumerable.Range(0,terrain.Length).Count(i=>terrain[i]!=terrain[terrain.Length-i-1]);
        bool Opposite(EntityState a,EntityState b)=>a.kind==b.kind&&a.x+b.x==map.width-1&&a.z+b.z==map.height-1;
        int unmatched=deposits.Count(a=>!deposits.Any(b=>Opposite(a,b)));
        // Measure a factory's legal sites from a real, paid infantry opening.
        // The original views remain untouched for all initial resource data.
        var campus=new World(OpenRoster(map.id,n,0));
        for(int s=0;s<n;s++)HarborOrders(campus,s,false,true);
        Run(campus,Catalog.Get(Kind.Turbine).ticks);
        for(int s=0;s<n;s++)HarborConstruction(campus,s,0);
        Run(campus,Catalog.Get(Kind.Barracks).ticks);
        for(int s=0;s<n;s++)
        {
            var view=w.View(s);
            var root=cores[s];
            var opponent=cores.Single(e=>Opposite(e,root));
            var depot=all.Single(e=>e.owner==s&&e.kind==Kind.Depot);
            int mineId=view.entities.First(e=>e.owner==s&&e.kind==Kind.Harvester).target;
            var mine=deposits.Single(e=>e.id==mineId);
            int difference=all.Count(a=>a.owner==s&&!all.Any(b=>b.owner==opponent.owner&&Opposite(a,b)));
            int[] h=HarborDistances(map,all,s,false);
            int[] l=HarborDistances(map,all,s,true);
            int high=0,low=0,known=0,nearestH=int.MaxValue,nearestL=int.MaxValue,minH=-1,minL=-1;
            foreach(var e in deposits)
            {
                int dh=LandingDistance(map,h,e),dl=LandingDistance(map,l,e);
                bool seen=view.Find(e.id).id!=0;
                if(seen)known+=e.hp;
                if(dh>=0&&dh<=15)high+=e.hp;
                if(dl>=0&&dl<=15)low+=e.hp;
                if(e.id==mine.id){minH=dh;minL=dl;}
                else
                {
                    if(dh>=0)nearestH=Math.Min(nearestH,dh);
                    if(dl>=0)nearestL=Math.Min(nearestL,dl);
                }
                distances.WriteLine($"{map.id},{n},{s},{opponent.owner},{e.id},{e.x},{e.z},{e.hp},{e.id==mineId},{seen},{dh},{dl}");
            }
            int Options(Kind kind)
            {
                var projected=kind==Kind.Yard?campus.View(s):view;
                int count=0;
                for(int dz=-23;dz<=23;dz++)
                for(int dx=-23;dx<=23;dx++)
                    if(Rules.CanBuild(map,projected,kind,root.x+dx,root.z+dz)=="")count++;
                return count;
            }
            int F(int x)=>x==int.MaxValue?-1:x;
            sites.WriteLine($"{map.id},{n},{s},{opponent.owner},{root.x},{root.z},{depot.x},{depot.z},{mine.x},{mine.z},{mine.hp},{known},{high},{low},{minH},{minL},{F(nearestH)},{F(nearestL)},{LandingDistance(map,h,opponent)},{LandingDistance(map,l,opponent)},{Options(Kind.Turbine)},{Options(Kind.Yard)},{Options(Kind.Beacon)},{view.fog.Count(t=>t==2)},{difference},{unmatched},{asymmetry}");
            Check(minH>=0&&minL>=0,"starting deposit unreachable at a service perimeter");
        }
    }

    private sealed class PortWorker
    {
        internal readonly World.Actor actor;
        internal int x,z,cargo,wait;
        internal bool removed;
        internal PortWorker(World.Actor unit){actor=unit;x=unit.x;z=unit.z;cargo=unit.cargo;}
    }
    private sealed class PortLane
    {
        internal readonly int seat,homeOre;
        internal readonly World.Actor core,depot;
        internal World.Actor plant;
        internal readonly List<PortWorker> fleet=new();
        internal int delivered,loads,firstIncome=-1,firstAdded=-1,fullCrew=-1,plantReady=-1,lastIncome,longestGap;
        internal int depotEmpty=-1,change=-1,cargoLost,working,idle,away,waiting,maxWait,stuck,collisions,packing;
        internal double distance;
        internal readonly int[] collected=new int[13];
        internal PortLane(World w,int s)
        {
            seat=s;
            var v=w.View(s);
            core=w.Get(v.entities.Single(e=>e.owner==s&&e.kind==Kind.Core).id);
            depot=w.Get(v.entities.Single(e=>e.owner==s&&e.kind==Kind.Depot).id);
            plant=w.Get(v.entities.FirstOrDefault(e=>e.owner==s&&e.kind==Kind.Yard).id);
            homeOre=v.entities.First(e=>e.owner==s&&e.kind==Kind.Harvester).target;
        }
        private static bool Close(World.Actor actor,World.Actor target)
        {
            if(target==null||!target.alive)return false;
            int width=(target.d.size/2+1)*World.U+World.Half;
            return Math.Abs(actor.x-target.x)<=width&&Math.Abs(actor.z-target.z)<=width;
        }
        internal void Observe(World w)
        {
            int t=w.Tick;
            if(plantReady<0&&plant!=null&&plant.ready)plantReady=t;
            if(firstAdded<0&&fleet.Count>=3)firstAdded=t;
            if(fullCrew<0&&fleet.Count>=4)fullCrew=t;
            if(depotEmpty<0&&w.Get(homeOre)==null)depotEmpty=t;
            for(int i=0;i<fleet.Count;i++)
            {
                var state=fleet[i];
                if(state.removed)continue;
                var a=state.actor;
                int dx=a.x-state.x,dz=a.z-state.z;
                distance+=Math.Sqrt((double)dx*dx+(double)dz*dz)/World.U;
                if(state.cargo>0&&a.cargo==0)
                {
                    if(firstIncome<0)firstIncome=t;
                    longestGap=Math.Max(longestGap,t-lastIncome);lastIncome=t;
                    delivered+=state.cargo;loads++;
                }
                if(!a.alive){cargoLost+=a.cargo;state.removed=true;continue;}
                working++;
                if(a.idle)idle++;
                if(a.stuck>0)stuck++;
                if(change<0&&a.order.op==Op.Harvest&&a.order.target!=0&&a.order.target!=homeOre)change=t;
                var harvest=w.Get(a.order.target);
                bool stoppedAtService=a.unloading?Close(a,core)||Close(a,depot):Close(a,harvest);
                bool movingRequest=a.autoGather&&!stoppedAtService&&a.lastAction!=t;
                if(movingRequest)away++;
                if(movingRequest&&dx==0&&dz==0){waiting++;state.wait++;maxWait=Math.Max(maxWait,state.wait);}
                else state.wait=0;
                bool packed=false;
                for(int j=0;j<fleet.Count;j++)
                {
                    var b=fleet[j].actor;
                    if(i==j||!b.alive||a.cx!=b.cx||a.cz!=b.cz)continue;
                    packed=true;
                    if(j<i)collisions++;
                }
                if(packed)packing++;
                state.x=a.x;state.z=a.z;state.cargo=a.cargo;
            }
            if(t%(World.Hz*15)==0&&t/(World.Hz*15)<collected.Length)collected[t/(World.Hz*15)]=delivered;
        }
        internal string Values(int tick)
        {
            static double Sec(int v)=>v<0?-1:v/(double)World.Hz;
            static double Pct(int a,int b)=>100d*a/Math.Max(1,b);
            int unloaded=Math.Max(longestGap,tick-lastIncome);
            return $"{Sec(firstIncome):F2},{Sec(firstAdded):F2},{Sec(fullCrew):F2},{Sec(plantReady):F2},{Sec(depotEmpty):F2},{Sec(change):F2},{Sec(unloaded):F2},{loads},{collected[2]},{collected[4]},{collected[6]},{collected[8]},{collected[12]},{delivered},{cargoLost},{distance:F2},{working},{away},{waiting},{Pct(waiting,away):F3},{maxWait},{Pct(stuck,working):F3},{Pct(idle,working):F3},{collisions},{Pct(packing,working):F3}";
        }
    }

    // Independent one-second samples of each owner's actual public view. The
    // idle marker can reflect exhausted local knowledge, a remembered site or
    // a newly reachable visible mine. Do not count every idle boat as a jam.
    private sealed class CrewAvailability
    {
        internal int samples,workerSeconds,occupied,idle,noKnown,memoryOnly,inSight;
        internal int firstUnknown=-1,firstIdle=-1,noDepositSeconds,fleetEmpty,cargoWaiting;
        internal void Sample(World w,Snapshot view,int seat)
        {
            w.FillNetworkView(seat,view);
            int known=0,visible=0,boats=0,rest=0,unloaded=0;
            for(int i=0;i<view.EntityCount;i++)
            {
                ref var e=ref view.entities[i];
                if(e.kind==Kind.Ore&&e.hp>0)
                {
                    known++;
                    int k=Rules.Snap(e.z)*w.Map.width+Rules.Snap(e.x);
                    if(view.fog[k]==2)visible++;
                }
                if(e.kind!=Kind.Harvester||e.owner!=seat)continue;
                boats++;
                if(e.idle){rest++;if(e.cargo>0)unloaded++;}
            }
            int second=w.Tick/World.Hz;
            samples++;workerSeconds+=boats;occupied+=boats-rest;idle+=rest;
            cargoWaiting+=unloaded;
            if(boats>0&&rest==boats)fleetEmpty++;
            if(rest>0&&firstIdle<0)firstIdle=second;
            if(known==0)
            {
                if(firstUnknown<0)firstUnknown=second;
                noDepositSeconds++;
                noKnown+=rest;
            }
            else if(visible==0)memoryOnly+=rest;
            else inSight+=rest;
        }
        internal string Totals()
        {
            Check(samples==180&&workerSeconds==occupied+idle&&noKnown+memoryOnly+inSight==idle,
                "availability totals differ from the per-seat samples");
            return $"{samples},{workerSeconds},{occupied},{idle},{noKnown},{memoryOnly},{inSight},{firstUnknown},{firstIdle},{noDepositSeconds},{fleetEmpty},{cargoWaiting}";
        }
    }

    private static void OpeningAudit(string directory)
    {
        Directory.CreateDirectory(directory);
        var clock=Stopwatch.StartNew();
        using var mapRows=new StreamWriter(Path.Combine(directory,"sites.csv"));
        using var rangeRows=new StreamWriter(Path.Combine(directory,"distances.csv"));
        using var store=new StreamWriter(Path.Combine(directory,"economy.csv")){AutoFlush=true};
        using var stream=new StreamWriter(Path.Combine(directory,"checkpoints.csv"));
        using var available=new StreamWriter(Path.Combine(directory,"availability.csv"));
        available.WriteLine("map,seats,seat,faction,setup,samples,workerSeconds,occupied,idle,noKnown,memoryOnly,inSight,firstUnknown,firstIdle,noDepositSeconds,fleetIdleSeconds,idleWithCargo");
        mapRows.WriteLine("map,seats,seat,opposite,x,z,depotX,depotZ,mineX,mineZ,initialStock,knownStock,within15High,within15Low,firstHigh,firstLow,nextHigh,nextLow,opponentHigh,opponentLow,turbineSites,yardSites,beaconSites,visibleTiles,unmatchedOwn,unmatchedOre,asymmetricCells");
        rangeRows.WriteLine("map,seats,seat,opposite,id,x,z,stock,home,known,stepsHigh,stepsLow");
        store.WriteLine("map,seats,seat,faction,setup,firstIncomeSec,worker3Sec,worker4Sec,yardSec,emptySec,changeSec,maxGapSec,loads,at30,at60,at90,at120,at180,total,lostCargo,distance,workerTicks,awayTicks,waitTicks,waitPct,maxWaitTicks,stuckPct,idlePct,overlapPairs,packedPct,spent,credits,damage,deferrals,routeFailures,hash,verified");
        stream.WriteLine("map,seats,seat,faction,setup,tick,income,deliveredLoads,credits,produced,oreRemaining,totalCargo,lostCargo,damage,waitTicks,overlapPairs");
        int matches=0,sides=0,cases=0;
        for(int map=0;map<MapData.Names.Length;map++)
        foreach(int n in new[]{2,MapData.Capacities[map]}.Distinct())
        {
            OpenGeometry(new World(OpenRoster(map,n,0)),n,mapRows,rangeRows);
            cases++;
            foreach(int faction in new[]{0,1})
            foreach(string setup in new[]{"two","four","yard"})
            {
                var cfg=OpenRoster(map,n,faction);
                var w=new World(cfg);
                int initialOre=w.View(-1).entities.Where(e=>e.kind==Kind.Ore).Sum(e=>e.hp);
                for(int s=0;s<n;s++)HarborOrders(w,s,setup!="two",setup=="yard");
                var lanes=Enumerable.Range(0,n).Select(s=>new PortLane(w,s)).ToArray();
                var all=new Snapshot();
                var sample=new Snapshot();
                var availability=Enumerable.Range(0,n).Select(_=>new CrewAvailability()).ToArray();
                int registered=0;
                void Register()
                {
                    while(registered<w.Spawned)
                    {
                        var a=w.Get(++registered);
                        if(a!=null&&a.kind==Kind.Harvester)lanes[a.owner].fleet.Add(new PortWorker(a));
                        if(a!=null&&a.kind==Kind.Yard)lanes[a.owner].plant=a;
                    }
                }
                Register();
                for(int t=1;t<=180*World.Hz;t++)
                {
                    w.Step();
                    if(setup=="yard")for(int s=0;s<n;s++)HarborConstruction(w,s,faction);
                    Register();
                    Check(w.Tick==t,"opening audit ended prematurely");
                    foreach(var lane in lanes)lane.Observe(w);
                    if(t%World.Hz==0)for(int s=0;s<n;s++)availability[s].Sample(w,sample,s);
                    if(t%(15*World.Hz)!=0)continue;
                    w.FillNetworkView(-1,all);
                    int ore=0,cargo=0,lost=lanes.Sum(l=>l.cargoLost);
                    for(int i=0;i<all.EntityCount;i++)
                    {
                        var e=all.entities[i];
                        if(e.kind==Kind.Ore)ore+=e.hp;
                        else if(e.kind==Kind.Harvester)cargo+=e.cargo;
                    }
                    Check(ore+cargo+lost+w.Gathered==initialOre,"stock in transit did not balance");
                    foreach(var lane in lanes)
                    {
                        var p=all.players[lane.seat];
                        Check(p.gathered==lane.delivered&&p.credits==cfg.credits+p.gathered-p.spent,"opening delivery ledger mismatch");
                        stream.WriteLine($"{map},{n},{lane.seat},{faction},{setup},{t},{p.gathered},{lane.loads},{p.credits},{p.produced},{ore},{cargo},{lost},{w.Damage},{lane.waiting},{lane.collisions}");
                    }
                }
                var record=w.Replay();
                var replay=new ReplayPlayer(record);
                while(replay.Step()){}
                Check(replay.Verified,"opening controls replay failed");
                foreach(var lane in lanes)
                {
                    var p=all.players[lane.seat];
                    Check(p.gathered>0,"no deposit income during opening");
                    available.WriteLine($"{map},{n},{lane.seat},{faction},{setup},{availability[lane.seat].Totals()}");
                    store.WriteLine($"{map},{n},{lane.seat},{faction},{setup},{lane.Values(w.Tick)},{p.spent},{p.credits},{w.Damage},{w.DeferredRoutes},{w.Deadlocks},{record.hash},{replay.Verified}");
                    sides++;
                }
                matches++;
            }
            Console.WriteLine($"map={map} seats={n} verifiedMatches={matches} sides={sides} elapsed={clock.Elapsed.TotalSeconds:F2}s");
        }
        Console.WriteLine($"geometry={cases} controlledOpenings={matches} seatCases={sides} duration=180s each");
    }
}
