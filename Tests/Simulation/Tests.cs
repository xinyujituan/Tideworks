using Tide.Sim;
using System.Diagnostics;
using System.Text.Json;

internal static partial class Program
{
    static partial void AddAdvancedTests(List<(string name, Action run)> tests);
    static partial void AddExtendedTests(List<(string name, Action run)> tests);
    static partial void AddPlacementTests(List<(string name, Action run)> tests);

    private static int Test(string[] names)
    {
        var tests = new List<(string name, Action run)>
        {
            ("catalog", CatalogTest), ("maps", MapsTest), ("visibility", VisionTest),
            ("economy", EconomyTest), ("build", BuildTest), ("production", TrainTest),
            ("tech", TechTest), ("power", PowerTest), ("orders", OrdersTest), ("queue", QueueTest),
            ("blocked", BlockedTest), ("victory", VictoryTest), ("transfer", TransferTest),
            ("replay", ReplayTest), ("frames", FramesTest), ("control", ControlTest), ("resume", ResumeTest),
            ("tide", TideTest), ("paths", PathsTest), ("crowd", CrowdTest),
            ("ai", AITest), ("battle", BattleTest)
        };
        AddAdvancedTests(tests);
        AddExtendedTests(tests);
        AddPlacementTests(tests);
        var unknown=names.Where(name=>!tests.Any(t=>t.name==name)).Distinct().ToArray();
        if(unknown.Length!=0)
        {
            Console.Error.WriteLine("Unknown test names: "+string.Join(", ",unknown));
            return 2;
        }
        int count = 0, failed = 0;
        foreach (var t in tests)
        {
            if (names.Length != 0 && !names.Contains(t.name)) continue;
            var timer = Stopwatch.StartNew();
            try { t.run(); Console.WriteLine($"PASS {t.name} {timer.Elapsed.TotalMilliseconds:F1} ms"); }
            catch (Exception e) { Console.WriteLine($"FAIL {t.name} {e}"); failed++; }
            count++;
        }
        Console.WriteLine($"RESULT {count - failed}/{count} passed");
        return failed > 0 || count == 0 ? 1 : 0;
    }

    private static World Open(int map = 0, int level = 0, int foe = 0, int credits = 5000)
    {
        MatchConfig c = Pair(map, level, foe); c.credits = credits;
        return new World(c);
    }

    private static int Find(World w, int seat, Kind k) => w.View(-1).entities.First(e => e.owner == seat && e.kind == k).id;
    private static void Run(World w, int count) { while (count-- > 0 && !w.Ended) w.Step(); }
    private static void Send(World w, Cmd cmd, int seat = 0)
    {
        string problem = w.Submit(seat, cmd);
        Check(problem == "", $"{cmd.op} failed at {w.Tick} {problem}");
    }
    private static void Deny(World w, Cmd cmd, int seat = 0)
    {
        Check(w.Submit(seat, cmd).Length > 0, $"{cmd.op} must be rejected");
    }
    private static int Build(World w, Kind kind, int x, int z)
    {
        Send(w, new Cmd { op = Op.Build, kind = kind, x = x, z = z });
        Run(w,Catalog.Get(kind).ticks);
        return w.View(0).entities.Single(e => e.kind == kind && (int)e.x == x && (int)e.z == z).id;
    }
    // Keep the same budget for tests that intentionally leave only a small
    // emergency reserve. No grant and no test-only build bypass is used.
    private static void InfantryAccess(World w,bool both=false,bool stopMining=false)
    {
        int n=both?2:1;
        for(int s=0;s<n;s++)
        {
            var v=w.View(s);
            if(stopMining)Send(w,new Cmd{op=Op.Stop,ids=v.entities.Where(e=>e.owner==s&&e.kind==Kind.Harvester).Select(e=>e.id).ToArray()},s);
            Send(w,new Cmd{op=Op.Build,kind=Kind.Turbine,x=s==0?16:48,z=s==0?10:54},s);
        }
        Run(w,Catalog.Get(Kind.Turbine).ticks);
        for(int s=0;s<n;s++)Send(w,new Cmd{op=Op.Build,kind=Kind.Barracks,x=s==0?11:53,z=s==0?16:48},s);
        Run(w,Catalog.Get(Kind.Barracks).ticks);
    }
    private static void ExpectInvalid(Action action, string message)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException || e is ArgumentException) { return; }
        throw new Exception(message);
    }

    private static void CatalogTest()
    {
        Check(Catalog.Validate() == "", "catalog broken");
        Check(Catalog.Buildings.Length >= 8 && Catalog.Units.Length >= 10, "content floor");
        foreach (var faction in new[] { 0, 1 })
        {
            Check(Catalog.Units.Where(k => Catalog.Get(k, faction).tech != 2).Count() >= 10, "route 1 count");
            Check(Catalog.Units.Where(k => Catalog.Get(k, faction).tech != 1).Count() >= 10, "route 2 count");
            Check(Catalog.Buildings.Select(k => Catalog.Get(k, faction).name).Distinct().Count() == Catalog.Buildings.Length, "unique structures");
        }
        Check(Catalog.Get(Kind.Core,0).hp > Catalog.Get(Kind.Core,1).hp, "durability advantage");
        Check(Catalog.Get(Kind.Scout,0).speed < Catalog.Get(Kind.Scout,1).speed, "speed advantage");
        Check(!Catalog.CanHit(Kind.Guard, Kind.Glider) && Catalog.CanHit(Kind.Weaver, Kind.Glider), "air layers");
        MatchConfig c = Pair();
        c.seats[0].team = 1; Check(c.Validate() != "", "accept single team");
        c = Pair(); c.map = 25; Check(c.Validate() != "", "accept unknown map");
        c = Pair(); c.credits = 299; Check(c.Validate() != "", "accept invalid economy");
        c = Pair(); c.timeLimit = 30; Check(c.Validate() != "", "accept invalid clock");
    }

    private static void MapsTest()
    {
        for (int m = 0; m < MapData.Names.Length; ++m)
        {
            var map = MapData.Create(m);
            int w = map.width, area = map.cells.Length;
            var seen = new bool[area];
            Queue<int> q = new();
            int start = map.spawnZ[0] * w + map.spawnX[0];
            q.Enqueue(start); seen[start] = true;
            while (q.Count > 0)
            {
                int k = q.Dequeue();
                foreach (int next in new[] { k + 1, k - 1, k + w, k - w })
                {
                    Check((uint)next < area, "walkable boundary");
                    if (seen[next] || !map.Walkable(next % w, next / w)) continue;
                    seen[next] = true;
                    q.Enqueue(next);
                }
            }
            for (int j = 0; j < map.capacity; ++j)
                Check(seen[map.spawnZ[j] * w + map.spawnX[j]], $"permanent route missing on map {m} to spawn {j}");
            Check(map.cells.Contains(TerrainKind.Tide) == map.tidal, "wrong tide flag");
            for (int capacity = 2; capacity <= map.capacity; ++capacity)
            {
                Seat[] seats = Enumerable.Range(0,capacity).Select(i => new Seat { team = i % 2, faction = i % 2 }).ToArray();
                var world = new World(new MatchConfig { map = m, seats = seats });
                var all = world.View(-1);
                Check(all.players.All(p => p.units == 6 && p.buildings == 2), "initial roster");
                var occupied = new HashSet<int>();
                foreach (var e in all.entities)
                {
                    int r = Catalog.Get(e.kind).size / 2;
                    for (int z = (int)e.z - r; z <= (int)e.z + r; ++z)
                    for (int x = (int)e.x - r; x <= (int)e.x + r; ++x)
                    {
                        Check(map.cells[z*w+x] == TerrainKind.Ground, $"spawn over water at {x},{z}, map {m}");
                        Check(occupied.Add(z*w+x), $"overlap map {m} n={capacity} ({x},{z}) {e.kind}");
                    }
                }
                for(int seat=0;seat<capacity;++seat)
                {
                    var opening=all.entities.Where(e=>e.owner==seat&&e.kind is Kind.Scout or Kind.Guard).ToArray();
                    Check(opening.Length==4,"incomplete opening");
                    foreach(var a in opening)
                    foreach(var b in opening)
                        if(a.id!=b.id) Check(Math.Pow(a.x-b.x,2)+Math.Pow(a.z-b.z,2)>=2.2*2.2,"starting units too close");
                    var core=all.entities.First(e=>e.owner==seat&&e.kind==Kind.Core);
                    int sx=core.x<=w/2?1:-1,sz=core.z<=w/2?1:-1;
                    if(core.x==w/2)sx=sz;
                    if(core.z==w/2)sz=-sx;
                    var view=world.View(seat);
                    Check(Rules.CanBuild(map,view,Kind.Turbine,core.x+5*sx,core.z-sz)=="","initial turbine site obstructed");
                    Check(Rules.CanBuild(map,view,Kind.Barracks,core.x,core.z+5*sz).Contains("发电站"),"barracks site or gate");
                    Check(Rules.CanBuild(map,view,Kind.Yard,core.x,core.z-5*sz).Contains("兵营"),"yard site or gate");
                }
                Run(world,260);
                Check(world.View(-1).players.All(p => p.gathered > 0), $"first deposit failed on map {m} x {capacity}");
            }
        }
    }

    private static void VisionTest()
    {
        var w = Open();
        int enemy = Find(w,1,Kind.Core);
        var own = w.View(0);
        Check(own.Find(enemy).id == 0 && own.players[1].credits == 0, "opponent exposed");
        Deny(w,new Cmd { op=Op.Attack, ids=new[]{Find(w,0,Kind.Guard)}, target=enemy });
        Send(w,new Cmd { op=Op.Ping,x=51,z=51 },1);
        Check(w.View(0).events.All(e => e.kind != EventKind.Ping), "enemy ping leaked");
        var viewer = w.Spawn(0, Kind.Wisp, 49, 49);
        w.Step();
        Check(w.View(0).Find(enemy).id == enemy, "visible target missing");
        viewer.x = viewer.z = 17 * 128;
        w.Step();
        var after = w.View(0);
        Check(after.Find(enemy).id == 0 && after.fog[53 * w.Map.width + 53] == 1, "hidden target or forgotten terrain");
        Check(own.fog[53 * w.Map.width + 53] == 0, "snapshot not independent");
        var shared = new World(new MatchConfig { map = 2, seats = new[] {
            new Seat {team=0}, new Seat {team=0}, new Seat {team=1}, new Seat {team=1} } });
        Send(shared,new Cmd { op=Op.Ping,x=35,z=60 },1);
        Check(shared.View(0).Find(Find(shared,1,Kind.Core)).id != 0, "ally vision missing");
        Check(shared.View(0).events.Any(e => e.kind == EventKind.Ping) && shared.View(2).events.Length == 0,"team ping");
    }

    private static void EconomyTest()
    {
        var w = Open();
        var initial = w.View(-1);
        int stock = initial.entities.Where(e=>e.kind==Kind.Ore).Sum(e=>e.hp);
        Run(w,4000);
        var v = w.View(-1);
        foreach (var p in v.players)
        {
            Check(p.credits == 5000 + p.gathered - p.spent, "credit conservation");
            Check(p.gathered > 3000, "harvester failed to expand " + p.gathered);
        }
        int left = v.entities.Where(e=>e.kind==Kind.Ore).Sum(e=>e.hp);
        int inTransit = v.entities.Where(e=>e.kind==Kind.Harvester).Sum(e=>e.cargo);
        Check(left + inTransit + v.players.Sum(p=>p.gathered) == stock, "ore conservation");
    }

    private static void BuildTest()
    {
        var w = Open();
        var c = new Cmd { op=Op.Build, kind=Kind.Turbine, x=16, z=10, seq=1 };
        Send(w,c); Deny(w,c);
        int id = Find(w,0,Kind.Turbine);
        Check(w.View(0).players[0].credits==5000-Catalog.Get(Kind.Turbine).cost, "duplicate charge");
        Run(w,55);
        Send(w,new Cmd{op=Op.Cancel,ids=new[]{id}});
        var v = w.View(0);
        Check(v.Find(id).id == 0 && v.players[0].spent==0, "cancel charge");
        id = Build(w,Kind.Turbine,16,10);
        Send(w,new Cmd {op=Op.Sell,ids=new[]{id}});
        Check(w.View(0).players[0].spent == Catalog.Get(Kind.Turbine).cost / 2,"sale amount");
        Deny(w,new Cmd{op=Op.Build,kind=Kind.Turbine,x=11,z=11});
        Deny(w,new Cmd{op=Op.Build,kind=Kind.Turbine,x=51,z=51});
        Deny(w,new Cmd{op=Op.Build,kind=Kind.Core,x=16,z=10});
        Deny(w,new Cmd{op=Op.Build,kind=Kind.Turbine,x=float.NaN,z=10});
        Deny(w,new Cmd{op=Op.Build,kind=Kind.Turbine,x=0,z=0});
        Deny(w,new Cmd{op=Op.Sell,ids=new[]{Find(w,0,Kind.Core)}});
    }

    private static void TrainTest()
    {
        var w = Open();
        Deny(w,new Cmd{op=Op.Build,kind=Kind.Yard,x=11,z=6});
        InfantryAccess(w);
        int troop=Find(w,0,Kind.Barracks),yard=Build(w,Kind.Yard,11,6),core=Find(w,0,Kind.Core);
        Deny(w,new Cmd{op=Op.Train,ids=new[]{yard},kind=Kind.Guard});
        Deny(w,new Cmd{op=Op.Train,ids=new[]{core},kind=Kind.Scout});
        Deny(w,new Cmd{op=Op.Train,ids=new[]{troop},kind=Kind.Lancer});
        Send(w,new Cmd{op=Op.Train,ids=new[]{troop},kind=Kind.Scout});
        Send(w,new Cmd{op=Op.Train,ids=new[]{troop},kind=Kind.Guard});
        Send(w,new Cmd{op=Op.Train,ids=new[]{yard},kind=Kind.Lancer});
        Send(w,new Cmd{op=Op.Train,ids=new[]{core},kind=Kind.Harvester});
        Run(w,35);
        var before=w.View(0);
        Send(w,new Cmd{op=Op.Promote,ids=new[]{troop},index=1});
        var promoted=w.View(0);
        int guardCost=Catalog.Get(Kind.Guard).cost;
        Check(promoted.Find(troop).queue[0]==Kind.Guard,"queue promotion");
        Check(promoted.players[0].spent==before.players[0].spent+(before.UsesVeterancy?guardCost:0),"promotion starts next payment");
        Send(w,new Cmd{op=Op.Cancel,ids=new[]{troop},index=0});
        var after=w.View(0);
        Check(after.Find(troop).train==before.Find(troop).train,"lost partial progress");
        Check(after.players[0].spent==promoted.players[0].spent-guardCost,"train refund");
        Run(w,100);
        Check(w.View(0).players[0].produced==3,"parallel production");
        int paid=w.View(0).players[0].spent;
        Send(w,new Cmd{op=Op.Train,ids=new[]{troop},kind=Kind.Guard});
        Send(w,new Cmd{op=Op.Sell,ids=new[]{troop}});
        Check(w.View(0).players[0].spent==paid-Catalog.Get(Kind.Barracks).cost/2,"lost queue on sale");
        Deny(w,new Cmd{op=Op.Train,ids=new[]{troop},kind=Kind.Guard});
    }

    private static void TechTest()
    {
        var w=Open();
        InfantryAccess(w);
        int yard=Build(w,Kind.Yard,11,6);
        int lab=Build(w,Kind.Lab,18,15);
        Deny(w,new Cmd{op=Op.Train,ids=new[]{yard},kind=Kind.Bastion});
        Send(w,new Cmd{op=Op.Research,ids=new[]{lab},index=1});
        Deny(w,new Cmd{op=Op.Research,ids=new[]{lab},index=2});
        Send(w,new Cmd{op=Op.Train,ids=new[]{yard},kind=Kind.Bastion});
        Run(w,200);
        Check(Find(w,0,Kind.Bastion)>0,"tech gate never unlocked");
    }

    private static void PowerTest()
    {
        var w=Open();
        InfantryAccess(w);
        Build(w,Kind.Yard,11,6);
        int troop=Find(w,0,Kind.Barracks);
        Send(w,new Cmd{op=Op.Sell,ids=new[]{Find(w,0,Kind.Turbine)}});
        var v=w.View(0);
        Check(v.players[0].power < v.players[0].used && v.events.Any(e=>e.kind==EventKind.LowPower),"low power alert");
        Send(w,new Cmd{op=Op.Train,ids=new[]{troop},kind=Kind.Guard});
        Run(w,90);
        Check(w.View(0).Find(troop).train is > 300 and < 500,"low power had no effect");
        Build(w,Kind.Turbine,16,10);
        Run(w,50);
        Check(w.View(0).players[0].produced==1,"power restoration failed");
    }
}
