using Tide.Sim;

internal static partial class Program
{
    private static void PortAudit(string directory)
    {
        Directory.CreateDirectory(directory);
        using var positions=new StreamWriter(Path.Combine(directory,"slots.csv"));
        using var traffic=new StreamWriter(Path.Combine(directory,"exits.csv"));
        using var layouts=new StreamWriter(Path.Combine(directory,"layouts.csv")){AutoFlush=true};
        using var inventory=new StreamWriter(Path.Combine(directory,"ore.csv"));
        using var ledgers=new StreamWriter(Path.Combine(directory,"cases.csv"));
        positions.WriteLine("layout,map,seats,teams,seat,team,slot,opposite,x,z,initialStock,knownStock,accessibleHigh,accessibleLow,homeHigh,homeLow,reserveHigh,reserveLow,territoryHigh,territoryLow,unmatched,invalid");
        traffic.WriteLine("layout,map,seats,teams,faction,seat,slot,opposite,kind,ordinal,tick,x,z,sourceX,sourceZ,homeX,homeZ,goalX,goalZ,distance");
        layouts.WriteLine("layout,map,seats,teams,symmetric,oppositePairs,unmatchedOre,unmatchedStart,stock,gapKnown,gapHigh,gapLow,gapHomeHigh,gapHomeLow,gapTerritoryHigh,gapTerritoryLow,initialInvalid");
        inventory.WriteLine("layout,map,seats,teams,id,x,z,home,oppositeId,stock,closestHigh,closestLow,competingHigh,competingLow");
        ledgers.WriteLine("layout,map,seats,teams,faction,seat,slot,opposite,delivered20,spent20,produced20,hash,verified");
        int layout=0,recorded=0,verified=0,departures=0;
        for(int m=0;m<MapData.Names.Length;m++)
        for(int n=2;n<=MapData.Capacities[m];n++)
        foreach(bool teamed in n>=4&&n%2==0?new[]{false,true}:new[]{false})
        {
            int teams=teamed?2:n;
            var cfg=OpenRoster(m,n,0);
            if(teamed)for(int i=0;i<n;i++)cfg.seats[i].team=i%2;
            var port=new World(cfg);
            var map=port.Map;
            int size=map.width;
            var board=port.View(-1).entities;
            var roots=board.Where(a=>a.kind==Kind.Core).OrderBy(e=>e.owner).ToArray();
            var mines=board.Where(a=>a.kind==Kind.Ore).ToArray();
            var deposits=Enumerable.Range(0,n).Select(s=>port.View(s).entities.First(e=>e.owner==s&&e.kind==Kind.Harvester).target).ToArray();
            var slots=roots.Select(a=>Enumerable.Range(0,map.capacity).Single(i=>map.spawnX[i]==a.x&&map.spawnZ[i]==a.z)).ToArray();
            bool Opposite(EntityState e,EntityState other)=>e.kind==other.kind&&e.x+other.x==size-1&&e.z+other.z==size-1;
            var inverse=roots.Select(a=>Array.FindIndex(roots,b=>Opposite(a,b))).ToArray();
            int count=inverse.Count(s=>s>=0)/2;
            bool symmetric=n%2==0&&count*2==n;
            int unmatchedOre=mines.Count(e=>!mines.Any(mirror=>Opposite(e,mirror)));
            int[] known=new int[n],invalid=new int[n],unmatched=new int[n];
            int[,] near=new int[n,2],primary=new int[n,2],backup=new int[n,2];
            double[,] territory=new double[n,2];
            int[,,] routes=new int[mines.Length,n,2];
            layout++;
            for(int s=0;s<n;s++)
            {
                var own=port.View(s);
                known[s]=own.entities.Where(e=>e.kind==Kind.Ore).Sum(e=>e.hp);
                for(int tide=0;tide<=1;tide++)
                {
                    int[] costs=HarborDistances(map,board,s,tide==1);
                    primary[s,tide]=backup[s,tide]=-1;
                    for(int i=0;i<mines.Length;i++)
                    {
                        var e=mines[i];
                        int d=LandingDistance(map,costs,e);
                        routes[i,s,tide]=d;
                        if(d<0)continue;
                        if(d<=15)near[s,tide]+=e.hp;
                        if(e.id==deposits[s])primary[s,tide]=d;
                        else if(backup[s,tide]<0||backup[s,tide]>d)backup[s,tide]=d;
                    }
                    Check(primary[s,tide]>=0,"unreachable start");
                }
                foreach(var e in board.Where(v=>v.owner==s))
                {
                    int r=Catalog.Get(e.kind).size/2;
                    if(inverse[s]>=0&&!board.Any(other=>other.owner==inverse[s]&&Opposite(e,other)))unmatched[s]++;
                    for(int dz=-r;dz<=r;dz++)
                    for(int dx=-r;dx<=r;dx++)
                        if(!map.Walkable((int)e.x+dx,(int)e.z+dz))invalid[s]++;
                    foreach(var other in board)
                    {
                        if(other.id==e.id)continue;
                        var d=Catalog.Get(other.kind);
                        if(!d.building&&d.kind!=Kind.Ore)continue;
                        int gap=r+d.size/2;
                        if(Math.Abs(e.x-other.x)<=gap&&Math.Abs(e.z-other.z)<=gap)invalid[s]++;
                    }
                }
            }
            for(int i=0;i<mines.Length;i++)
            {
                var mine=mines[i];
                int mirrored=mines.FirstOrDefault(e=>Opposite(mine,e)).id;
                int[] closest={-1,-1},competitors={0,0};
                for(int tide=0;tide<=1;tide++)
                {
                    for(int s=0;s<n;s++)
                    {
                        int d=routes[i,s,tide];
                        if(d>=0&&(closest[tide]<0||d<closest[tide]))closest[tide]=d;
                    }
                    if(closest[tide]<0)continue;
                    for(int s=0;s<n;s++)if(routes[i,s,tide]==closest[tide])competitors[tide]++;
                    for(int s=0;s<n;s++)
                        if(routes[i,s,tide]==closest[tide])territory[s,tide]+=mine.hp/(double)competitors[tide];
                }
                inventory.WriteLine($"{layout},{m},{n},{teams},{mine.id},{mine.x},{mine.z},{Array.IndexOf(deposits,mine.id)},{mirrored},{mine.hp},{closest[0]},{closest[1]},{competitors[0]},{competitors[1]}");
            }
            for(int s=0;s<n;s++)
            {
                var core=roots[s];
                int stock=mines.Single(e=>e.id==deposits[s]).hp;
                positions.WriteLine($"{layout},{m},{n},{teams},{s},{cfg.seats[s].team},{slots[s]},{inverse[s]},{core.x},{core.z},{stock},{known[s]},{near[s,0]},{near[s,1]},{primary[s,0]},{primary[s,1]},{backup[s,0]},{backup[s,1]},{territory[s,0]:F3},{territory[s,1]:F3},{unmatched[s]},{invalid[s]}");
                recorded++;
            }
            double Gap(Func<int,double> metric)=>Enumerable.Range(0,n).Where(s=>inverse[s]>=0)
                .Select(s=>Math.Abs(metric(s)-metric(inverse[s]))).DefaultIfEmpty(0).Max();
            layouts.WriteLine($"{layout},{m},{n},{teams},{symmetric},{count},{unmatchedOre},{unmatched.Sum()},{mines.Sum(e=>e.hp)},{Gap(s=>known[s])},{Gap(s=>near[s,0])},{Gap(s=>near[s,1])},{Gap(s=>primary[s,0])},{Gap(s=>primary[s,1])},{Gap(s=>territory[s,0]):F3},{Gap(s=>territory[s,1]):F3},{invalid.Sum()}");
            foreach(int faction in new[]{0,1})
            {
                foreach(var seat in cfg.seats)seat.faction=faction;
                var w=new World(cfg);
                for(int s=0;s<n;s++)HarborOrders(w,s,true,true);
                int registered=w.Spawned;
                var barracks=new EntityState[n];
                var ordinal=new int[n,2];
                for(int tick=1;tick<=20*World.Hz;tick++)
                {
                    w.Step();
                    for(int s=0;s<n;s++)HarborConstruction(w,s,faction);
                    if(tick==Catalog.Get(Kind.Turbine,faction).ticks+Catalog.Get(Kind.Barracks,faction).ticks)
                        for(int s=0;s<n;s++)
                        {
                            barracks[s]=w.View(s).entities.Single(e=>e.kind==Kind.Barracks&&e.owner==s);
                            for(int u=0;u<2;u++)Send(w,new Cmd{op=Op.Train,ids=new[]{barracks[s].id},kind=Kind.Guard},s);
                        }
                    while(registered<w.Spawned)
                    {
                        var unit=w.Get(++registered);
                        if(unit==null||unit.d.building)continue;
                        bool worker=unit.kind==Kind.Harvester;
                        int seat=unit.owner;
                        var source=worker?roots[seat]:barracks[seat];
                        var target=worker?mines.Single(e=>e.id==deposits[seat]):roots[seat];
                        int dx=(int)target.x-unit.cx,dz=(int)target.z-unit.cz;
                        double distance=Math.Sqrt((double)dx*dx+(double)dz*dz);
                        int sequence=++ordinal[seat,worker?0:1];
                        traffic.WriteLine($"{layout},{m},{n},{teams},{faction},{seat},{slots[seat]},{inverse[seat]},{unit.kind},{sequence},{tick},{unit.cx},{unit.cz},{source.x},{source.z},{roots[seat].x},{roots[seat].z},{target.x},{target.z},{distance:F3}");
                        departures++;
                    }
                }
                var replay=w.Replay();
                var verifier=new ReplayPlayer(replay);
                while(verifier.Step()){}
                Check(verifier.Verified,"port replay mismatch");
                var totals=w.View(-1).players;
                for(int s=0;s<n;s++)
                {
                    var p=totals[s];
                    Check(p.produced==4&&p.credits==cfg.credits-p.spent+p.gathered,"controlled departure count or ledger mismatch");
                    ledgers.WriteLine($"{layout},{m},{n},{teams},{faction},{s},{slots[s]},{inverse[s]},{p.gathered},{p.spent},{p.produced},{replay.hash},{verifier.Verified}");
                }
                verified++;
            }
        }
        Console.WriteLine($"layouts={layout} seats={recorded} departures={departures} verified={verified}");
    }
}
