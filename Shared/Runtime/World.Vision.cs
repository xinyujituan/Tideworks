using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        private static int[][] MakeDiscs()
        {
            var rows = new int[24][];
            for (int r = 0; r < rows.Length; ++r)
            {
                rows[r] = new int[r * 2 + 1];
                for (int dz = -r; dz <= r; ++dz)
                    rows[r][r + dz] = (int)Math.Sqrt(r * r - dz * dz);
            }
            return rows;
        }

        // Increment the per-team watcher count only after crossing a cell boundary.
        // A count of zero downgrades visibility to remembered terrain.
        private void Reveal(int team, int point, int radius, int delta)
        {
            if (point < 0) return;
            var row = radiusOffsets[radius];
            var counts = watchers[team];
            var visible = fog[team];
            int x = point % width, z = point / width;
            int min = Math.Max(z - radius, 0), max = Math.Min(z + radius, Map.height - 1);
            for (int p = min; p <= max; ++p)
            {
                int extent = row[p - z + radius];
                int first = p * width + Math.Max(0, x - extent);
                int last = p * width + Math.Min(width - 1, x + extent);
                for (int k = first; k <= last; ++k)
                {
                    int n = counts[k] + delta;
                    counts[k] = (short)n;
                    visible[k] = n > 0 ? (byte)2 : (byte)1;
                    if (delta > 0 && n == 1 && terrainDamage != null && terrainDamage[k] != 0) ObserveDamage(team, k);
                }
            }
            VisionUpdates++;
        }

        private void UpdateVision()
        {
            for (int i = 0; i < live.Count; i++)
            {
                Actor a = live[i];
                if (a.owner < 0 || !a.alive) continue;
                int team = players[a.owner].team, k = Index(a);
                if (a.kind==Kind.Spy) UpdateCover(a);
                int r = !a.ready ? 3 : Catalog.Sight(a.d,UsesManeuvers,Powered(a.owner),UsesTowerRange,UsesOperations);
                if (a.kind == Kind.House && GarrisonHas(a,Kind.Scout)) r += 3;
                if (a.vision == k && a.radius == r) continue;
                Reveal(team, a.vision, a.radius, -1);
                Reveal(team, k, r, 1);
                a.vision = k; a.radius = r;
            }
            for (int i = 0; i < ore.Count; ++i)
            {
                var deposit = ore[i];
                int cell = Index(deposit);
                for (int team = 0; team < 8; ++team)
                {
                    if (fog[team] == null || fog[team][cell] != 2) continue;
                    oreKnown[i] |= 1 << team;
                    oreLeft[i * 8 + team] = deposit.hp;
                }
            }
        }

        private bool Visible(int seat, Actor a) =>
            a != null && a.alive && (seat == -1 || Friend(seat, a.owner) || SeenBy(players[seat].team,a));

        private bool SeenBy(int team,Actor a) => fog[team][Index(a)]==2 &&
            (a.kind!=Kind.Spy || (a.owner>=0 && players[a.owner].team==team) || (a.detectedTeams & (1<<team))!=0);

        private void EmitGlobal(EventKind kind, int owner = -1) =>
            AddEvent(new SimEvent { kind = kind, owner = owner, x = width / 2, z = width / 2 }, -1);

        private void Emit(EventKind kind, Actor a, bool teamOnly = false, Kind type = Kind.None, int target = 0)
        {
            int audience = a.owner < 0 ? 0 : 1 << players[a.owner].team;
            if (!teamOnly)
                for (int i = 0; i < 8; i++)
                    if (fog[i] != null && SeenBy(i,a)) audience |= 1 << i;
            AddEvent(new SimEvent {
                owner = a.owner, entity = a.id, target = target, kind = kind,
                type = type == Kind.None ? a.kind : type, x = a.x / 128f, z = a.z / 128f
            }, audience);
        }

        // Per-team sequence numbers also hide the quantity of private enemy
        // events. Stream 8 is local omniscient replay instrumentation only.
        private sealed class EventStream
        {
            internal readonly SimEvent[] ring = new SimEvent[RingSize];
            internal int last;
            internal int First => Math.Max(1, last - RingSize + 1);
            internal void Append(SimEvent e)
            {
                e.id = ++last;
                ring[last % RingSize] = e;
            }
        }

        private void AddEvent(SimEvent e, int audience)
        {
            e.tick = Tick;
            for (int team = 0; team < 8; team++)
                if ((audience & (1 << team)) != 0) streams[team]?.Append(e);
            streams[8].Append(e);
        }

        public int ReadEvents(int seat, int afterId, SimEvent[] buffer)
        {
            if ((uint)seat >= (uint)players.Length) throw new ArgumentOutOfRangeException(nameof(seat));
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            var stream = streams[players[seat].team];
            if (afterId >= stream.last) return 0;
            int begin = Math.Max(stream.First, afterId + 1);
            int count = Math.Min(buffer.Length, stream.last - begin + 1);
            for (int i = 0; i < count; ++i) buffer[i] = stream.ring[(begin + i) % RingSize];
            return count;
        }

        private void QueueState(Actor a, ref EntityState e)
        {
            if (a.queueCount == 0) e.queue = Array.Empty<Kind>();
            else
            {
                var d = Recipe(a.queue[0],players[a.owner].faction);
                bool unpaid = a.unpaid != null && a.unpaid[0];
                e.waitingFunds = unpaid && players[a.owner].credits < d.cost;
                e.train = unpaid ? 0 : 1000 - a.work[0] * 1000 / d.ticks;
                if (e.queue == null || e.queue.Length != a.queueCount) e.queue = new Kind[a.queueCount];
                Array.Copy(a.queue, e.queue, a.queueCount);
            }
        }

        // Record only an actual primary hit. Requiring simultaneous visibility
        // here and again when writing prevents retrospective disclosure when a
        // scout arrives after the contact, or either side drops out of sight.
        private void RecordContact(Actor source, Actor other)
        {
            int seen = 0;
            for (int team = 0; team < fog.Length; ++team)
            {
                var field = fog[team];
                if (field != null && SeenBy(team,source) && SeenBy(team,other)) seen |= 1 << team;
            }
            source.contactTick = Tick;
            source.contactTarget = other.id;
            source.contactTeams = seen;
            source.contactPoint = 0;
        }

        private int VisibleImpact(int seat, Actor a)
        {
            if (a.contactTarget<=0 || a.contactTick!=a.lastAction || Tick-a.lastAction>=6 ||
                !Catalog.FiresProjectile(a.kind)) return 0;
            int team=seat<0 ? 8 : players[seat].team;
            if (seat>=0 && (a.contactTeams & (1<<team))==0) return 0;
            var victim=Get(a.contactTarget);
            if (victim!=null) return Visible(seat,victim) ? victim.id : 0;
            // A disappearance in fog, boarding or selling is not a kill.
            // Only link an event already delivered to this same audience.
            var stream=streams[team];
            for (int i=stream.last;i>=stream.First;i--)
            {
                ref var e=ref stream.ring[i%RingSize];
                if (e.tick<a.lastAction) break;
                if (e.kind==EventKind.Destroyed && e.entity==a.contactTarget) return e.entity;
            }
            return 0;
        }

        private void WriteEntity(int seat, Actor a, int hp, ref EntityState e, bool forRules)
        {
            bool privateInfo = seat < 0 || a.owner == seat;
            var oldQueue = privateInfo && a.id == e.id ? e.queue : null;
            e = new EntityState {
                id = a.id, owner = a.owner, hp = hp, maxHp = a.d.hp, kind = a.kind,
                weaponDamage = a.weaponDamage,
                experience = privateInfo ? a.experience : Veterancy.Threshold(Veterancy.Stars(a.experience)),
                module = a.module, manifest = privateInfo ? a.manifest : 0,
                progress = a.ready ? 1000 : 1000 - a.remaining * 1000 / a.d.ticks,
                x = a.x / 128f, z = a.z / 128f, lastHit = a.lastHit, lastAction = a.lastAction
            };
            if (UsesLogistics && !forRules && a.lastAction>0 && Tick-a.lastAction<6 && a.contactTick==a.lastAction)
            {
                e.impactTarget=VisibleImpact(seat,a);
                if (privateInfo) e.impactPoint=a.contactPoint;
            }
            if (UsesAirOps && a.kind==Kind.Ore && Visible(seat,a))
            {
                if(hp==0 && a.remaining!=int.MaxValue)e.train=Math.Max(0,a.remaining-Tick);
                if(UsesManeuvers)
                {
                    e.blocked=a.remaining==int.MaxValue;
                    e.cargo=3-a.oreWaves;
                }
            }
            if (UsesAirOps && AirOps.FixedWing(a.kind))
            {
                e.flight=a.flight; e.altitude=a.altitude;
                if(privateInfo){ e.airfield=a.fieldId; e.train=a.service; }
            }
            if (!privateInfo)
            {
                if (!forRules && a.contactTarget > 0 && Tick - a.contactTick < ContactWindow(a) &&
                    a.contactTick == a.lastAction && (a.contactTeams & (1 << players[seat].team)) != 0 &&
                    Visible(seat, Get(a.contactTarget)))
                    e.target = a.contactTarget;
                return;
            }
            e.queue = oldQueue;
            e.idle = a.idle;
            if(!UsesManeuvers||a.kind!=Kind.Ore)
            {
                e.cargo = a.cargo;
                e.blocked = a.blocked;
            }
            e.repairing = a.repairing;
            e.order = a.order.op;
            e.target = a.kind == Kind.House || UsesAirOps && (a.kind==Kind.Flak || a.kind==Kind.Spire)
                ? a.victim : a.d.building ? a.rallyTarget :
                a.victim > 0 ? a.victim : a.order.target;
            if (UsesCombinedArms && a.contactTick == a.lastAction && a.contactTarget != 0 &&
                Tick-a.lastAction<ContactWindow(a) && (a.kind==Kind.Engineer || a.kind==Kind.Mender || a.module==Kind.Engineer || Medical(a)))
                e.target=a.contactTarget;
            if (e.target != 0 && !Visible(seat, Get(e.target))) e.target = 0;
            e.dx = (a.d.building ? a.rallyX : a.order.x) / 128f;
            e.dz = (a.d.building ? a.rallyZ : a.order.z) / 128f;
            // Private service state, carried by the existing frame fields.
            // Keep target as the assigned mine so manual routes survive a trip.
            if (UsesRefinerySlots && a.kind == Kind.Harvester && a.autoGather && a.unloading)
            {
                var plant = Get(a.dockId);
                bool reserved = OwnRefinery(a, plant);
                bool tipping = reserved && a.tipStart != 0 && InBay(a, plant);
                e.train = tipping ? 2 + (Tick - a.tipStart) * 998 / RefinerySlots.UnloadTicks : 1;
                e.dx = (tipping ? plant.x : reserved ? a.dockX : a.x) / (float)U;
                e.dz = (tipping ? plant.z : reserved ? a.dockZ : a.z) / (float)U;
            }
            if (UsesAirOps && a.d.air)
            {
                if (a.kind == Kind.Jetpack) e.train=a.service;
                if (AirOps.FixedWing(a.kind))
                {
                    e.idle=a.flight==FlightStage.Ready && a.order.op==Op.None;
                    if (a.flight==FlightStage.Returning || a.flight==FlightStage.Landing)
                    {
                        var field=Get(a.fieldId);
                        if (field!=null) { e.dx=field.cx; e.dz=field.cz; }
                    }
                }
                if(a.contactTick==a.lastAction && Tick-a.lastAction<3 && Visible(seat,Get(a.contactTarget))) e.target=a.contactTarget;
            }
            if (a.d.building) QueueState(a, ref e);
        }

        private int ContactWindow(Actor a) => UsesFieldDamage && (Medical(a) || a.module==Kind.Engineer || a.kind==Kind.Engineer || a.kind==Kind.Mender) ? 10 : 3;

        private readonly System.Collections.Generic.List<int> fringe = new System.Collections.Generic.List<int>(16);

        // Seeing an occupied tile is different from seeing the centre of the
        // object. Only report the intersecting cells. Sorting prevents actor
        // order or actor identity from being inferred from list grouping.
        private void CollectFringe(Actor a, byte[] field)
        {
            int radius = a.d.size / 2;
            for (int z = a.cz - radius; z <= a.cz + radius; ++z)
            for (int x = a.cx - radius; x <= a.cx + radius; ++x)
            {
                int k = z * width + x;
                if (field[k] == 2) fringe.Add(k);
            }
        }

        public Snapshot View(int seat)
        {
            var result = new Snapshot();
            FillView(seat, result);
            return result;
        }

        // Access to seat -1 is strictly local. Network callers must pass the authenticated seat.
        public void FillView(int seat, Snapshot target) => FillView(seat, target, false, false);

        // For a caller-managed pool only. Never refill a live baseline or
        // expose spare capacity to a serializer. FrameCodec respects EntityCount.
        public void FillNetworkView(int seat, Snapshot target) => FillView(seat, target, false, true);

        private void FillView(int seat, Snapshot target, bool forRules, bool pooled)
        {
            if (seat < -1 || seat >= players.Length) throw new ArgumentOutOfRangeException(nameof(seat));
            if (target == null) throw new ArgumentNullException(nameof(target));
            target.UsesBarracks = UsesBarracks;
            target.UsesNations = UsesNations;
            target.UsesCombinedArms = UsesCombinedArms;
            target.UsesTraffic = UsesTraffic;
            target.UsesAirOps = UsesAirOps;
            target.UsesManeuvers = UsesManeuvers;
            target.UsesRefinerySlots = UsesRefinerySlots;
            target.UsesTowerRange = UsesTowerRange;
            target.UsesFrontline = UsesFrontline;
            target.UsesFieldDamage = UsesFieldDamage;
            target.UsesVeterancy = UsesVeterancy;
            target.UsesOperations = UsesOperations;
            target.UsesLogistics = UsesLogistics;
            target.story = StoryProgress();
            target.tick = Tick;
            target.seat = seat;
            target.map = config.map;
            target.seed = config.seed;
            target.timeLimit = config.timeLimit;
            target.victory = config.victory;
            CopyLine(target);
            target.ended = Ended;
            target.winner = Winner;
            target.tideOpen = TideOpen;
            target.tideTicks = TideTicks;
            bool debug = seat == -1;
            int team = debug ? 0 : players[seat].team;
            FillDemolition(target, team, debug);
            if (forRules) target.fog = fog[team];
            else
            {
                if (target.fog == null || target.fog.Length != length) target.fog = new byte[length];
                if (debug) Array.Fill(target.fog, (byte)2);
                else Array.Copy(fog[team], target.fog, length);
            }
            if (target.players == null || target.players.Length != players.Length) target.players = new PlayerState[players.Length];
            for (int s = 0; s < players.Length; ++s)
            {
                var p = players[s];
                if (!debug && !Ended && s != seat)
                    p = new PlayerState { team = p.team, faction = p.faction, name = p.name, ai = p.ai, eliminated = p.eliminated };
                target.players[s] = p;
            }
            int previousCount = target.EntityCount;
            if (pooled)
            {
                if (target.entities == null || target.entities.Length < live.Count)
                {
                    target.entities = new EntityState[(live.Count + 63) & ~63];
                    previousCount = 0;
                }
            }
            else
            {
                int count = 0;
                for (int i = 0; i < live.Count; ++i)
                {
                    var a = live[i];
                    if (a.kind != Kind.Ore && Visible(seat, a)) count++;
                }
                for (int i = 0; i < ore.Count; ++i)
                    if (OreInView(i,team,debug)) count++;
                if (target.entities == null || target.entities.Length != count) target.entities = new EntityState[count];
            }
            bool edge = !debug && !legacyPlacement;
            fringe.Clear();
            int wi = 0, mine = 0;
            for (int i = 0; i < live.Count; ++i)
            {
                var a = live[i];
                if (a.kind == Kind.Ore)
                {
                    int hp = debug ? a.hp : oreLeft[mine * 8 + team];
                    if (OreInView(mine,team,debug)) WriteEntity(seat, a, hp, ref target.entities[wi++], forRules);
                    else if (edge && a.alive) CollectFringe(a,target.fog);
                    mine++;
                }
                else if (Visible(seat, a)) WriteEntity(seat, a, a.hp, ref target.entities[wi++], forRules);
                else if (edge && a.alive && a.d.building) CollectFringe(a,target.fog);
            }
            if (fringe.Count == 0) target.blockedCells = Array.Empty<int>();
            else
            {
                fringe.Sort();
                if (target.blockedCells == null || target.blockedCells.Length != fringe.Count)
                    target.blockedCells = new int[fringe.Count];
                fringe.CopyTo(target.blockedCells);
            }
            if (pooled)
            {
                if (previousCount > wi) Array.Clear(target.entities, wi, previousCount - wi);
                target.active = wi;
            }
            else target.active = -1;
            if (forRules) return;
            var stream = streams[debug ? 8 : team];
            int begin = stream.First;
            while (begin <= stream.last && stream.ring[begin % RingSize].tick < Tick - 40) begin++;
            int n = stream.last - begin + 1;
            if (target.events == null || target.events.Length != n) target.events = new SimEvent[n];
            for (int i = 0; i < n; i++) target.events[i] = stream.ring[(begin + i) % RingSize];
        }

        private Snapshot Current(int seat)
        {
            var v = views[seat];
            FillView(seat, v, true, true);
            return v;
        }
    }
}
