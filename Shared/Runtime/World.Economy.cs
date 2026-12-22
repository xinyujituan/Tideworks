using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        private int shortageSince = -1, lastEconomyChange = -1;
        private bool shortageWarned;
        private readonly int[] liquidAssets = new int[8];
        private static int SaleValue(Actor b) => b.kind == Kind.Core ? 0 : b.d.cost * b.hp / b.d.hp / 2;

        // Even selling every facility at its current value must leave every
        // surviving seat unable to afford any unit. A paid job, construction
        // or repair retains its chance to finish or be cancelled normally.
        private bool NoRecovery()
        {
            var units = Catalog.UnitsFor(UsesCombinedArms);
            if (lastEconomyChange == Tick) return false;
            for (int s = 0; s < players.Length; ++s)
            {
                var p = players[s];
                if (p.eliminated) continue;
                if (p.units != 0) return false;
                liquidAssets[s] = p.credits;
            }
            for (int i = 0; i < structures.Count; ++i)
            {
                var b = structures[i];
                if (!b.alive || players[b.owner].eliminated) continue;
                if (!b.ready || b.repairing) return false;
                // An empty treasury cannot be kept alive by queuing unpaid
                // orders. A paid job behind a promoted order is recoverable.
                if (b.queueCount > 0 && (b.unpaid == null ||
                    Array.IndexOf(b.unpaid,false,0,b.queueCount) >= 0)) return false;
                liquidAssets[b.owner] += SaleValue(b);
            }
            // A core can no longer purchase the cheapest infantry directly.
            // Keep each possible producer when estimating the available sale
            // proceeds. Also consider new construction at its lower-bound cost.
            if (UsesBarracks)
            {
                for (int s = 0; s < players.Length; ++s)
                    if (!players[s].eliminated && liquidAssets[s] >=
                        Price(Kind.Barracks) + Price(Kind.Scout))
                        return false;
                foreach (var b in structures)
                {
                    if (!b.alive || players[b.owner].eliminated) continue;
                    int budget = liquidAssets[b.owner] - SaleValue(b);
                    for (int k = 0; k < units.Length; ++k)
                    {
                        var unit = Recipe(units[k],players[b.owner].faction);
                        if (unit.producer == b.kind && budget >= unit.cost) return false;
                    }
                }
                return true;
            }
            for (int s = 0; s < players.Length; ++s)
            {
                if (players[s].eliminated) continue;
                for (int k = 0; k < units.Length; ++k)
                    if (liquidAssets[s] >= Recipe(units[k],players[s].faction).cost)
                        return false;
            }
            return true;
        }

        private bool EconomyExhausted()
        {
            if (!NoRecovery())
            {
                if (shortageWarned) EmitGlobal(EventKind.EconomyResumed);
                shortageWarned = false;
                shortageSince = -1;
                return false;
            }
            if (shortageSince < 0) shortageSince = Tick;
            int age = Tick - shortageSince;
            if (!shortageWarned && age >= 30 * Hz && Tick + 30 * Hz < config.timeLimit * Hz)
            {
                EmitGlobal(EventKind.EconomyWarning);
                shortageWarned = true;
            }
            if (age < 60 * Hz) return false;
            EmitGlobal(EventKind.EconomyDraw);
            return true;
        }

        // New sites advance only after all attacks land, including on the
        // would-be completion tick. A damaged foundation never gets free HP.
        private void AdvanceConstruction(Actor a,bool powered)
        {
            int span=a.d.hp-a.d.hp/5;
            if(UsesVeterancy)
            {
                if(a.pendingDamage>0)
                {
                    int lost=(a.pendingDamage*a.d.ticks+span-1)/span;
                    a.remaining=Math.Min(a.d.ticks,a.remaining+lost);
                    return;
                }
                if(Tick-a.lastHit<2*Hz)return;
            }
            if(!powered && a.d.power<0 && (Tick&1)!=0)return;
            int old=a.d.hp-a.remaining*span/a.d.ticks;
            --a.remaining;
            int expected=a.d.hp-a.remaining*span/a.d.ticks;
            a.hp+=expected-old;
            if(UsesVeterancy)a.hp=Math.Min(expected,a.hp);
            if(a.remaining>0)return;
            a.ready=true;
            Power(a,1);
            Emit(EventKind.Built,a);
        }

        private void Produce(Actor a)
        {
            ref PlayerState p = ref players[a.owner];
            bool powered = Powered(a.owner);
            if (!a.ready)
            {
                if(!UsesVeterancy)AdvanceConstruction(a,powered);
                return;
            }
            if (a.repairing && Tick % 5 == 0)
            {
                if (p.credits > 0 && a.hp < a.d.hp)
                {
                    Spend(a.owner, 1);
                    a.hp = Math.Min(a.d.hp, a.hp + (p.faction == 0 ? 9 : 6));
                }
                if (p.credits == 0 || a.hp >= a.d.hp) a.repairing = false;
            }
            if (UsesOperations && !powered && Operations.StaticWeapon(a.kind)) a.victim=a.counterfire=0;
            else if (a.kind == Kind.Core || (powered || UsesManeuvers) && a.kind==Kind.Spire || powered && a.kind==Kind.Flak) Combat(a);
            else if (powered && a.kind == Kind.Workshop && (Tick + a.id) % 12 == 0)
                Heal(a, (UsesNations && p.faction == 0 ? 7 : 6) * U,
                    (p.faction == 0 || UsesNations && p.faction == 5 ? 12 : 8) + (p.tech == 1 ? 6 : 0));
            if (a.queueCount == 0 || !FundHead(a)) return;
            if (a.work[0] > 0)
            {
                if (!powered && Tick % (UsesNations && p.faction == 6 ? 2 : 3) != 0) return;
                int work=p.tech == 2 && Tick % 6 == 0 ? 2 : 1;
                if(UsesManeuvers && powered)
                {
                    // 20 Hz permits an exact 5% step. Stagger the extra work across
                    // structures to avoid a single production spike every second.
                    int gain=Catalog.ProductionBonus(a.kind,workshops[a.owner,(int)a.kind])/5;
                    if(gain>0 && ((Tick+a.id)*gain)%Hz<gain)work++;
                }
                a.work[0]-=work;
                if (a.work[0] > 0) return;
                a.work[0] = 0;
            }
            if (a.blocked && (Tick + a.id) % 10 != 0) return;
            var d = Recipe(a.queue[0],p.faction);
            int cell = UsesTraffic ? TrafficExit(a,d.kind) : d.air ? Index(a) : ExitCell(a);
            if (cell < 0 || p.units >= Catalog.UnitLimit)
            {
                if (!a.blocked) Emit(EventKind.Blocked, a, true);
                a.blocked = true;
                return;
            }
            var unit = Spawn(a.owner, a.queue[0], cell % width, cell / width);
            a.lastAction = Tick;
            p.produced++;
            if (config.mission!=0 && a.owner==0) MissionDelivery(unit.kind);
            DeleteJob(a, 0);
            // A changeover must follow a completed delivery. Cancellation
            // and queue promotion grant no discount and cannot stack it.
            if (UsesNations && p.faction == 8 && a.kind == Kind.Yard && a.queueCount > 0 &&
                a.queue[0] != unit.kind && a.work[0] == Recipe(a.queue[0],p.faction).ticks)
                a.work[0] -= a.work[0] / 5;
            Emit(EventKind.Trained, unit, true);
            if (UsesAirOps && AirOps.FixedWing(unit.kind)) { AssignHangar(unit,a); return; }
            if (unit.kind == Kind.Harvester)
            {
                var mine = Get(a.rallyTarget);
                bool fixedMine = mine != null && Visible(a.owner, mine);
                if (!fixedMine) mine = UsesTraffic ? SelectServiceLane(a) : NearestMine(unit);
                SetHarvest(unit, mine);
                if (UsesAirOps) unit.order.fixedMine = fixedMine;
            }
            else if (a.rallyX != a.x || a.rallyZ != a.z)
                Execute(unit, new Order { op = Op.AttackMove, x = a.rallyX, z = a.rallyZ });
            else if (unit.kind==Kind.Rotor && UsesAirOps)return;
            else if (d.air)
            {
                int x = a.x + 3 * U;
                if (rules141 && x > (width - 1) * U) x = a.x - 3 * U;
                Execute(unit, new Order { op = Op.Move, x = x, z = a.z });
            }
            if (rules141 && d.air) unit.airRally = true;
        }

        // A free tile between two structures may still be a sealed pocket.
        // Limit the search to a small square around the producer. Occupied
        // road cells are traversable once the formation moves away.
        private bool LeadsOut(Actor producer, int start)
        {
            const int radius = 9, side = 2 * radius + 1;
            Span<byte> seen = stackalloc byte[side * side];
            seen.Clear();
            int x = producer.cx, z = producer.cz;
            int head = 0, tail = 1;
            routeQueue[0] = start;
            seen[(start / width - z + radius) * side + start % width - x + radius] = 1;
            while (head < tail)
            {
                int k = routeQueue[head++];
                for (int i = 0; i < 4; ++i)
                {
                    int n = k + direction[i];
                    if ((uint)n >= (uint)length || !Pass(n) || Math.Abs(n % width - k % width) > 1) continue;
                    int dx = n % width - x, dz = n / width - z;
                    if (Math.Abs(dx) >= radius || Math.Abs(dz) >= radius) return true;
                    int index = (dz + radius) * side + dx + radius;
                    if (seen[index] != 0) continue;
                    seen[index] = 1;
                    routeQueue[tail++] = n;
                }
            }
            return false;
        }

        private int ExitCell(Actor a, bool requireLane = false)
        {
            int r = a.d.size / 2 + 1, chosen = -1, score = int.MaxValue;
            int x0 = homeX[a.owner], z0 = homeZ[a.owner];
            bool flip = !before131 && (z0 > width / 2 || z0 == width / 2 && x0 > width / 2);
            int tx = Cell(a.rallyX), tz = Cell(a.rallyZ);
            if (!before131 && a.queue[0] == Kind.Harvester &&
                a.rallyTarget == 0 && a.rallyX == a.x && a.rallyZ == a.z)
            {
                var mine = NearestMine(a);
                if (mine != null) { tx = mine.cx; tz = mine.cz; }
            }
            for (int z = a.cz - r; z <= a.cz + r; z++)
            for (int x = a.cx - r; x <= a.cx + r; x++)
            {
                if (Math.Abs(x - a.cx) != r && Math.Abs(z - a.cz) != r || !Map.Inside(x, z)) continue;
                int k = z * width + x;
                if (occupancy[k] != 0 || !Pass(k)) continue;
                int d = Dist(x - tx, z - tz);
                if (d > score || d == score && !flip) continue;
                if (requireLane && !LeadsOut(a, k)) continue;
                score = d; chosen = k;
            }
            if (rules141 && !requireLane && chosen >= 0 && !LeadsOut(a, chosen))
            {
                int alternate = ExitCell(a, true);
                if (alternate >= 0) return alternate;
            }
            return chosen;
        }

        // A newly commissioned truck has no explicit harvesting order.
        // Price the round trip and the workers already assigned to each vein
        // using only the owner's logistics and currently visible deposits.
        // Reused scratch indexed by ore id. Index the live assignments once
        // per decision, so an eight-player map with many visible pits does not
        // scan every infantryman once per pit. Include same-tick new trucks.
        private int[] laneUse=Array.Empty<int>();
        private void CountServiceLanes(Actor plant)
        {
            int n=ore[ore.Count-1].id+1;
            if(laneUse.Length<n)laneUse=new int[n];
            else Array.Clear(laneUse,0,n);
            for(int i=0;i<live.Count;i++)
            {
                var worker=live[i];
                if(worker!=plant && worker.owner==plant.owner && worker.autoGather && worker.alive &&
                    (uint)worker.order.target<(uint)n)laneUse[worker.order.target]++;
            }
        }

        private Actor SelectServiceLane(Actor plant)
        {
            int seat=plant.owner, team=players[seat].team;
            bool counted=false;
            Actor best=null;
            int value=int.MaxValue;
            for(int j=0;j<ore.Count;j++)
            {
                var m=ore[j];
                if (oreLeft[j*8+team]<=0 || fog[team][Index(m)]!=2 || !m.alive) continue;
                if (UsesAirOps && (m.hp == 0 || plant.autoGather && !CanServiceMine(plant, m))) continue;
                int outward=Octile(plant.x-m.x,plant.z-m.z);
                int inbound=int.MaxValue;
                for(int k=0;k<structures.Count;k++)
                {
                    var b=structures[k];
                    if(b.owner!=seat || !b.alive || !b.ready || (b.kind!=Kind.Depot && (UsesRefinerySlots || b.kind!=Kind.Core))) continue;
                    inbound=Math.Min(inbound,Octile(b.x-m.x,b.z-m.z));
                }
                if(inbound==int.MaxValue)continue;
                if(!counted){CountServiceLanes(plant);counted=true;}
                int assigned=laneUse[m.id];
                // Two short shuttle lanes fit naturally between the starter
                // depot and mine. Additional vehicles need perimeter space.
                int price=outward+inbound*2+Math.Max(0,assigned-1)*150*U;
                if(price>=value)continue;
                best=m;value=price;
            }
            return best??NearestMine(plant);
        }

        private Actor NearestMine(Actor a)
        {
            int best = int.MaxValue;
            Actor chosen = null;
            int team = players[a.owner].team;
            for (int i = 0; i < ore.Count; i++)
            {
                if (oreLeft[i * 8 + team] <= 0) continue;
                Actor mine = ore[i];
                if (UsesAirOps && fog[team][Index(mine)] == 2 &&
                    (mine.hp == 0 || a.autoGather && !CanServiceMine(a,mine))) continue;
                int d = Dist(a, mine);
                if (d >= best) continue;
                // When a vein is exhausted, skip a visible automatic
                // replacement whose entire docking ring is unreachable.
                // Never probe forgotten ore, change an explicit harvest
                // order, or use a building as the search origin.
                if (rules141 && !UsesAirOps && a.autoGather && fog[team][Index(mine)] == 2 && !Adjacent(a, mine) &&
                    Nearby(mine.cx, mine.cz, mine.d.size / 2 + 1, worker: a, from: Index(a)) < 0)
                    continue;
                chosen = mine; best = d;
            }
            return chosen;
        }

        private Actor DropOff(Actor a)
        {
            int best = int.MaxValue;
            // A truck can cross the depot/core distance bisector every tick
            // while following a bend. Keep the assigned unloading bay while
            // moving, unless already within reach of another receiver. A
            // failed route, stalled approach or new wall permits a new choice.
            Actor reserved = null;
            if (UsesManeuvers && a.autoGather && a.unloading && a.dockId != 0 && a.dockEpoch == wallEpoch &&
                (a.yieldTo != 0 ? DelayedHauler(a) && Tick <= a.yieldUntil :
                 a.stuck == 0 && a.progressTick > 0 && Tick-a.progressTick <= 64))
            {
                var prior = Get(a.dockId);
                if (prior != null && prior.owner == a.owner && prior.alive && prior.ready &&
                    prior.noBerthEpoch != wallEpoch && (prior.kind == Kind.Core || prior.kind == Kind.Depot))
                    reserved = prior;
            }
            Actor dest = null, waiting = null;
            for (int i = 0; i < structures.Count; i++)
            {
                var b = structures[i];
                if (!b.alive || !b.ready || b.owner != a.owner || (b.kind != Kind.Core && b.kind != Kind.Depot)) continue;
                int d = Dist(a, b);
                if (d >= best) continue;
                // Construction can remove the last legal bay at the nearest receiver.
                // Retain cargo and the order even when every receiver is closed.
                if (UsesManeuvers && b.noBerthEpoch == wallEpoch && !OnApron(a,b))
                {
                    if (waiting == null) waiting = b;
                    continue;
                }
                best = d; dest = b;
            }
            if (reserved != null && dest != reserved && (dest == null || !OnApron(a, dest))) return reserved;
            return dest ?? waiting;
        }

        private static bool Adjacent(Actor a, Actor target)
        {
            // The full neighbouring cell is reachable. Its outer half must
            // count, otherwise path arrival can pre-empt the unloading action.
            int border = (target.d.size / 2 + 1) * U + Half;
            return Math.Abs(a.x - target.x) <= border && Math.Abs(a.z - target.z) <= border;
        }

        private void Harvest(Actor a)
        {
            if (UsesOperations && a.autoGather && (Tick+a.id)%2==0)
                ClearOreLane(a,InletNear(a));
            if (!a.unloading)
            {
                var mine = Get(a.order.target);
                if (UsesAirOps && WaitForOre(a, ref mine)) return;
                if (mine == null && !a.unloading)
                {
                    if (a.order.target != 0 && fog[players[a.owner].team][Cell(a.order.z) * width + Cell(a.order.x)] != 2)
                    {
                        Travel(a, a.order.x, a.order.z, U);
                        return;
                    }
                    if (a.orderCount != 0 && a.cargo == 0) { NextOrder(a); return; }
                    mine = NearestMine(a);
                    if (mine == null)
                    {
                        if (a.cargo == 0) { NextOrder(a); return; }
                        a.unloading = true;
                    }
                    else SetHarvest(a, mine);
                }
                if (mine != null && !a.unloading)
                {
                    if (UsesTraffic)
                    {
                        if (!OnApron(a,mine)) { if (Tick>=a.retryTick) ApproachDock(a,mine); return; }
                        a.dockId=0;
                    }
                    else if (!Adjacent(a, mine)) { Travel(a, mine.x, mine.z, U); return; }
                    if ((Tick + (before131 ? a.id : a.workerPhase)) % 5 != 0) return;
                    int take = Math.Min(Math.Min(6, Pickup - a.cargo), mine.hp);
                    a.cargo += take;
                    if (UsesAirOps && take == mine.hp) ScheduleOre(mine);
                    mine.hp -= take;
                    a.lastAction = Tick;
                    if (mine.hp == 0)
                    {
                        if (!UsesAirOps) Stamp(mine, 0);
                        Emit(EventKind.Depleted, mine);
                    }
                    if (a.cargo >= Pickup || mine.hp == 0) a.unloading = true;
                    return;
                }
            }
            if (UsesRefinerySlots)
            {
                if (!FinishDelivery(a)) return;
            }
            else
            {
                Actor dest = DropOff(a);
                if (dest == null) { NextOrder(a); return; }
                if (UsesTraffic)
                {
                    if (!OnApron(a,dest)) { if (Tick>=a.retryTick) ApproachDock(a,dest); return; }
                    a.dockId=0;
                }
                else if (!Adjacent(a, dest)) { Travel(a, dest.x, dest.z, U); return; }
            }
            ref PlayerState p = ref players[a.owner];
            p.credits += a.cargo;
            p.gathered += a.cargo;
            if (config.mission!=0 && a.owner==0 && a.cargo>0) lastMissionIncome=Tick;
            if (a.cargo > 0) lastEconomyChange = Tick;
            a.lastAction = Tick;
            a.cargo = 0;
            a.unloading = false;
            if (a.orderCount > 0) NextOrder(a);
            else if (UsesAirOps && !a.order.fixedMine) ReassignMiner(a);
        }

        private void Remove(Actor a, bool killed)
        {
            a.hp = 0;
            if (a.owner < 0) return;
            if (a.seated > 0) LosePassengers(a,killed);
            if (a.kind == Kind.House)
            {
                if (!killed) { a.hp = a.d.hp; VacateHouse(a); return; }
                Stamp(a,0);
                Emit(EventKind.Destroyed,a);
                Reveal(players[a.owner].team,a.vision,a.radius,-1);
                a.vision = -1;
                return;
            }
            ref PlayerState p = ref players[a.owner];
            if (a.d.building)
            {
                if (a.ready) Power(a, -1);
                if (UsesOperations && !Powered(a.owner))
                    foreach (var weapon in structures)
                        if (weapon.owner==a.owner && Operations.StaticWeapon(weapon.kind)) weapon.victim=weapon.counterfire=0;
                p.buildings--;
                Stamp(a, 0);
                for (int q = 0; q < a.queueCount; ++q) RefundJob(a,q);
                a.queueCount = 0;
            }
            else
            {
                if (UsesTraffic) UnlinkBody(a);
                p.units--;
                if (!a.d.air) occupancy[Index(a)]--;
            }
            Reveal(p.team, a.vision, a.radius, -1);
            a.vision = -1;
            if (killed)
            {
                if (MaintainBenchmark && a.d.building) lostSites.Add(a);
                Emit(EventKind.Destroyed, a);
                if (a.damageFrom >= 0) players[a.damageFrom].kills++;
                p.losses++;
            }
        }
    }
}
