using System;
using System.Collections.Generic;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // These orders go through Act, the normal purchase queue and the same
        // action budget as ground waves. ObserveField sees filtered views only.
        private sealed class FieldGroup
        {
            internal EntityState carrier, modular, held;
            internal readonly List<EntityState> vacant = new List<EntityState>(12);
            internal readonly List<EntityState> foot = new List<EntityState>(24);
            internal readonly List<int> riders = new List<int>(4);
            internal int blocks, damaged, marching, reserves, lastAir = -10000;
            internal int nextTruck, nextModule, truck, parkUntil, chassis, equipUntil;
            internal int sinceHold, search = -1, searchStart;
            internal ulong inspected;
            internal int nextLift, nextRefit, nextArmor, nextEngineer, nextBlock;
            internal int host, stage, since, destination, drop, crewUntil, crewHost;
            internal int nextUnload;
            internal void Begin()
            {
                carrier = modular = held = default;
                vacant.Clear(); foot.Clear();
                blocks = damaged = reserves = 0;
                marching = -1;
            }
            internal bool Reserved(in EntityState e, int tick) =>
                e.order == Op.Board || e.kind == Kind.Carrier && (e.manifest != 0 || e.id == host || e.id == truck && tick < parkUntil) ||
                e.kind == Kind.Modular && e.manifest == 0 &&
                    (e.id == crewHost && tick < crewUntil || e.id == chassis && tick < equipUntil) ||
                stage != 0 && riders.Contains(e.id);
            internal void FinishLift(int tick)
            {
                riders.Clear();
                host = stage = 0;
                nextLift = tick + 12 * Hz;
            }
            internal void Ordered(Kind choice,int tick)
            {
                if (choice == Kind.Runner || choice == Kind.Modular || choice == Kind.Carrier)
                    nextArmor = tick + 12 * Hz;
                if (choice == Kind.Carrier) nextTruck = tick + 100 * Hz;
                if (choice == Kind.Modular) nextModule = tick + 70 * Hz;
                if (choice == Kind.Engineer) nextEngineer = tick + 40 * Hz;
            }
        }

        private static int TileDistanceSquared(in EntityState e, int x, int z) =>
            Dist(Rules.Snap(e.x) - x, Rules.Snap(e.z) - z);

        private void ObserveField(FieldGroup g, Snapshot v, int seat, in EntityState e, Def def)
        {
            if (e.owner != seat)
            {
                if (e.owner < 0 && e.kind == Kind.House) g.vacant.Add(e);
                else if (e.owner >= 0 && v.players[e.owner].team != v.players[seat].team &&
                    def.air) g.lastAir = Tick;
                return;
            }
            if (e.progress < 1000) return;
            if (FieldDamage.Disabled(e)) g.damaged += 2;
            if (e.kind == Kind.House)
            {
                ++g.blocks;
                if (g.held.id == 0 || e.hp < g.held.hp) g.held = e;
                return;
            }
            if (e.kind == Kind.Carrier)
            {
                if (g.carrier.id == 0 || g.host == e.id || e.manifest != 0)
                {
                    g.carrier = e;
                    if (g.truck != e.id)
                    {
                        g.truck = e.id;
                        g.parkUntil = Tick + 9 * Hz;
                    }
                }
                return;
            }
            if (e.kind == Kind.Modular && g.modular.id == 0)
            {
                g.modular = e;
                if (g.chassis != e.id)
                {
                    g.chassis = e.id;
                    g.equipUntil = Tick + 6 * Hz;
                }
            }
            if (e.kind == Kind.Harvester || e.kind == Kind.Scout || def.building) return;
            if (e.hp * 4 < 3 * e.maxHp && (!UsesFieldDamage || !CombinedArms.Infantry(e.kind))) ++g.damaged;
            if (e.order == Op.AttackMove && g.marching < 0 &&
                Dist(Rules.Snap(e.dx)-homeX[seat], Rules.Snap(e.dz)-homeZ[seat]) > 30 * 30)
                g.marching = Rules.Snap(e.dz) * width + Rules.Snap(e.dx);
            if (CombinedArms.Infantry(e.kind) && e.order != Op.Board && e.order != Op.Retreat &&
                e.order != Op.Hold && e.order != Op.Attack && e.hp * 2 >= e.maxHp && g.foot.Count < 32)
            {
                if (e.kind == Kind.Guard && TileDistanceSquared(e,homeX[seat],homeZ[seat]) <= 16 * 16) ++g.reserves;
                g.foot.Add(e);
            }
        }

        private Kind CrewFor(Bot b, bool siege)
        {
            var g = b.fieldGroup;
            if (Tick - g.lastAir < 35 * Hz && AirOps.Available(players[b.seat].faction,Kind.Missile,UsesAirOps)) return Kind.Missile;
            if (siege || g.damaged >= 2) return Kind.Engineer;
            return Kind.Guard;
        }

        // Substitute one situational order at a time. Keep the first economy,
        // anti-armor response, tech reserve and primary armor purchase intact.
        private Kind FieldPurchase(Bot bot, PlayerState p, Kind producer, Kind choice, int ground,
            int antiArmor, bool emergency, bool shortage, bool siege, bool preparing)
        {
            var g = bot.fieldGroup;
            int count(Kind k) => bot.owned[(int)k];
            if (preparing || shortage || p.power < p.used || bot.complete[(int)Kind.Harvester] < 2)
                return choice;
            bool air = Tick - g.lastAir < 35 * Hz;
            if (producer == Kind.Barracks)
            {
                if (choice == Kind.Scout || ground < 3) return choice;
                if (air && AirOps.Available(p.faction,Kind.Missile,UsesAirOps) && count(Kind.Missile) == 0 && g.modular.module != Kind.Missile &&
                    p.credits >= Price(Kind.Missile)) return Kind.Missile;
                if (UsesAirOps && AirOps.FlightTroops(p.faction) && count(Kind.Jetpack)<Math.Min(3,ground/5) &&
                    bot.complete[(int)Kind.Yard]>0 && p.credits>460 && !air && !emergency) return Kind.Jetpack;
                if (bot.level > 1 && stations == null && !emergency && g.modular.id != 0 &&
                    g.modular.manifest == 0 && Tick >= g.nextEngineer && count(Kind.Engineer) == 0 &&
                    CrewFor(bot,siege) == Kind.Engineer) return Kind.Engineer;
                if (UsesFieldDamage && !emergency && count(Kind.Guard) + count(Kind.Missile) >= 4 &&
                    count(Kind.Medic) == 0 && p.credits >= Price(Kind.Medic)) return Kind.Medic;
                return choice;
            }
            if (emergency || ground < 5 || Tick < g.nextArmor || choice != Kind.Lancer ||
                bot.plan == 2 || count(Kind.Lancer) == 0 || antiArmor >= 2) return choice;
            bool canFieldTank = !air && !siege && p.credits >= Price(Kind.Runner) &&
                count(Kind.Runner) < Math.Max(1,ground / 6);
            if (canFieldTank && count(Kind.Runner) == 0 &&
                (bot.opening == 2 || count(Kind.Modular) + count(Kind.Carrier) > 0)) return Kind.Runner;
            if (bot.level > 1 && stations == null)
            {
                if (air && count(Kind.Modular) == 0 && Tick >= g.nextModule) return Kind.Modular;
                if (!siege && width >= 89 && ground >= 6 && g.reserves >= 2 && Tick >= g.nextTruck &&
                    count(Kind.Carrier) == 0 && (bot.opening != 1 || count(Kind.Modular) > 0))
                    return Kind.Carrier;
                if (count(Kind.Modular) == 0 && Tick >= g.nextModule && (siege || g.damaged >= 2 || g.reserves >= 1))
                    return Kind.Modular;
            }
            return canFieldTank ? Kind.Runner : choice;
        }

        private bool SetDown(Bot bot, in EntityState host, int objective, string reason)
        {
            int x = Rules.Snap(host.x), z = Rules.Snap(host.z);
            int dx = Math.Sign(objective % width - x), dz = Math.Sign(objective / width - z);
            return Act(bot,new Cmd { op=Op.Disembark, ids=new[]{host.id},
                x=Clamp(x+dx*2,0,width-1), z=Clamp(z+dz*2,0,Map.height-1) },reason);
        }

        private bool StationGuard(Bot bot, bool unloading)
        {
            var g = bot.fieldGroup;
            int best = unloading ? 13 * 13 : 8 * 8, selected = 0, block = 0;
            foreach (var e in g.foot)
            {
                if (e.kind != Kind.Guard || unloading != g.riders.Contains(e.id)) continue;
                foreach (var h in g.vacant)
                {
                    if (h.hp * 2 < h.maxHp || !CombinedArms.CanEnter(h,e,bot.seat)) continue;
                    int d = TileDistanceSquared(e, Rules.Snap(h.x), Rules.Snap(h.z));
                    if (d >= best) continue;
                    best = d; selected = e.id; block = h.id;
                }
            }
            if (selected == 0 || !Act(bot,new Cmd { op=Op.Board, ids=new[]{selected}, target=block },
                unloading ? "下车控制已侦察街区" : "派出步兵据守路口")) return false;
            bot.troops.Remove(selected);
            g.riders.Remove(selected);
            g.nextBlock = Tick + 60 * Hz;
            g.sinceHold = Tick;
            return true;
        }

        private bool MountCrew(Bot bot, int fighters, bool siege)
        {
            var g = bot.fieldGroup;
            var host = g.modular;
            if (host.id == 0 || Tick < g.nextRefit || host.hp * 2 < host.maxHp) return false;
            Kind want = CrewFor(bot,siege);
            if (host.manifest != 0 && (host.module == want || want != Kind.Missile)) return false;
            if (want == Kind.Guard && fighters < 5) return false;
            int selected = 0, best = host.idle || host.order == Op.Move ? 14 * 14 : 6 * 6;
            foreach (var e in g.foot)
            {
                if (e.kind != want || g.riders.Contains(e.id)) continue;
                int d = TileDistanceSquared(e, Rules.Snap(host.x), Rules.Snap(host.z));
                if (d >= best) continue;
                best = d; selected = e.id;
            }
            if (selected == 0) return false;
            if (host.manifest != 0)
            {
                // Only release an existing gunner once a replacement is in
                // reach. Changing crews never resets the vehicle's cooldown.
                int cell = Rules.Snap(host.z) * width + Rules.Snap(host.x);
                return SetDown(bot,host,cell,"调整车组，准备防空");
            }
            if (!Act(bot,new Cmd { op=Op.Board, ids=new[]{selected}, target=host.id },
                "搭载车组，切换为" + CombinedArms.ModuleName(want))) return false;
            bot.troops.Remove(host.id);
            bot.troops.Remove(selected);
            g.crewUntil = g.nextRefit = Tick + 10 * Hz;
            g.crewHost = host.id;
            return true;
        }

        private int ReinforcementGoal(Bot b, in EntityState carrier)
        {
            if (b.spottedId != 0 && Tick - b.seen < 60 * Hz)
                return Rules.Snap(b.goalZ) * width + Rules.Snap(b.goalX);
            if (b.fieldGroup.marching >= 0) return b.fieldGroup.marching;
            // No enemy data: probe the centre if this column has not
            // discovered a base. Never infer a rival's occupied slot.
            int x = width / 2, z = Map.height / 2;
            return TileDistanceSquared(carrier,x,z) > 26 * 26 ? z * width + x : -1;
        }

        private int TransferPoint(in EntityState host, int goal)
        {
            if (goal < 0) return -1;
            int x = Rules.Snap(host.x), z = Rules.Snap(host.z);
            int dx = goal % width - x, dz = goal / width - z;
            int distance = Math.Max(Math.Abs(dx),Math.Abs(dz));
            if (distance < 20) return -1;
            // Dismount outside the objective. Favor a dry exit over a narrow
            // passage and limit each leg to a reasonable response distance.
            int travel = Math.Min(61,distance-8);
            for (int back = 0; back <= 9 && travel - back >= 11; ++back)
            {
                int tx = x + dx * (travel-back) / distance;
                int tz = z + dz * (travel-back) / distance;
                if (Map.Inside(tx,tz) && (Map.cells[tz * width + tx] == TerrainKind.Ground ||
                    observedDamage[players[host.owner].team]?[tz * width + tx] == 255))
                    return tz * width + tx;
            }
            return -1;
        }

        private bool LoadSection(Bot bot, in EntityState carrier, int fighters)
        {
            var g = bot.fieldGroup;
            int goal = ReinforcementGoal(bot,carrier);
            int drop = TransferPoint(carrier,goal);
            if (drop < 0) return false;
            g.riders.Clear();
            int n = Math.Min(3,fighters-4);
            // Fit a spare support soldier only after a guard. Retain the
            // scout for reconnaissance and at least four mobile defenders.
            for (int pass = 0; pass < 2 && g.riders.Count < n; ++pass)
            foreach (var e in g.foot)
            {
                if (g.riders.Count >= n) break;
                if ((pass == 0) != (e.kind == Kind.Guard)) continue;
                if (pass != 0 && (g.riders.Count == 0 || e.kind == CrewFor(bot,false))) continue;
                if (!CombinedArms.CanEnter(carrier,e,bot.seat) ||
                    TileDistanceSquared(e,Rules.Snap(carrier.x),Rules.Snap(carrier.z)) > 17 * 17) continue;
                g.riders.Add(e.id);
            }
            if (g.riders.Count < 2 ||
                !Act(bot,new Cmd { op=Op.Board, ids=g.riders.ToArray(), target=carrier.id },
                    "装甲车接应步兵，保留基地守卫"))
            {
                g.riders.Clear();
                return false;
            }
            foreach (int id in g.riders) bot.troops.Remove(id);
            bot.troops.Remove(carrier.id);
            g.host = carrier.id;
            g.stage = 1;
            g.since = Tick;
            g.destination = goal;
            g.drop = drop;
            return true;
        }

        // The public starting areas on a long map include build sites outside
        // a scout's view of the centre. Late armies survey their perimeter in
        // eight sectors. Keep marching until the chosen cell is actually seen
        // or the route expires. No list of living opponents is consulted.
        private int SearchDistrict(Bot bot, Snapshot v, int fallback)
        {
            var g = bot.fieldGroup;
            if (g.search >= 0 && v.fog[g.search] != 2 && Tick - g.searchStart < 52 * Hz)
                return g.search;
            int x = homeX[bot.seat], z = homeZ[bot.seat];
            foreach (int id in bot.troops)
            {
                var unit = v.Find(id);
                if (unit.id == 0 || FieldDamage.Disabled(unit) || !CombinedArms.CanHit(unit.kind,unit.module,Kind.Core)) continue;
                x = Rules.Snap(unit.x); z = Rules.Snap(unit.z);
                break;
            }
            int best = int.MaxValue, picked = -1;
            ulong flag = 0;
            for (int i = 0; i < 8; ++i)
            {
                int cx = Map.spawnX[i], cz = Map.spawnZ[i];
                if (cx == homeX[bot.seat] && cz == homeZ[bot.seat]) continue;
                for (int j = 0; j < 8; ++j)
                {
                    ulong bit = 1ul << (i * 8 + j);
                    if ((g.inspected & bit) != 0) continue;
                    int offset = j < 4 ? j : j + 1;
                    int tx = cx + (offset % 3 - 1) * 9;
                    int tz = cz + (offset / 3 - 1) * 9;
                    int k = tz * width + tx;
                    if (!Demolition.Walkable(Map,v,tx,tz) || v.fog[k] == 2)
                    {
                        g.inspected |= bit;
                        continue;
                    }
                    int score = Dist(x-tx,z-tz) + (v.fog[k] == 0 ? 0 : 6500);
                    if (bot.lastCamp >= 0 && Tick - bot.lastCampTick < 300 * Hz &&
                        Dist(cx-bot.lastCamp%width,cz-bot.lastCamp/width) < 18 * 18)
                        score -= 12500;
                    if (score >= best) continue;
                    best = score;
                    picked = k;
                    flag = bit;
                }
            }
            g.search = picked;
            g.searchStart = Tick;
            if (picked < 0) g.inspected = 0;
            else g.inspected |= flag;
            return picked < 0 ? fallback : picked;
        }

        private bool ReleaseStragglers(Bot bot, Snapshot v)
        {
            var g = bot.fieldGroup;
            bot.direct.Clear();
            for (int i = g.riders.Count - 1; i >= 0; --i)
            {
                var e = v.Find(g.riders[i]);
                if (e.id == 0 || e.order != Op.Board || e.target != g.host) continue;
                bot.direct.Add(e.id);
                g.riders.RemoveAt(i);
            }
            bool result = bot.direct.Count != 0 && Act(bot,new Cmd { op=Op.Stop, ids=bot.direct.ToArray() },
                "结束等待，未登车步兵改随地面编队");
            bot.direct.Clear();
            return result;
        }

        private bool DirectCarrier(Bot bot, Snapshot v, int fighters, bool danger, bool shortage)
        {
            var g = bot.fieldGroup;
            var carrier = g.carrier;
            if (g.host != 0 && carrier.id != g.host) g.FinishLift(Tick);
            if (carrier.id == 0) return false;
            int x = Rules.Snap(carrier.x), z = Rules.Snap(carrier.z);
            int here = z * width + x;
            int elapsed = Tick - g.since;
            int count = CombinedArms.Count(carrier.manifest);
            if (g.stage == 0)
            {
                // A takeover can find infantry already aboard. Do not leave
                // that force stranded merely because there is no local plan.
                if (count > 0) return SetDown(bot,carrier,here,"交接指挥，释放车载部队");
                if ((!carrier.idle && carrier.order != Op.Move) || danger || shortage || fighters < 6 || Tick < g.nextLift)
                    return false;
                g.nextLift = Tick + 4 * Hz;
                return LoadSection(bot,carrier,fighters);
            }
            if (g.stage == 1)
            {
                if (count < g.riders.Count && elapsed >= 9 * Hz && ReleaseStragglers(bot,v)) return true;
                if (count == 0)
                {
                    if (elapsed > 13 * Hz) g.FinishLift(Tick);
                    return false;
                }
                if (!danger && count < g.riders.Count && elapsed < 9 * Hz) return false;
                if (!danger && carrier.hp * 2 >= carrier.maxHp &&
                    Act(bot,new Cmd { op=Op.Move, ids=new[]{carrier.id}, x=g.drop%width, z=g.drop/width },
                        "装甲运兵车增援前线"))
                {
                    g.since = Tick;
                    g.stage = 2;
                    return true;
                }
                g.stage = 2;
                g.drop = here;
            }
            if (g.stage == 2)
            {
                if (count == 0) { g.FinishLift(Tick); return false; }
                if (Tick < g.nextUnload) return false;
                bool defend = danger && TileDistanceSquared(carrier,homeX[bot.seat],homeZ[bot.seat]) <= 25 * 25;
                if (!defend && TileDistanceSquared(carrier,g.drop%width,g.drop/width) > 3 * 3 && !carrier.idle &&
                    Tick - carrier.lastHit > 2 * Hz && carrier.hp * 2 >= carrier.maxHp && elapsed < 32 * Hz)
                    return false;
                if (SetDown(bot,carrier,g.destination,"抵近目标，卸载增援队"))
                {
                    g.stage = 3;
                    return true;
                }
                g.nextUnload = Tick + 3 * Hz;
                // A crowded doorway cannot strand the entire squad.
                return Act(bot,new Cmd { op=Op.Retreat, ids=new[]{carrier.id} },"调整车位，避让封堵");
            }
            if (count != 0)
            {
                g.stage = 2;
                g.drop = here;
                return false;
            }
            if (!danger && g.blocks == 0 && Tick >= g.nextBlock && StationGuard(bot,true)) return true;
            bot.direct.Clear();
            foreach (var id in g.riders)
            {
                var e = v.Find(id);
                if (e.id > 0 && e.owner == bot.seat && e.order != Op.Board)
                    bot.direct.Add(id);
            }
            int destination = danger ? homeZ[bot.seat] * width + homeX[bot.seat] : g.destination;
            g.FinishLift(Tick);
            bool result = bot.direct.Count > 0 && Act(bot,new Cmd { op=Op.AttackMove, ids=bot.direct.ToArray(),
                x=destination%width, z=destination/width },"下车编队协同推进");
            bot.direct.Clear();
            return result;
        }

        private void DirectFieldGroup(Bot bot, Snapshot v, int fighters, bool danger, bool shortage, bool siege)
        {
            var g = bot.fieldGroup;
            // At most one support order between regular planning passes.
            // Keep capability to leave damaged buildings and restart a push
            // when the mobile army has been depleted.
            // Simple and capture-mode armies use their existing director.
            // A transfer inherited from a human must still release its crew.
            if (bot.level == 1 || stations != null)
            {
                if (g.carrier.manifest != 0 || g.held.id != 0 && fighters == 0)
                {
                    var host = g.carrier.manifest != 0 ? g.carrier : g.held;
                    int cell = Rules.Snap(host.z) * width + Rules.Snap(host.x);
                    SetDown(bot,host,cell,"交接指挥，恢复地面编队");
                }
                return;
            }
            if (DirectCarrier(bot,v,fighters,danger,shortage)) return;
            if (g.held.id != 0 && (g.held.hp * 4 < g.held.maxHp ||
                (fighters <= 2 || shortage && fighters < 5) && Tick - g.held.lastHit > 12 * Hz &&
                (fighters == 0 || Tick - g.sinceHold > 35 * Hz)))
            {
                int home = homeZ[bot.seat] * width + homeX[bot.seat];
                if (SetDown(bot,g.held,home,"撤出受损或孤立驻军"))
                {
                    g.nextBlock = Tick + 50 * Hz;
                    return;
                }
            }
            if (MountCrew(bot,fighters,siege)) return;
            if (!danger && !shortage && fighters >= 7 && bot.waveCount > 0 && Tick >= g.nextBlock &&
                g.vacant.Count > 0 && g.blocks < (fighters >= 13 ? 2 : 1))
            {
                if (!StationGuard(bot,false)) g.nextBlock = Tick + 4 * Hz;
            }
        }
    }
}
