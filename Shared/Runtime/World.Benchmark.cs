using System;
using System.Collections.Generic;

namespace Tide.Sim
{
    public sealed partial class World
    {
        private bool refill;
        private readonly List<Actor> lostSites = new List<Actor>();
        private int rosterSize;
        public bool IsBenchmark => benchmarkScenario >= 0;
        public bool MaintainBenchmark
        {
            get => refill && IsBenchmark;
            set => refill = value && IsBenchmark;
        }
        public int BenchmarkReinforcements { get; private set; }
        public int BenchmarkRebuilds { get; private set; }
        public int BenchmarkGrants { get; private set; }
        public int BenchmarkOreRefills { get; private set; }
        public int BenchmarkFootReserves { get; private set; }
        private static readonly Kind[] PressureKinds = {
            Kind.Guard, Kind.Scout, Kind.Lancer, Kind.Guard,
            Kind.Mender, Kind.Bastion, Kind.Weaver, Kind.Surge
        };

        public static World Benchmark(int units = 1000, int buildings = 200, int seed = 42, int scenario = 0)
        {
            var seats = new Seat[8];
            for (int s = 0; s < seats.Length; ++s)
                seats[s] = new Seat { name = "压力席位 " + (s + 1), team = s % 2, faction = s % 2, ai = scenario == 2 ? 2 : 0 };
            return BenchmarkMatch(new MatchConfig { map = 5, credits = 10000, seed = seed, timeLimit = 7200, seats = seats },
                                  units, buildings, scenario);
        }

        // Explicit local stress fixture. Do not expose this as a user-configurable
        // option in ranked games. The supplied room roster and controller IDs
        // are left intact, including any AI difficulty and faction choices.
        public static World BenchmarkMatch(MatchConfig config, int units, int buildings, int scenario = 0)
        {
            if (config?.seats == null) throw new ArgumentNullException(nameof(config));
            int count = config.seats.Length;
            if (count < 2 || count > 8 || units < count * 6 || units > count * Catalog.UnitLimit ||
                buildings < count * 2 || buildings > count * 50 || (uint)scenario > 3)
                throw new ArgumentOutOfRangeException();
            var world = new World(new MatchConfig {
                map = 5, seed = config.seed, victory = config.victory, credits = config.credits,
                timeLimit = config.timeLimit, seats = config.seats
            }, RulesVersion, benchmark: true);
            world.benchmarkScenario = scenario;
            world.rosterSize = units;
            world.SeedBenchmark(units, buildings, scenario);
            return world;
        }

        private void SeedBenchmark(int units, int buildings, int scenario)
        {
            // Lay out the production campuses before placing units. Leave a
            // one-cell service road around every footprint so extractors keep
            // working even in the 400-building stress scene.
            var pattern = new[] { Kind.Turbine, Kind.Workshop, Kind.Turbine, Kind.Relay, Kind.Spire, Kind.Lab };
            int count = players.Length;
            for (int s = 0; s < count; ++s)
            {
                int hx = homeX[s], hz = homeZ[s];
                int n = buildings / count + (s < buildings % count ? 1 : 0);
                int producers = Math.Min(n - 2, Math.Max(1, n / 9));
                for (int pass = 0; pass < 2; pass++)
                {
                    int initial = players[s].buildings;
                    int targetCount = pass == 0 ? 2 + producers : n;
                    for (int r = 3; r <= width && players[s].buildings < targetCount; ++r)
                    for (int j = -r; j <= r && players[s].buildings < targetCount; j++)
                    for (int i = -r; i <= r && players[s].buildings < targetCount; i++)
                    {
                        if (Math.Abs(j) != r && Math.Abs(i) != r) continue;
                        int x = hx + i, z = hz + j;
                        if (x < 3 || z < 3 || x >= width - 3 || z >= width - 3) continue;
                        if (pass == 1 && (x % 4 != 0 || z % 4 != 0)) continue;
                        int slot = players[s].buildings - initial;
                        Kind k = pass == 0 ? (slot == 2 ? Kind.Hangar : slot == 1 ? Kind.Barracks : Kind.Yard) : pattern[slot % pattern.Length];
                        int size = Catalog.Get(k).size / 2;
                        if (!FreeArea(x, z, size + 1) || !Unoccupied(x, z, size)) continue;
                        Spawn(s, k, x, z);
                    }
                }
                if (players[s].buildings != n) throw new InvalidOperationException("基准建筑布置不完整 · 席位 " + s + " · " + players[s].buildings);
            }
            // At two thousand units a congested benchmark map
            // can run out of full-width vehicle positions before infantry
            // positions. Share the available positions fairly across seats.
            // The ordinary 1,000-unit fixture keeps its original order.
            bool dense=UsesManeuvers && units>1500;
            bool[] lanes=UsesManeuvers?StagingLanes():null;
            bool noWideSpace=false;
            int rounds=dense?(units+count-1)/count:1;
            var groups=new List<int>[count];
            var deployed=new int[count];
            for (int round=0;round<rounds;round++)
            for (int s = 0; s < count; ++s)
            {
                int hx = homeX[s], hz = homeZ[s];
                int target = units / count + (s < units % count ? 1 : 0);
                if(players[s].units>=target)continue;
                var ids=groups[s]??(groups[s]=new List<int>());
                int row = 0, rows = 0;
                bool firstSide = players[s].team == players[0].team;
                for (int t = 0; t < count; t++)
                {
                    if ((players[t].team == players[0].team) != firstSide) continue;
                    if (t < s) row++;
                    rows++;
                }
                int originX = scenario == 0 ? width / 2 + (firstSide ? -9 : 9) : hx;
                int originZ = scenario == 0 ? width / 2 + (2 * row - rows + 1) * Math.Min(6, 22 / rows + 1) : hz;
                while (players[s].units < target)
                {
                    int ordinal=deployed[s]++;
                    if(dense && scenario==1)
                    {
                        // Preserve every requested worker. Move its slot to
                        // the front, preserving the rest of the kind cycle.
                        int trucks=(target-players[s].units+ordinal+3)/4;
                        int others=ordinal-trucks;
                        ordinal=others<0?ordinal*4:others+others/3+1;
                    }
                    Kind kind = scenario == 1 && ordinal % 4 == 0 ? Kind.Harvester : PressureKinds[ordinal % PressureKinds.Length];
                    bool wide=CollisionRules.Radius(kind)>Half;
                    int cell = wide && noWideSpace ? -1 : UsesTraffic ? ClearCell(kind,originX,originZ,width,excluded:lanes) : Nearby(originX,originZ,width,true);
                    if(cell<0 && dense && wide && kind!=Kind.Harvester)
                    {
                        // The full-board search found no wide berth. Remaining
                        // deployments only occupy more space, so scan once.
                        noWideSpace=true;
                        kind=Kind.Guard;
                        cell=ClearCell(kind,originX,originZ,width,excluded:lanes);
                        BenchmarkFootReserves++;
                    }
                    if (cell < 0) throw new InvalidOperationException("没有可用出生点");
                    var a = Spawn(s, kind, cell % width, cell / width);
                    if (kind == Kind.Harvester) SetHarvest(a, NearestMine(a)); else ids.Add(a.id);
                    if(dense)break;
                }
                if (players[s].units==target && ids.Count > 0 && scenario != 2)
                    SubmitCore(s, new Cmd { op = scenario == 3 ? Op.Move : Op.AttackMove, ids = ids.ToArray(),
                        x = scenario == 3 ? width - 1 - hx : width / 2, z = scenario == 3 ? width - 1 - hz : width / 2 }, true);
            }
            RebuildGrid();
            UpdateVision();
            for (int j = 0; j < structures.Count; ++j)
            {
                var a = structures[j];
                if (a.kind == Kind.Yard || a.kind == Kind.Barracks)
                    SubmitCore(a.owner, new Cmd { op = Op.Train, ids = new[] { a.id },
                        kind = a.kind == Kind.Barracks ? Kind.Guard : Kind.Lancer }, true);
            }
        }

        // Deployment only: leave the opening truck routes clear of parked
        // reinforcements. Normal movement, paths, collisions, and production
        // use the real map. No temporary walls or synthetic occupants.
        private bool[] StagingLanes()
        {
            var lanes=new bool[length];
            for(int i=0;i<live.Count;i++)
            {
                var worker=live[i];
                if(worker.kind!=Kind.Harvester)continue;
                var deposit=Get(worker.order.target);
                var refinery=DropOff(worker);
                if(deposit==null || refinery==null)continue;
                int left=Math.Max(0,Math.Min(deposit.cx,refinery.cx)-3);
                int right=Math.Min(width-1,Math.Max(deposit.cx,refinery.cx)+3);
                int down=Math.Min(deposit.cz,refinery.cz), up=Math.Max(deposit.cz,refinery.cz);
                for(int z=down;z<=up;z++)
                for(int x=left;x<=right;x++)lanes[z*width+x]=true;
            }
            return lanes;
        }

        // Long-duration stress fixtures only. Replacement units enter as a
        // separate cohort, never replacing a live ID or rewinding the clock.
        // Actual production and ore transport remain active and measurable.
        private void SustainPressure()
        {
            for (int i = 0; i < lostSites.Count; ++i)
            {
                var site = lostSites[i];
                if (players[site.owner].eliminated) continue;
                if (UsesTraffic && !SiteClear(site.cx,site.cz,site.d.size/2)) continue;
                Spawn(site.owner, site.kind, site.cx, site.cz);
                BenchmarkRebuilds++;
            }
            lostSites.Clear();
            if (Tick % 200 == 0)
            {
                foreach (var deposit in ore)
                {
                    if (deposit.hp > 0 || !FreeArea(deposit.cx, deposit.cz, 1) || !Unoccupied(deposit.cx, deposit.cz, 1)) continue;
                    deposit.hp = deposit.d.hp;
                    Stamp(deposit, deposit.id);
                    BenchmarkOreRefills++;
                }
            }
            for (int s = 0; s < players.Length; ++s)
            {
                if (players[s].eliminated || ((Tick + s) & 3) != 0) continue;
                ref PlayerState player = ref players[s];
                if (player.credits < 500)
                {
                    player.credits += 1200;
                    BenchmarkGrants += 1200;
                }
                int target = rosterSize / players.Length + (s < rosterSize % players.Length ? 1 : 0);
                int batch = Math.Min(target - player.units, 24);
                for (int j = 0; j < batch; j++)
                {
                    int ordinal = BenchmarkReinforcements;
                    int sx = (player.team == players[0].team ? -1 : 1);
                    int x = benchmarkScenario == 0 ? width / 2 + sx * (10 + ordinal % 7) : homeX[s];
                    int z = benchmarkScenario == 0 ? width / 2 + (ordinal * 13 + s * 3) % 37 - 18 : homeZ[s];
                    Kind k=PressureKinds[(ordinal + s) % PressureKinds.Length];
                    int cell = UsesTraffic ? ClearCell(k,x,z,18) : Nearby(x,z,18,true);
                    if (cell < 0) cell = UsesTraffic ? ClearCell(k,width/2,width/2,36) : Nearby(width/2,width/2,24,true);
                    if (cell < 0) break;
                    var unit = Spawn(s, k, cell % width, cell / width);
                    Execute(unit, new Order { op = Op.AttackMove, x = (width/2 - 3 + ordinal % 7) * U, z = (width/2 - 8 + ordinal * 7 % 17) * U });
                    BenchmarkReinforcements++;
                }
            }
            // A blueprint is submitted through the same validation and paid
            // queue as a player's order, once per idle production line.
            if (Tick != 1 && Tick % 20 != 0) return;
            foreach (var b in structures)
            {
                if (b.kind != Kind.Yard && b.kind != Kind.Barracks || !b.ready || !b.alive) continue;
                if (b.rallyX == b.x && b.rallyZ == b.z)
                    SubmitCore(b.owner, new Cmd { op = Op.Rally, ids = new[] { b.id }, x = width/2 - 6 + b.id % 13, z = width/2 - 8 + b.id * 5 % 17 }, true);
                if (b.queueCount != 0) continue;
                int target = rosterSize / players.Length + (b.owner < rosterSize % players.Length ? 1 : 0);
                if (players[b.owner].units > target + 4) continue;
                SubmitCore(b.owner, new Cmd { op = Op.Train, ids = new[] { b.id },
                    kind = b.kind == Kind.Barracks ? Kind.Guard : Kind.Lancer }, true);
            }
        }

    }
}
