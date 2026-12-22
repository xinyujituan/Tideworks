using System;
using System.Collections.Generic;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // Resolve transfers after this tick's simultaneous damage, while the
        // spatial grid and collision counts still contain the original units.
        private readonly List<Actor> boarding = new List<Actor>(16);

        private static bool CanBoard(Actor unit, Actor host)
        {
            if (host == null || unit == host || !unit.unit || unit.seated != 0) return false;
            if (host.owner != unit.owner && !(host.kind == Kind.House && host.owner == -1)) return false;
            return CombinedArms.Fits(host.kind, CombinedArms.Count(host.manifest), unit.kind);
        }

        private bool ReachRamp(Actor host, int x, int z)
        {
            int dx = x - host.cx, dz = z - host.cz;
            int reach = host.kind == Kind.Carrier || host.kind == Kind.Modular ? 2 : 3;
            if (Dist(dx,dz) > reach * reach + 1) return false;
            int n = Math.Max(Math.Abs(dx),Math.Abs(dz)) * 2;
            for (int i = 1; i < n; i++)
            {
                int ix = Cell(host.cx * U + dx * U * i / n), iz = Cell(host.cz * U + dz * U * i / n);
                int k = iz * width + ix;
                if (footprint[k] != 0 && footprint[k] != host.id) return false;
                if (!Map.Walkable(ix,iz,TideOpen) && !ClearedGround(k)) return false;
            }
            return true;
        }

        private void ApproachRamp(Actor unit)
        {
            Actor host = Get(unit.order.target);
            if (!CanBoard(unit,host) || !Visible(unit.owner,host)) { NextOrder(unit); return; }
            if (!ReachRamp(host,unit.cx,unit.cz))
            {
                unit.order.x = host.x;
                unit.order.z = host.z;
                bool stopped = Travel(unit,host.x,host.z,Half);
                if (!ReachRamp(host,unit.cx,unit.cz))
                {
                    if (stopped) { Emit(EventKind.Blocked,unit,true); NextOrder(unit); }
                    return;
                }
            }
            boarding.Add(unit);
        }

        private void Refit(Actor host)
        {
            if (host.kind != Kind.Modular) return;
            host.module = host.seated > 0 ? host.passengers[0].kind : Kind.None;
            host.d = CombinedArms.Module(host.module,players[host.owner].faction);
            host.victim = 0;
            if (UsesFieldDamage && !CombinedArms.CanHit(host.kind,host.module,Kind.Core)) CancelFiring(host);
            else if (host.order.op == Op.Attack) NextOrder(host);
        }

        private void FinishBoarding()
        {
            if (boarding.Count == 0) return;
            int moved = 0;
            foreach (var unit in boarding)
            {
                if (!unit.alive || unit.order.op != Op.Board) continue;
                Actor host = Get(unit.order.target);
                if (!CanBoard(unit,host)) { NextOrder(unit); continue; }
                if (!ReachRamp(host,unit.cx,unit.cz)) continue;
                // The first entrant takes control of a neutral block. Other
                // players cannot add passengers, even if they share vision.
                if (host.kind == Kind.House && host.owner == -1)
                {
                    host.owner = unit.owner;
                    host.damageFrom = -1;
                }
                Reveal(players[unit.owner].team,unit.vision,unit.radius,-1);
                unit.vision = -1;
                if (UsesTraffic) UnlinkBody(unit);
                occupancy[Index(unit)]--;
                unit.orderCount = unit.settleUntil = unit.forceUntil = 0;
                Execute(unit,default);
                byId[unit.id] = null;
                ++moved;
                host.passengers ??= new Actor[CombinedArms.Capacity(host.kind)];
                host.manifest = CombinedArms.Add(host.manifest,unit.kind,host.seated);
                host.passengers[host.seated++] = unit;
                Refit(host);
                // The team stream contains only the public hull. Passenger data is owner-only.
                Emit(EventKind.Embarked,host,true);
            }
            boarding.Clear();
            if (moved == 0) return;
            int keep = 0;
            for (int i = 0; i < live.Count; ++i)
            {
                Actor a = live[i];
                if (byId[a.id] != null) live[keep++] = a;
            }
            if (keep < live.Count) live.RemoveRange(keep,live.Count-keep);
            lastEconomyChange = Tick;
        }

        private void InsertPassenger(Actor unit, int cell)
        {
            unit.x = cell % width * U; unit.z = cell / width * U;
            unit.lastCellTick = Tick;
            unit.settleUntil = Tick + 24;
            // Boarding and leaving must not become a free second shot or
            // bypass the opening time of the stationary ambush bonus.
            unit.cooldown = Math.Max(unit.cooldown,Tick + 6);
            if (unit.quietSince >= 0) unit.quietSince = Tick;
            byId[unit.id] = unit;
            int lo = 0, hi = live.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (live[mid].id < unit.id) lo = mid + 1; else hi = mid;
            }
            live.Insert(lo,unit);
            occupancy[cell]++;
            if (UsesTraffic) LinkBody(unit);
            if (unit.kind == Kind.Harvester) SetHarvest(unit,null);
        }

        private int LandingCell(Actor host, int x, int z, Kind passenger)
        {
            int best = -1, score = int.MaxValue;
            int cx = host.cx, cz = host.cz;
            var field = fog[players[host.owner].team];
            for (int iz = Math.Max(1,cz-3); iz <= Math.Min(Map.height-2,cz+3); iz++)
            for (int ix = Math.Max(1,cx-3); ix <= Math.Min(width-2,cx+3); ix++)
            {
                int k = iz * width + ix;
                if ((Map.cells[k] != TerrainKind.Ground && !ClearedGround(k)) || footprint[k] != 0 || occupancy[k] != 0 ||
                    field[k] != 2 || !ReachRamp(host,ix,iz)) continue;
                if (UsesTraffic && !RoomAt(passenger,ix*U,iz*U)) continue;
                int rank = Dist(ix-x,iz-z)*16 + Dist(ix-cx,iz-cz);
                if (rank < score) { best = k; score = rank; }
            }
            return best;
        }

        private string Disembark(int seat, Cmd cmd)
        {
            if (cmd.ids == null || cmd.ids.Length != 1 || cmd.append) return "请单独选择一处载具或楼房";
            Actor host = Get(cmd.ids[0]);
            if (host == null || host.owner != seat || host.seated == 0) return "没有可撤出的己方部队";
            // Positive indices release one specific passenger. Zero releases
            // as many as fit; the rest stay aboard with HP and IDs intact.
            if ((uint)cmd.index > host.seated) return "乘员已变化";
            if (cmd.index != 0 && cmd.kind != Kind.None && host.passengers[cmd.index - 1].kind != cmd.kind)
                return "乘员已变化";
            int limit = cmd.index == 0 ? host.seated : 1;
            int index = cmd.index == 0 ? 0 : cmd.index - 1;
            int x = Rules.Snap(cmd.x), z = Rules.Snap(cmd.z);
            if (Dist(x-host.cx,z-host.cz) > 36) { x = host.cx; z = host.cz; }
            int count = 0;
            while (count < limit)
            {
                int cell = LandingCell(host,x,z,host.passengers[index].kind);
                if (cell < 0) break;
                var unit = host.passengers[index];
                InsertPassenger(unit,cell);
                Emit(EventKind.Disembarked,host,true);
                --host.seated;
                if (index < host.seated) Array.Copy(host.passengers,index+1,host.passengers,index,host.seated-index);
                host.passengers[host.seated] = null;
                ++count;
            }
            if (count == 0) return "出口被堵住了，请先让开";
            host.manifest = 0;
            for (int i = 0; i < host.seated; ++i)
                host.manifest = CombinedArms.Add(host.manifest,host.passengers[i].kind,i);
            Refit(host);
            if (host.kind == Kind.House && host.seated == 0) VacateHouse(host);
            if (count < limit) Emit(EventKind.Blocked,host,true);
            RebuildGrid();
            UpdateVision();
            lastEconomyChange = Tick;
            return "";
        }

        private void VacateHouse(Actor block)
        {
            Reveal(players[block.owner].team,block.vision,block.radius,-1);
            block.vision = -1;
            block.owner = -1;
            block.victim = block.contactTarget = 0;
            block.order = default;
        }

        private void LosePassengers(Actor host, bool killed)
        {
            ref PlayerState p = ref players[host.owner];
            p.units -= host.seated;
            if (killed)
            {
                p.losses += host.seated;
                if (host.damageFrom >= 0) players[host.damageFrom].kills += host.seated;
            }
            Array.Clear(host.passengers,0,host.seated);
            host.manifest = host.seated = 0;
        }

        private static bool GarrisonHas(Actor block, Kind type)
        {
            for (int i = 0; i < block.seated; ++i)
                if (block.passengers[i].kind == type) return true;
            return false;
        }
    }
}
