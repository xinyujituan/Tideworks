using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Tide.Sim
{
    // All mutation takes place on one owning thread. World never reads the clock
    // to advance simulation, choose targets or determine AI decisions.
    public sealed partial class World
    {
        public const int Hz = 20;
        internal const int U = 128, Half = 64, Pickup = 72, RingSize = 128;
        public MapData Map { get; }
        public int Tick { get; private set; }
        public bool Ended { get; private set; }
        public int Winner { get; private set; } = -1;
        public int TideTicks { get; private set; }
        public bool TideOpen { get; private set; }
        // Count includes the retained resource sites needed by fog-of-war
        // memory. Use the explicit living totals for capacity reporting.
        public int Count => live.Count;
        public int LivingUnits
        {
            get { int n = 0; for (int i = 0; i < players.Length; ++i) n += players[i].units; return n; }
        }
        public int LivingBuildings
        {
            get { int n = 0; for (int i = 0; i < players.Length; ++i) n += players[i].buildings; return n; }
        }
        public int Gathered
        {
            get { int n = 0; for (int i = 0; i < players.Length; ++i) n += players[i].gathered; return n; }
        }
        public int Produced
        {
            get { int n = 0; for (int i = 0; i < players.Length; ++i) n += players[i].produced; return n; }
        }
        public long StepsAI { get; private set; }
        public long TimeAI { get; private set; }
        public long Movement { get; private set; }
        public long Damage { get; private set; }
        public long VisionUpdates { get; private set; }
        public long Deadlocks { get; private set; }
        public int Spawned { get; private set; }

        internal struct Order
        {
            internal Op op;
            internal bool fixedMine, demolish;
            internal int x, z, target, fromX, fromZ, slotX, slotZ, gap;
        }

        internal sealed class Actor
        {
            internal readonly int id;
            internal int owner, manifest, seated, leg;
            internal Actor[] passengers;
            internal Kind module;
            internal Def d;
            internal int x, z, hp, cargo, remaining, next, queueCount, orderCount, lastHit = -10000, lastAction = -10000;
            internal int rallyX, rallyZ, rallyTarget, cooldown, victim, stuck, preferSide, vision = -1, radius;
            internal int pendingDamage, damageFrom = -1, pendingRepair, lastAlert = -10000;
            internal int weaponDamage, pendingWear, rebuild;
            internal int experience, pendingExperience;
            internal bool disarmed => weaponDamage >= FieldDamage.Broken;
            internal int contactTick, contactTarget, contactTeams, contactPoint;
            internal int detectedTeams, lastExposure = -10000;
            internal bool ready, repairing, blocked, autoGather, unloading, slotActive, airRally;
            internal int workerPhase, oreWaves, counterfire;
            internal FlightStage flight;
            internal int fieldId, bay, azimuth, altitude, service, returnBy, runUntil, escapeUntil, flightSide;
            internal int approachSince, fixUntil, fixX, fixZ;
            internal int quietSince = -1;
            internal int routeWait, forceUntil, lastCellTick, settleUntil, yieldX, yieldZ;
            internal int stepStartX, stepStartZ;
            internal Actor bodyNext;
            internal int[] path;
            internal int pathLeft, pathEpoch, pathBlocked, planTick, yieldTo, yieldUntil, intentX, intentZ;
            internal readonly int bodyRadius;
            internal int dockId, dockX, dockZ, dockEpoch, dockRetry, avoidSide, avoidUntil;
            internal int tipStart, rejectedDepot, reconsiderAt;
            internal int noBerthEpoch = -1;
            internal int bestRange, progressTick, retryTick, stallOriginX, stallOriginZ;
            internal int motionTick;
            internal int clearFromX, clearFromZ, clearUntil, settledGoal;
            internal int steerGoal, steerEpoch, steerTick, steerX, steerZ;
            internal Kind[] queue;
            internal int[] work;
            internal bool[] unpaid;
            internal Order order;
            internal Order patrolTail;
            internal Order[] orders;
            internal Actor(int id, int owner, Def d, int x, int z, bool ready)
            {
                this.id = id; this.owner = owner; this.d = d; this.x = x; this.z = z;
                bodyRadius = CollisionRules.Radius(d.kind);
                this.ready = ready;
                hp = ready ? d.hp : d.hp / 5;
                remaining = ready ? 0 : d.ticks;
                rallyX = x; rallyZ = z;
                preferSide = id % 2 == 0 ? 1 : -1;
            }
            internal Kind kind => d.kind;
            internal bool alive => hp > 0 || kind == Kind.Ore && remaining > 0;
            internal int cx => (x + Half) / U;
            internal int cz => (z + Half) / U;
            internal bool unit => !d.building && owner >= 0;
            internal bool idle => unit && order.op == Op.None && victim == 0 && !autoGather;
        }

        private readonly MatchConfig config;
        private readonly PlayerState[] players;
        private readonly int[] homeX, homeZ;
        private readonly List<Actor> live = new List<Actor>(256);
        private readonly List<Actor> structures = new List<Actor>(128);
        private readonly List<Actor> ore = new List<Actor>(32);
        private Actor[] byId = new Actor[512];
        // IDs never recycle. Preserve just the original unit controller after
        // destruction, so a casualty in transit cannot invalidate a whole squad.
        // Neutral sites, buildings and unknown IDs have zero authority.
        private byte[] controller = new byte[512];
        private int[] selectionStamp = new int[512];
        private int serial, token;
        private readonly Snapshot[] views;
        private readonly byte[][] fog = new byte[8][];
        private readonly short[][] watchers = new short[8][];
        private readonly int[] footprint, grid, occupancy;
        private readonly int width, length;
        private readonly int[][] radiusOffsets = MakeDiscs();
        private readonly int[] oreKnown;
        private readonly int[] oreLeft;
        private readonly EventStream[] streams = new EventStream[9];
        private readonly List<ReplayAction> recording = new List<ReplayAction>();
        private readonly Bot[] bots;
        private int nextBot;
        private bool playingBack;
        private long benchmarkScenario = -1;

        internal static int Cell(int fixedPoint) => (fixedPoint + Half) / U;
        private static int Dist(int x, int z) => x * x + z * z;
        private static int Dist(Actor a, Actor b) => Dist(a.x - b.x, a.z - b.z);
        private static int Fix(float x) => (int)(x * U + 0.5f);
        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
        internal Actor Get(int id) => (uint)id < (uint)byId.Length && byId[id] != null && byId[id].alive ? byId[id] : null;
        private bool Friend(int a, int b) => a >= 0 && b >= 0 && players[a].team == players[b].team;
        private Def Recipe(Kind kind,int faction)=>Catalog.Get(kind,faction,UsesBarracks,UsesNations,UsesLogistics);
        private int Price(Kind kind)=>Catalog.Get(kind,0,true,true,UsesLogistics).cost;
        private bool Powered(int seat) => players[seat].Powered;
        private int Index(Actor a) => a.cz * width + a.cx;

        public World(MatchConfig options) : this(options, RulesVersion) { }

        internal World(MatchConfig options, string simulation, bool benchmark = false)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            string problem = options.Validate();
            if (problem.Length != 0) throw new ArgumentException(problem, nameof(options));
            ConfigureRules(simulation);
            if (!UsesOperations && (options.mission != 0 || Array.Exists(options.seats,s=>s.faction>=Nations.LegacyCount)))
                throw new System.IO.InvalidDataException("当前战役或国家需要新规则");
            if (!UsesNations)
                foreach (var seat in options.seats)
                    if (seat.faction > 1)
                        throw new System.IO.InvalidDataException("旧规则仅支持原有两个阵营");
            if (!UsesCombinedArms && options.map >= Frontier.Id)
                throw new System.IO.InvalidDataException("此规则不支持北境走廊");
            config = options.Copy();
            Map = MapData.Create(config.map, legacyEnd, UsesManeuvers, UsesFrontline);
            if (config.seats.Length > Map.capacity)
                throw new System.IO.InvalidDataException("历史地图容纳不了当前阵容");
            width = Map.width;
            length = Map.cells.Length;
            footprint = new int[length];
            grid = new int[length];
            occupancy = new int[length];
            TideTicks = Map.tidal ? 45 * Hz : 0;
            int n = config.seats.Length;
            players = new PlayerState[n];
            views = new Snapshot[n];
            homeX = new int[n];
            homeZ = new int[n];
            bots = new Bot[n];
            streams[8] = new EventStream();
            for (int s = 0; s < n; s++)
            {
                var seat = config.seats[s];
                players[s] = new PlayerState {
                    team = seat.team, faction = seat.faction, ai = seat.ai, credits = config.credits,
                    name = string.IsNullOrWhiteSpace(seat.name) ? (seat.ai == 0 ? "指挥员" : "领航员") + (s + 1) : seat.name
                };
                views[s] = new Snapshot();
                if (watchers[seat.team] == null)
                {
                    watchers[seat.team] = new short[length];
                    fog[seat.team] = new byte[length];
                    streams[seat.team] = new EventStream();
                }
                if (seat.ai != 0) bots[s] = CreatePlanner(s, seat.ai);
            }
            if (config.map >= 6 && before131 && activeRules != "1.3.0") throw new ArgumentException("历史规则不支持雪汀镇");
            if (config.victory == TideLine.Mode)
            {
                if (before131 && activeRules != "1.3.0") throw new ArgumentException("历史规则不支持潮线争夺");
                SetUpLine();
            }
            InitRoutes();
            if (UsesTraffic) InitTraffic();
            if (config.mission==0) Deploy(legacyOpening || benchmark);
            if (Map.id == Frontier.Id)
                foreach (int cell in Frontier.HouseCells)
                {
                    if (!FreeArea(cell % width, cell / width,1))
                        throw new InvalidOperationException("驻军楼位置被占用 " + cell);
                    Spawn(-1,Kind.House,cell % width,cell / width);
                }
            if (config.mission!=0) DeployMission();
            oreKnown = new int[ore.Count];
            oreLeft = new int[ore.Count * 8];
            RebuildGrid();
            UpdateVision();
            keys.Add(CaptureKey());
        }

        private void Deploy(bool compact)
        {
            int n = players.Length, heading = 0;
            var assigned = new bool[n];
            // Team mates occupy adjacent quays. Two equal teams are antipodal.
            for (int i = 0; i < n; ++i)
            for (int s = i; s < n; ++s)
            {
                if (assigned[s] || !Friend(s, i)) continue;
                assigned[s] = true;
                int slot = heading++ * Map.capacity / n;
                int cx = homeX[s] = Map.spawnX[slot], cz = homeZ[s] = Map.spawnZ[slot];
                int dx = cx <= width / 2 ? 1 : -1, dz = cz <= width / 2 ? 1 : -1;
                if (!before131)
                {
                    // The four axial berths need an orientation, too.
                    // Match the local axes used by the outer deposits.
                    if (cx == width / 2) dx = dz;
                    if (cz == width / 2) dz = -dx;
                }
                Spawn(s, Kind.Core, cx, cz);
                Spawn(s, Kind.Depot, cx - 5 * dx, cz);
                var deposit = Spawn(-1, Kind.Ore, cx - 6 * dx, cz + 7 * dz);
                for (int h = 0; h < 2; h++)
                {
                    var miner = Spawn(s, Kind.Harvester, cx - (4 + (UsesTraffic ? h*2 : h)) * dx, cz + 3 * dz);
                    SetHarvest(miner, deposit);
                }
                if (compact)
                {
                    Spawn(s, Kind.Scout, cx + 4 * dx, cz + 4 * dz);
                    for (int h = 0; h < 3; h++) Spawn(s, Kind.Guard, cx + (2 + h) * dx, cz + 5 * dz);
                }
                else
                {
                    // A staggered road formation keeps the 3 x 3 turbine site
                    // and the yard's unloading lane open at every spawn.
                    Spawn(s, Kind.Scout, cx + 9 * dx, cz + 4 * dz);
                    Spawn(s, Kind.Guard, cx + 5 * dx, cz + dz);
                    Spawn(s, Kind.Guard, cx + 7 * dx, cz + 2 * dz);
                    Spawn(s, Kind.Guard, cx + 5 * dx, cz + 4 * dz);
                }
            }
            for (int i = 0; i < Map.capacity; ++i)
            {
                int x = Map.spawnX[i], z = Map.spawnZ[i];
                int ax = Math.Sign(width / 2 - x), az = Math.Sign(width / 2 - z);
                if (ax == 0) ax = az;
                if (az == 0) az = -ax;
                TryOre(x + 9 * ax, z - 5 * az, compact);
                if (Map.Expanded)
                {
                    Map.Expansion(i,true,out int ux,out int uz);
                    TryOre(ux,uz,compact);
                    Map.Expansion(i,false,out ux,out uz);
                    TryOre(ux,uz,compact);
                }
                else TryOre(width / 2 + (x - width / 2) * 2 / 5, width / 2 + (z - width / 2) * 2 / 5, compact);
            }
            TryOre(width / 2 + 6, width / 2 - 6, compact);
            TryOre(width / 2 - 6, width / 2 + 6, compact);
        }

        private void TryOre(int x, int z, bool compact)
        {
            for (int r = 0; r <= 4; ++r)
            for (int j = -r; j <= r; j++)
            for (int i = -r; i <= r; i++)
            {
                if (Math.Abs(j) != r && Math.Abs(i) != r) continue;
                bool flip = !before131 && (z > width / 2 || z == width / 2 && x > width / 2);
                int col = flip ? x - i : x + i, row = flip ? z - j : z + j;
                if (!FreeArea(col, row, 2)) continue;
                if ((!compact || UsesTraffic) && !Unoccupied(col, row, 2)) continue;
                Spawn(-1, Kind.Ore, col, row);
                return;
            }
        }

        private bool FreeArea(int cx, int cz, int r)
        {
            for (int z = cz - r; z <= cz + r; ++z)
            for (int x = cx - r; x <= cx + r; ++x)
            {
                if (!Map.Inside(x, z)) return false;
                int k = z * width + x;
                if (footprint[k] != 0 || Map.cells[k] != TerrainKind.Ground && !ClearedGround(k)) return false;
            }
            return true;
        }

        private bool Unoccupied(int x, int z, int radius)
        {
            if (UsesTraffic) return SiteClear(x,z,radius);
            for (int j = z - radius; j <= z + radius; ++j)
            for (int i = x - radius; i <= x + radius; ++i)
                if (occupancy[j * width + i] > 0) return false;
            return true;
        }

        internal Actor Spawn(int owner, Kind kind, int cx, int cz, bool ready = true)
        {
            Def d = Recipe(kind,owner>=0?players[owner].faction:0);
            if (UsesTraffic && !d.building && kind != Kind.Ore && !RoomAt(kind,cx*U,cz*U))
            {
                int cell = ClearCell(kind,cx,cz,width);
                if (cell < 0) throw new InvalidOperationException("没有满足净空的部署位置");
                cx = cell % width; cz = cell / width;
            }
            var a = new Actor(++serial, owner, d, cx * U, cz * U, ready);
            if (UsesNations && owner >= 0 && players[owner].faction == 2 &&
                (kind == Kind.Bastion || kind == Kind.Surge || kind == Kind.Rook)) a.quietSince = Tick;
            if (serial >= byId.Length)
            {
                Array.Resize(ref byId, byId.Length * 2);
                Array.Resize(ref controller, byId.Length);
                Array.Resize(ref selectionStamp, byId.Length);
            }
            byId[serial] = a;
            if (UsesAirOps && !UsesFrontline && kind == Kind.Jetpack) a.cargo = AirOps.Rounds(kind);
            if (a.unit) controller[serial] = (byte)(owner + 1);
            live.Add(a);
            if (d.building || kind == Kind.Ore)
            {
                if (kind == Kind.Ore) ore.Add(a);
                else if (kind != Kind.House)
                {
                    structures.Add(a);
                    players[owner].buildings++;
                    if (ready) Power(a, 1);
                }
                Stamp(a, a.id);
            }
            else
            {
                if (!before131)
                {
                    // Local numbering gives opposite shores the same
                    // yield turn and the first worker the old phase 4.
                    int ordinal = players[owner].units;
                    if (kind == Kind.Harvester) a.workerPhase = (ordinal + 4) % 5;
                    a.preferSide = (ordinal & 1) == 0 ? 1 : -1;
                }
                players[owner].units++;
                if (UsesTraffic) LinkBody(a);
                if (!d.air) occupancy[Index(a)]++;
            }
            Spawned++;
            return a;
        }

        private void Stamp(Actor a, int value)
        {
            int r = a.d.size / 2;
            for (int z = a.cz - r; z <= a.cz + r; ++z)
            for (int x = a.cx - r; x <= a.cx + r; ++x)
                footprint[z * width + x] = value;
            Invalidate(a.cx, a.cz, r);
        }

        private readonly int[,] workshops = new int[8,Catalog.KindCount];
        private void Power(Actor a, int dir)
        {
            ref PlayerState p = ref players[a.owner];
            bool before = Powered(a.owner);
            if(UsesManeuvers)workshops[a.owner,(int)a.kind]+=dir;
            if (a.d.power >= 0) p.power += a.d.power * dir;
            else p.used -= a.d.power * dir;
            if (before != Powered(a.owner) && Tick > 0)
                Emit(before ? EventKind.LowPower : EventKind.PowerRestored, a, true);
        }

        private void RebuildGrid()
        {
            Array.Clear(grid, 0, length);
            Array.Clear(occupancy, 0, length);
            for (int i = live.Count - 1; i >= 0; i--)
            {
                Actor a = live[i];
                if (!a.alive || a.owner < 0) continue;
                int k = Index(a);
                a.next = grid[k];
                grid[k] = a.id;
                if (a.unit && !a.d.air) occupancy[k]++;
            }
        }

        public void Step()
        {
            if (Ended) return;
            if (!playingBack)
            {
                // One strategic planner per tick. Fair rotation bounds burst
                // cost while every vehicle and building still advances at 20 Hz.
                for (int i = 0; i < players.Length; ++i)
                {
                    int s = (nextBot + i) % players.Length;
                    var bot = bots[s];
                    if (bot == null || players[s].eliminated || bot.next > Tick) continue;
                    long start = Stopwatch.GetTimestamp();
                    Think(bot);
                    TimeAI += Stopwatch.GetTimestamp() - start;
                    StepsAI++;
                    nextBot = (s + 1) % players.Length;
                    break;
                }
            }
            // A legal AI command may have ended the game in this command
            // phase. Replay executes that command at the same tick.
            if (rules141 && Ended) return;
            Tick++;
            if (UsesOperations) ExpireOperations();
            if (UsesAirOps) RenewOre();
            UpdateTide();
            RouteBudget();
            if (UsesTraffic) BeginBypasses();
            int count = live.Count;
            for (int i = 0; i < count; ++i)
            {
                Actor a = live[i];
                if (a.owner < 0 || !a.alive) continue;
                if (!legacySpacing) { a.stepStartX = a.x; a.stepStartZ = a.z; }
                if (a.settledGoal!=0 && a.clearUntil!=0) CloseFootLane(a);
                if (a.order.op == Op.Board) ApproachRamp(a);
                else if (a.kind == Kind.House)
                {
                    if (a.hp < a.d.hp && Tick % 20 == 0 && GarrisonHas(a,Kind.Engineer)) a.pendingRepair += 5;
                    Combat(a);
                }
                else if (a.d.building) Produce(a);
                else if (a.kind==Kind.Drone || a.kind==Kind.Spy) ApproachObjective(a);
                else if (UsesAirOps && AirOps.FixedWing(a.kind)) FlySortie(a);
                else if (UsesAirOps && a.kind == Kind.Jetpack) FlyInfantry(a);
                else if (a.kind == Kind.Harvester && a.autoGather) Harvest(a);
                else if (a.kind == Kind.Mender || a.kind == Kind.Engineer || a.module == Kind.Engineer || Medical(a)) Support(a);
                else Combat(a);
            }
            if (!legacySpacing && !UsesTraffic) MaintainSpacing(count);
            if (arriving.Count!=0) ResolveOperations();
            ResolveDamage();
            if (boarding.Count > 0) FinishBoarding();
            if (MaintainBenchmark) SustainPressure();
            if (config.mission!=0) MissionEvents();
            RebuildGrid();
            UpdateVision();
            CheckEnd(true);
            if (!playingBack && benchmarkScenario < 0 && !Ended && Tick % (Hz * Math.Max(60, (config.timeLimit + 17) / 18)) == 0)
                keys.Add(CaptureKey());
        }

        private void CheckEnd(bool advance = false)
        {
            if (config.mission!=0) { CheckMission(advance); return; }
            int team = -1;
            int mask = 0;
            for (int i = 0; i < structures.Count; i++)
            {
                var a = structures[i];
                if (a.alive && (config.victory == 1 || a.kind == Kind.Core)) mask |= 1 << a.owner;
            }
            for (int s = 0; s < players.Length; ++s)
            {
                if ((mask & (1 << s)) == 0 && !players[s].eliminated) Eliminate(s);
                if (players[s].eliminated) continue;
                int t = players[s].team;
                if (team == -1) team = t;
                else if (team != t) team = -2;
            }
            if (stations != null && team == -2)
            {
                if (advance) AdvanceLine();
                team = LineWinner();
                if (team == -2) return;
            }
            else if (team == -2 && Tick < config.timeLimit * Hz && (legacyEnd || !EconomyExhausted())) return;
            Ended = true;
            Winner = team >= 0 ? team : -1;
            EmitGlobal(EventKind.Victory, Winner);
        }

        private void Eliminate(int s)
        {
            if (UsesOperations && players[s].scanUntil>0)
            {
                Reveal(players[s].team,intelCell[s],Operations.IntelRadius,-1);
                intelCell[s]=players[s].scanUntil=0;
            }
            players[s].eliminated = true;
            for (int i = 0; i < live.Count; i++)
                if (live[i].owner == s && live[i].alive) Remove(live[i], false);
            EmitGlobal(EventKind.Eliminated, s);
        }

        public void SetAI(int seat, int level)
        {
            if ((uint)seat >= (uint)players.Length || (uint)level > 3) throw new ArgumentOutOfRangeException();
            if (config.mission!=0 || Ended || players[seat].eliminated || players[seat].ai == level) return;
            players[seat].ai = level;
            bots[seat] = level == 0 ? null : CreatePlanner(seat, level);
            if (!playingBack) recording.Add(new ReplayAction { tick = Tick, seat = seat, level = level });
        }
    }
}
