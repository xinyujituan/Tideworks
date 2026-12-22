using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        private sealed class Flow
        {
            internal int goal = -1, region, used, head, tail, offset;
            internal readonly ushort[] distance;
            internal readonly int[] work;
            internal Flow(int length, int width, bool wholeMap)
            {
                // A sector search visits at most 8 x 8 cells and a gateway in
                // the neighbouring sector. Keep global row stride and a
                // one-cell border so each hot lookup is one subtraction.
                distance = new ushort[wholeMap ? length : (Sector + 1) * width + Sector + 2];
                work = new int[wholeMap ? length : Sector * Sector + 1];
            }
        }

        private int routeStamp;
        private int[] direction, reserved;
        private int routeAllowance, urgentAllowance;
        public long RouteCells { get; private set; }
        public long RouteRequests { get; private set; }

        private void InitRoutes()
        {
            direction = new[] { 1, width, -1, -width, width + 1, width - 1, -width - 1, 1 - width };
            reserved = new int[length];
            InitSectors();
        }

        private void Invalidate(int x, int z, int r)
        {
            if (UsesTraffic)
            {
                ++wallEpoch;
                for (int row=Math.Max(0,z-r-1);row<=Math.Min(Map.height-1,z+r+1);row++)
                {
                    int start=Math.Max(0,x-r-1);
                    Array.Clear(nearWall,row*width+start,Math.Min(width-1,x+r+1)-start+1);
                }
                graph=laneGraph;
                MarkDirty(x,z,r+1);
                for (int i=0;i<routes.Length;i++) if (routes[i]!=null) routes[i].goal=-1;
                graph=footGraph;
            }
            MarkDirty(x,z,r);
            for (int i = 0; i < routes.Length; ++i)
            {
                var flow = routes[i];
                if (flow == null || flow.goal < 0) continue;
                bool touched = false;
                for (int az = Math.Max(0, z - r - 1); !touched && az <= Math.Min(Map.height - 1, z + r + 1); ++az)
                for (int ax = Math.Max(0, x - r - 1); ax <= Math.Min(width - 1, x + r + 1); ++ax)
                {
                    int index = az * width + ax - flow.offset;
                    if ((uint)index < (uint)flow.distance.Length && flow.distance[index] != 0) { touched = true; break; }
                }
                if (touched) flow.goal = -1;
            }
        }

        private bool Pass(int k)
        {
            TerrainKind t = Map.cells[k];
            return footprint[k] == 0 && (t == TerrainKind.Ground || t == TerrainKind.Bridge || (t == TerrainKind.Tide && TideOpen) || ClearedGround(k));
        }

        private int Nearby(int x, int z, int limit, bool empty = false, bool slot = false, Actor worker = null, int from = -1, Actor aim = null, int reach = 0, int clearance = 0)
        {
            for (int r = 0; r <= limit; ++r)
            {
                int chosen = -1, score = int.MaxValue;
                int shortest = int.MaxValue, bearing = int.MaxValue;
                for (int az = Math.Max(0, z - r); az <= Math.Min(Map.height - 1, z + r); ++az)
                for (int ax = Math.Max(0, x - r); ax <= Math.Min(width - 1, x + r); ++ax)
                {
                    if (Math.Abs(az - z) != r && Math.Abs(ax - x) != r) continue;
                    int k = az * width + ax;
                    if (!Pass(k) || (empty && occupancy[k] != 0) || (slot && reserved[k] == token)) continue;
                    if (clearance>0 && !SolidClear(ax*U,az*U,clearance)) continue;
                    // On a blocked final approach use the reverse corridor to
                    // the same origin for all candidates, reusing its cached map.
                    if (aim != null && (from == k || Dist(ax * U - aim.x, az * U - aim.z) > reach * reach)) continue;
                    if (from >= 0 && Portal(k, from) < 0) continue;
                    int sc = Dist(az - z, ax - x);
                    if (worker == null)
                    {
                        if (sc < score) { chosen = k; score = sc; }
                        continue;
                    }
                    // Keep the original radius and cardinal preference.
                    // Resolve equal docking cells by approach distance
                    // and signed bearing. A half turn preserves both.
                    int dx = worker.x - x * U, dz = worker.z - z * U;
                    int near = Dist(ax * U - worker.x, az * U - worker.z);
                    int tilt = dx * (az - z) - dz * (ax - x);
                    if (sc > score || sc == score && (near > shortest ||
                        near == shortest && tilt >= bearing)) continue;
                    chosen = k; score = sc; shortest = near; bearing = tilt;
                }
                if (chosen >= 0) return chosen;
            }
            return -1;
        }

        private void RouteBudget() { routeAllowance = legacyRoutes ? 11000 : 9000; urgentAllowance = legacyRoutes ? 0 : 2000; }

        // Reverse wave shared by every unit with this destination. Stop once the
        // current start is connected. Resume in a later tick if the budget ran out.
        private int FlowStep(int start, int goal, bool urgent)
        {
            if (start == goal || goal < 0) return start;
            RouteRequests++;
            int region = regions[start];
            Flow flow = null;
            int candidate = -1, stamp = int.MaxValue;
            for (int i = 0; i < routes.Length; ++i)
            {
                var f = routes[i];
                if (f == null) { candidate = i; break; }
                if (f.goal == goal && f.region == region) { flow = f; break; }
                if (f.goal < 0) { candidate = i; stamp = -1; }
                else if (f.used < stamp) { candidate = i; stamp = f.used; }
            }
            if (flow == null)
            {
                if (routeAllowance <= 0 && (!urgent || urgentAllowance <= 0) || candidate == -1) return -2;
                flow = routes[candidate] ?? (routes[candidate] = new Flow(length, width, legacyRoutes));
                if (flow.tail < length / 8)
                {
                    for (int j = 0; j < flow.tail; ++j) flow.distance[flow.work[j] - flow.offset] = 0;
                }
                else Array.Clear(flow.distance, 0, flow.distance.Length);
                if (!legacyRoutes)
                {
                    int x = sectorEdge[sectorAt[start % width]], z = sectorEdge[sectorAt[start / width]];
                    flow.offset = (z - 1) * width + x - 1;
                }
                flow.goal = goal;
                flow.region = region;
                flow.head = 0; flow.tail = 1; flow.work[0] = goal;
                flow.distance[goal - flow.offset] = 1;
            }
            flow.used = before131 ? Tick : ++routeStamp;
            ushort[] d = flow.distance;
            int offset = flow.offset, local = start - offset;
            while (d[local] == 0 && flow.head < flow.tail && (routeAllowance > 0 || urgent && urgentAllowance > 0))
            {
                int current = flow.work[flow.head++];
                RouteCells++;
                if (routeAllowance > 0) routeAllowance--; else urgentAllowance--;
                for (int i = 0; i < 4; ++i)
                {
                    int n = current + direction[i];
                    if ((legacyRoutes ? !Pass(n) : regions[n] != region) || d[n-offset] != 0) continue;
                    d[n-offset] = (ushort)(d[current-offset] + 1);
                    flow.work[flow.tail++] = n;
                }
            }
            if (d[local] == 0) return flow.head < flow.tail ? -2 : -1;
            int best = start, score = int.MaxValue;
            for (int i = 0; i < 8; ++i)
            {
                // Reverse the scan order on a half turn, including
                // both cardinal and diagonal neighbour checks.
                int slot = !before131 && start > goal ? i ^ 2 : i;
                int k = start + direction[slot];
                int distance = d[k - offset];
                if (distance == 0 || distance >= d[local]) continue;
                if (slot >= 4 && (!RoutePass(start + direction[slot - 4]) || !RoutePass(start + direction[(slot - 3) % 4]))) continue;
                int value = distance * 5 + Math.Min(3, occupancy[k]);
                if (value < score) { score = value; best = k; }
            }
            return best;
        }

        private bool TryPosition(Actor a, int x, int z, bool crowded)
        {
            // Exact half-cell landings round both mirrored positions
            // in the same world direction. Retain the approach cell
            // by at most one fixed-point quantum outside the arrival area.
            // Never increase displacement or alter a player move slot.
            bool travelling = a.order.op == Op.Move || a.order.op == Op.AttackMove;
            if (!before131 && !a.d.air && (a.autoGather || travelling &&
                Dist(a.order.x + (a.slotActive ? a.order.slotX : 0) - a.x,
                     a.order.z + (a.slotActive ? a.order.slotZ : 0) - a.z) > Dist(2 * U, 0)))
            {
                if ((x & (U - 1)) == Half && x != a.x) x += x < a.x ? 1 : -1;
                if ((z & (U - 1)) == Half && z != a.z) z += z < a.z ? 1 : -1;
            }
            if ((uint)x > (uint)((width - 1) * U) || (uint)z > (uint)((Map.height - 1) * U)) return false;
            if (!a.d.air)
            {
                int k = Cell(z) * width + Cell(x);
                int now = Index(a);
                if (k != now)
                {
                    if (!Pass(k) || (crowded && occupancy[k] != 0)) return false;
                    if (a.cx != Cell(x) && a.cz != Cell(z) &&
                        (!Pass(a.cz * width + Cell(x)) || !Pass(Cell(z) * width + a.cx))) return false;
                    occupancy[now]--; occupancy[k]++;
                }
            }
            // Count a displaced vehicle once per tick, including a correction
            // after forward travel. Two changes that cancel leave no motion.
            if (legacySpacing) { if (x != a.x || z != a.z) Movement++; }
            else
            {
                bool moved = a.x != a.stepStartX || a.z != a.stepStartZ;
                bool displaced = x != a.stepStartX || z != a.stepStartZ;
                if (moved != displaced) Movement += displaced ? 1 : -1;
            }
            if (a.quietSince >= 0 && (a.x != x || a.z != z)) a.quietSince = Tick;
            a.x = x; a.z = z;
            return true;
        }

        private int SampleCell(int position, int direction)
        {
            // A straight-line probe exactly on a border belongs to
            // the approach cell, as does its rotated counterpart.
            int cell = Cell(position);
            if (!before131 && direction > 0 && (position & (U - 1)) == Half) cell--;
            return cell;
        }

        // Return true on arrival or confirmed failure. Ground units yield sideways
        // before sharing a congested cell, so opposing formations never hard-lock.
        private bool Travel(Actor a, int destX, int destZ, int tolerance, bool formation = false)
        {
            if (UsesTraffic) return MoveInTraffic(a,destX,destZ,tolerance,formation);
            int step = a.d.step;
            if (formation && a.order.gap > U) tolerance = U / 8;
            if (players[a.owner].tech == 2) step += step * 15 / 100;
            int here = Index(a);
            int tx = destX, tz = destZ;
            int sx = a.order.slotX, sz = a.order.slotZ;
            int farDist = Dist(tx - a.x, tz - a.z);
            bool near = !formation || a.order.gap >= 196 || !legacyRoutes && a.slotActive ||
                farDist < Dist(Math.Max((legacyRoutes ? 5 : 7) * U, Math.Abs(sx) + Math.Abs(sz) + 3 * U), 0);
            if (formation && near)
            {
                a.slotActive = true;
                tx = Clamp(destX + sx, 0, (width - 1) * U);
                tz = Clamp(destZ + sz, 0, (Map.height - 1) * U);
            }
            int dx = tx - a.x, dz = tz - a.z, dist = Dist(dx, dz);
            if (dist <= tolerance * tolerance && (legacyRoutes || !formation || a.d.air || here == Cell(tz) * width + Cell(tx))) return true;
            if (!a.d.air)
            {
                int goal = Cell(tz) * width + Cell(tx), original = goal;
                if (!Pass(goal))
                {
                    goal = Nearby(Cell(tx), Cell(tz), 8, worker: !before131 && a.autoGather ? a : null);
                    if (goal < 0) { Deadlocks++; return true; }
                    if (goal == here) return true;
                    tx = goal % width * U;
                    tz = goal / width * U;
                    dx = tx - a.x; dz = tz - a.z;
                    dist = Dist(dx, dz);
                }
                int next = here;
                bool clear = false;
                // A jam on an otherwise clear strip needs a local yield.
                // Switching to a portal at exactly three blocked steps caused
                // boundary oscillation beside a crowded formation slot.
                if (dist <= Dist((legacyRoutes ? 6 : 12) * U, 0) && (!legacyCollision || a.stuck < 3))
                {
                    clear = true;
                    int n = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dz)) / Half + 1);
                    int prev = here;
                    for (int i = 1; i <= n; ++i)
                    {
                        int k = SampleCell(a.z + dz * i / n, dz) * width + SampleCell(a.x + dx * i / n, dx);
                        if (!Pass(k)) { clear = false; break; }
                        if (!legacyRoutes && Math.Abs(k - prev) > 1 && Math.Abs(k - prev) != width &&
                            (!Pass(prev / width * width + k % width) || !Pass(k / width * width + prev % width)))
                        {
                            clear = false;
                            break;
                        }
                        prev = k;
                    }
                }
                if (!clear)
                {
                    int gate = legacyRoutes ? goal : Portal(here, goal);
                    // A geometrically clear docking square can be boxed in.
                    // For attack orders an inaccessible target may still have
                    // a reachable firing tile within the original weapon range.
                    if (rules141 && gate < 0)
                    {
                        Actor aim = !formation && !a.autoGather && a.victim != 0 ? Get(a.victim) : null;
                        if (aim != null && (aim.x != destX || aim.z != destZ)) aim = null;
                        if (original != goal || aim != null)
                        {
                            int x = original % width, z = original / width;
                            int radius = aim == null ? Math.Max(Math.Abs(goal % width - x), Math.Abs(goal / width - z)) :
                                Math.Min(10, (tolerance + Half) / U);
                            int other = Nearby(x, z, radius, worker: a, from: here, aim: aim, reach: tolerance);
                            if (other == here) return true;
                            if (other >= 0) gate = Portal(here, other);
                        }
                    }
                    bool urgent = a.unloading || a.order.op == Op.Retreat || a.routeWait > 3;
                    next = gate < 0 ? -1 : FlowStep(here, gate, urgent);
                    if (next == -2) { DeferredRoutes++; a.routeWait++; return false; }
                    a.routeWait = 0;
                    if (next < 0 || here == next)
                    {
                        if (next < 0) Deadlocks++;
                        return true;
                    }
                    dx = next % width * U - a.x; dz = next / width * U - a.z;
                    dist = Dist(dx, dz);
                }
            }
            int len = Math.Max(step, (int)Math.Sqrt(dist));
            if (a.airRally && len * len < dist) ++len;
            int mx = dx * step / len, mz = dz * step / len;
            if (Tick - a.lastCellTick > 35)
            {
                a.forceUntil = Tick + 10;
                a.lastCellTick = Tick;
            }
            if (TryPosition(a, a.x + mx, a.z + mz, legacyRoutes ? a.stuck < 4 : a.stuck < 3 && Tick >= a.forceUntil))
            {
                if (legacyRoutes || Index(a) != here) { a.stuck = 0; a.lastCellTick = Tick; }
                return false;
            }
            if (legacyRoutes && formation && near && Dist(tx - a.x, tz - a.z) < Dist(132, 0) && a.stuck >= 2) return true;
            a.stuck++;
            int side = a.preferSide;
            if (a.stuck % 5 == 0) a.preferSide = -side;
            if (!TryPosition(a, a.x - side * mz, a.z + side * mx, true))
                TryPosition(a, a.x + side * mz, a.z - side * mx, true);
            if (a.stuck < 60) return false;
            a.stuck = 0;
            Deadlocks++;
            return true;
        }

        // Effective half-spans in fixed map units. The flying wing needs
        // a wider parking interval than the interceptor and attack plane.
        private static int FlightRadius(Kind kind) =>
            kind == Kind.Tempest ? 220 : kind == Kind.Wisp ? 152 : 162;

        private static readonly int[] FlightAxes = { 64, 45, 0, -45, -64, -45, 0, 45 };

        private void SeparateRalliedAircraft(Actor a)
        {
            int radius = FlightRadius(a.kind), dx = 0, dz = 0, visits = 0, contacts = 0;
            // Nearest cells first. Both the grid extent and the number of
            // occupants examined are bounded even for a mass launch.
            for (int ring = 0; ring <= 4 && contacts < 24 && visits < 96; ++ring)
            for (int z = Math.Max(0, a.cz - ring); z <= Math.Min(Map.height - 1, a.cz + ring) && visits < 96; ++z)
            for (int x = Math.Max(0, a.cx - ring); x <= Math.Min(width - 1, a.cx + ring) && visits < 96; ++x)
            {
                if (Math.Abs(a.cx - x) != ring && Math.Abs(a.cz - z) != ring) continue;
                for (int id = grid[z * width + x]; id != 0 && contacts < 24 && visits < 96; id = byId[id].next)
                {
                    ++visits;
                    var b = byId[id];
                    if (b == a || !b.alive || !b.d.air || !Friend(a.owner, b.owner) ||
                        b.order.op != Op.None && b.order.op != Op.Hold) continue;
                    int vx = a.x - b.x, vz = a.z - b.z;
                    int desired = radius + FlightRadius(b.kind), d2 = Dist(vx, vz);
                    if (d2 >= desired * desired) continue;
                    ++contacts;
                    // Wake previously parked neighbours only through this
                    // arrival's deadline. A fixed/held aircraft never moves.
                    if (b.airRally && b.settleUntil < a.settleUntil) b.settleUntil = a.settleUntil;
                    if (d2 == 0)
                    {
                        int axis = (Math.Min(a.id, b.id) * 3 + Math.Max(a.id, b.id)) & 7;
                        int sign = a.id < b.id ? 1 : -1;
                        vx = sign * FlightAxes[axis];
                        vz = sign * FlightAxes[(axis + 6) & 7];
                        d2 = Dist(vx, vz);
                    }
                    int len = (int)Math.Sqrt(d2);
                    int push = Math.Max(2, b.airRally ? (desired - len + 1) / 2 : desired - len);
                    int px = vx * push / len, pz = vz * push / len;
                    if (d2 < Half * Half)
                    {
                        // Break a collinear approach without a random heading.
                        int sign = ((a.id + b.id) & 1) == 0 ? 1 : -1;
                        dx -= sign * pz / 2;
                        dz += sign * px / 2;
                    }
                    dx += px;
                    dz += pz;
                }
            }
            if (contacts == 0) { a.settleUntil = 0; return; }
            int right = (width - 1) * U, top = (Map.height - 1) * U;
            dx += Clamp(a.x, radius, right - radius) - a.x;
            dz += Clamp(a.z, radius, top - radius) - a.z;
            dx = Clamp(dx, -a.x, right - a.x);
            dz = Clamp(dz, -a.z, top - a.z);
            if (dx == 0 && dz == 0)
            {
                dx = a.x < right / 2 ? Half : -Half;
                dz = a.z < top / 2 ? Half : -Half;
            }
            int cap = a.d.step * 2 / 3;
            int divisor = Math.Max(cap, (int)Math.Sqrt(Dist(dx, dz)) + 1);
            a.yieldX = dx * cap / divisor;
            a.yieldZ = dz * cap / divisor;
        }

        // Preserve the collision fallback for crossing narrow passages. Only
        // troops currently in contact or settling at a rally point request
        // local spacing. Read all neighbours before applying any correction.
        private void MaintainSpacing(int count)
        {
            const int desired = 208;
            for (int i = 0; i < count; ++i)
            {
                var a = live[i];
                if (!a.unit || !a.alive || a.kind == Kind.Harvester) continue;
                if (a.d.air)
                {
                    if (a.airRally && a.order.op == Op.None && a.settleUntil > Tick)
                        SeparateRalliedAircraft(a);
                    continue;
                }
                var op = a.order.op;
                if (op == Op.Move || op == Op.Retreat || op == Op.Hold || op == Op.Patrol) continue;
                if (a.victim != 0 || op == Op.Attack) a.settleUntil = Tick + 20;
                if (a.settleUntil <= Tick) continue;
                // Stagger the local correction for dense attack columns and
                // units responding to a shared rally point. Small squads,
                // normal travel, strikes and speed limits still run at 20 Hz.
                bool denseColumn = op == Op.AttackMove && a.order.gap <= U;
                if (denseColumn && ((Tick + a.id) & 1) != 0) continue;
                int dx = 0, dz = 0, checks = 0;
                int minX = Math.Max(0, a.cx - 2), maxX = Math.Min(width - 1, a.cx + 2);
                int minZ = Math.Max(0, a.cz - 2), maxZ = Math.Min(Map.height - 1, a.cz + 2);
                for (int z = minZ; z <= maxZ && checks < 24; ++z)
                for (int x = minX; x <= maxX && checks < 24; ++x)
                for (int id = grid[z * width + x]; id != 0 && checks < 24; id = byId[id].next)
                {
                    Actor b = byId[id];
                    ++checks;
                    if (a == b || !b.alive || !b.unit || b.d.air || !Friend(a.owner,b.owner)) continue;
                    int vx = a.x - b.x, vz = a.z - b.z, d2 = Dist(vx,vz);
                    if (d2 >= desired * desired) continue;
                    if (d2 < 160 * 160 && b.owner == a.owner && b.order.op == Op.None && b.settleUntil < Tick + 8)
                        b.settleUntil = Tick + 8;
                    if (d2 == 0)
                    {
                        int side = a.id < b.id ? 1 : -1;
                        if (((a.id + b.id) & 1) == 0) dx += side * Half;
                        else dz += side * Half;
                        continue;
                    }
                    int len = (int)Math.Sqrt(d2), push = (desired - len + 1) / 2;
                    dx += vx * push / len;
                    dz += vz * push / len;
                }
                if (dx == 0 && dz == 0) continue;
                int cap = denseColumn ? a.d.step * 3 / 4 : a.d.step * 2 / 3;
                int magnitude = Math.Max(cap,(int)Math.Sqrt(Dist(dx,dz)));
                a.yieldX = dx * cap / magnitude;
                a.yieldZ = dz * cap / magnitude;
            }
            for (int i = 0; i < count; ++i)
            {
                var a = live[i];
                int dx = a.yieldX, dz = a.yieldZ;
                if (dx == 0 && dz == 0) continue;
                a.yieldX = a.yieldZ = 0;
                int cap = a.d.step;
                if (players[a.owner].tech == 2) cap += cap * 15 / 100;
                int vx = a.x + dx - a.stepStartX, vz = a.z + dz - a.stepStartZ;
                int d2 = Dist(vx,vz);
                if (d2 > cap * cap)
                {
                    int length = (int)Math.Sqrt(d2) + 1;
                    vx = vx * cap / length;
                    vz = vz * cap / length;
                }
                int x = a.stepStartX + vx, z = a.stepStartZ + vz;
                if (TryPosition(a,x,z,false)) continue;
                if (x != a.x && Dist(vx,a.z-a.stepStartZ) <= cap * cap && TryPosition(a,x,a.z,false)) continue;
                if (Dist(a.x-a.stepStartX,vz) <= cap * cap) TryPosition(a,a.x,z,false);
            }
        }

        private void UpdateTide()
        {
            if (!Map.tidal) return;
            TideTicks--;
            if (TideTicks == 10 * Hz && TideOpen) EmitGlobal(EventKind.TideWarning);
            if (TideTicks > 0) return;
            TideOpen = !TideOpen;
            TideTicks = (TideOpen ? 35 : 45) * Hz;
            EmitGlobal(EventKind.TideChanged);
            if (UsesTraffic)
            {
                ++wallEpoch;
                Array.Clear(nearWall,0,length);
                graph = laneGraph;
                AllDirty();
                for (int j=0;j<routes.Length;j++) if(routes[j]!=null) routes[j].goal=-1;
                graph = footGraph;
            }
            AllDirty();
            for (int i = 0; i < routes.Length; i++)
                if (routes[i] != null) routes[i].goal = -1;
            if (TideOpen) return;
            for (int i = 0; i < live.Count; i++)
            {
                Actor a = live[i];
                if (!a.alive || !a.unit || a.d.air) continue;
                if (UsesTraffic)
                {
                    if (!SolidClear(a.x,a.z,a.bodyRadius))
                    {
                        int berth = ClearCell(a.kind,a.cx,a.cz,width,a);
                        if (berth >= 0) MoveBody(a,berth%width*U,berth/width*U,true);
                    }
                    continue;
                }
                if (Map.cells[Index(a)] != TerrainKind.Tide) continue;
                int safe = Nearby(a.cx, a.cz, 20, true);
                if (safe < 0) safe = Nearby(a.cx, a.cz, width);
                if (safe < 0) continue;
                occupancy[Index(a)]--;
                if (a.quietSince >= 0) a.quietSince = Tick;
                a.x = safe % width * U; a.z = safe / width * U;
                occupancy[safe]++;
                a.stuck = 0;
            }
        }
    }
}
