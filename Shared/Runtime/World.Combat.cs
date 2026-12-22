using System;
using System.Collections.Generic;

namespace Tide.Sim
{
    public sealed partial class World
    {
        private Actor Scan(Actor a, int radius, bool healing)
        {
            int r = (radius + U - 1) / U;
            int best = int.MaxValue;
            Actor chosen = null;
            int minX = Math.Max(a.cx - r, 0), maxX = Math.Min(a.cx + r, width - 1);
            int minZ = Math.Max(a.cz - r, 0), maxZ = Math.Min(a.cz + r, Map.height - 1);
            for (int z = minZ; z <= maxZ; ++z)
            for (int x = minX; x <= maxX; ++x)
            for (int id = grid[z * width + x]; id != 0; id = byId[id].next)
            {
                Actor b = byId[id];
                if (!b.alive || b.owner < 0 || a == b) continue;
                if (healing)
                {
                    if (!Friend(a.owner, b.owner) || !b.ready || b.hp >= b.d.hp && b.weaponDamage == 0) continue;
                    if (UsesFieldDamage && !Serves(a,b)) continue;
                    if (UsesManeuvers && AirOps.FixedWing(b.kind) && !AtBerth(b)) continue;
                }
                else if (Friend(a.owner,b.owner) || !CanEngage(a,b) || !Visible(a.owner,b) ||
                    UsesManeuvers && a.kind==Kind.Spire && AirborneTarget(b) && !Powered(a.owner)) continue;
                int d = Dist(a, b);
                if (d > radius * radius) continue;
                if (!healing)
                {
                    if ((a.kind == Kind.Weaver || a.module == Kind.Missile) && AirborneTarget(b)) d /= 4;
                    if (a.kind == Kind.Rook && b.d.building) d /= 6;
                    if (b.d.damage == 0) d += 2 * U * U;
                }
                else
                {
                    d = d / 8 + b.hp * U * U / b.d.hp;
                    if (b.disarmed) d -= 2 * U * U;
                }
                if (d < best) { best = d; chosen = b; }
            }
            return chosen;
        }

        // A patient can take off or be overrun later in the same step.
        // Only award points for service that survives to settlement.
        private readonly List<(Actor source, Actor patient, int amount)> supportCredits =
            new List<(Actor, Actor, int)>();

        private void Heal(Actor source, int reach, int amount)
        {
            var friend = Scan(source, reach, true);
            if (friend == null) return;
            if (UsesCombinedArms && source.unit) RecordContact(source,friend);
            if(UsesVeterancy && source.unit)
            {
                amount=Veterancy.Boost(amount,Veterancy.Stars(source.experience));
                int missing=Math.Max(friend.d.hp-friend.hp,friend.weaponDamage-friend.rebuild)-friend.pendingRepair;
                if(missing>0)supportCredits.Add((source,friend,Math.Min(amount,missing)));
            }
            friend.pendingRepair += amount;
            source.lastAction = Tick;
        }

        private static bool AtBerth(Actor a) => a.altitude==0 && a.fieldId>0 &&
            (a.flight==FlightStage.Rearming || a.flight==FlightStage.Ready && a.order.op==Op.None);
        private bool OnRunway(Actor a) => UsesManeuvers && AirOps.OnRunway(a.kind,a.altitude);
        private bool AirborneTarget(Actor a) => a.d.air && !OnRunway(a);

        private bool CanEngage(Actor a, Actor b) => !a.disarmed && (config.mission==0 || !PreserveObjective(a,b)) &&
            (!UsesOperations || !Operations.StaticWeapon(a.kind) || Powered(a.owner)) &&
            (a.kind == Kind.House && AirborneTarget(b) ? GarrisonHas(a,Kind.Missile) :
            CombinedArms.CanHit(a.kind,a.module,b.kind,OnRunway(b)));

        private void Support(Actor a)
        {
            if ((Tick + a.id) % a.d.cooldown == 0)
                Heal(a, a.d.reach, a.kind == Kind.Medic ? 12 : a.module == Kind.Medic ? 16 :
                    a.kind == Kind.Engineer ? 7 : a.module == Kind.Engineer ? 12 : players[a.owner].faction == 0 ? 16 : 14);
            Advance(a);
        }

        private void Advance(Actor a)
        {
            ref Order o = ref a.order;
            switch (o.op)
            {
                case Op.Patrol:
                    if (!Travel(a, o.x, o.z, Half, true)) return;
                    if (UsesManeuvers) { AdvancePatrol(a,true); break; }
                    if (a.orderCount != 0) NextOrder(a);
                    else
                    {
                        int x = o.x; int z = o.z;
                        o.x = o.fromX; o.z = o.fromZ; o.fromX = x; o.fromZ = z;
                    }
                    break;
                case Op.Follow:
                    var target = Get(o.target);
                    if (target == null || !Friend(a.owner,target.owner)) { NextOrder(a); return; }
                    o.x = target.x; o.z = target.z;
                    if (Travel(a, o.x, o.z, 2 * U) && a.orderCount > 0) NextOrder(a);
                    break;
                case Op.Retreat:
                case Op.Move:
                case Op.AttackMove:
                    if (Travel(a, o.x, o.z, Half, true))
                    {
                        // Keep large columns at their reserved cells. Rally
                        // orders (gap 0) still need to spread around one point.
                        if (!legacySpacing && (o.op == Op.AttackMove && o.gap != U || o.op == Op.Move && o.gap > U))
                            a.settleUntil = Tick + 40;
                        if (a.airRally)
                            a.settleUntil = a.orderCount == 0 && Dist(o.x - a.x, o.z - a.z) <= Half * Half ? Tick + 120 : 0;
                        int goal=UsesLogistics && a.bodyRadius==Half && o.gap>U && a.orderCount==0 &&
                            Dist(o.x+o.slotX-a.x,o.z+o.slotZ-a.z)<=Dist(U/8,0)?MarchGoal(o):0;
                        NextOrder(a);
                        a.settledGoal=goal;
                        if(goal!=0){a.clearFromX=a.x;a.clearFromZ=a.z;}
                    }
                    break;
            }
        }

        private void Combat(Actor a)
        {
            ref Order order = ref a.order;
            if (a.disarmed) { Advance(a); return; }
            if (UsesManeuvers && order.op==Op.ForceFire) { ForceAtPoint(a); return; }
            if (a.d.damage == 0 || order.op == Op.Move || order.op == Op.Retreat)
            {
                Advance(a);
                return;
            }
            bool fixedPoint = a.d.building || order.op == Op.Hold || order.op == Op.None;
            bool emergency=UsesManeuvers && a.kind==Kind.Spire && !Powered(a.owner);
            int reach=Catalog.WeaponReach(a.d,UsesManeuvers,!emergency,UsesTowerRange);
            Actor victim;
            if (order.op == Op.Attack)
            {
                victim = Get(order.target);
                if (!Visible(a.owner, victim) || victim.owner < 0 || Friend(a.owner,victim.owner) || !CanEngage(a,victim))
                {
                    // A lost contact is followed only as far as its last known point.
                    order.target = 0;
                    order.op = Op.AttackMove;
                    a.victim = 0;
                    victim = null;
                }
                else
                {
                    order.x = victim.x;
                    order.z = victim.z;
                }
            }
            else
            {
                victim = Get(a.victim);
                if(UsesManeuvers && fixedPoint && victim!=null &&
                    (emergency && AirborneTarget(victim) || Dist(a,victim)>Dist(reach+victim.d.size/2*U,0)))
                    victim=null;
                if (victim != null && (victim.owner < 0 || Friend(a.owner,victim.owner) || !CanEngage(a,victim) || !Visible(a.owner, victim) || Dist(a, victim) > Dist((a.d.sight + 2) * U, 0)))
                    victim = null;
            }
            if (victim == null)
            {
                a.victim = 0;
                if ((Tick + a.id) % 5 == 0 || UsesManeuvers && a.d.building && Tick-a.lastHit==1)
                    victim = Scan(a, fixedPoint ? reach : a.d.sight * U, false);
            }
            if (victim == null) { Advance(a); return; }
            a.victim = victim.id;
            int range = reach + victim.d.size / 2 * U;
            if (Dist(a, victim) > range * range)
            {
                if (!fixedPoint)
                {
                    bool stopped = Travel(a, victim.x, victim.z, range);
                    // A transient target on an isolated tile must not pin a
                    // marching group. Explicit attack commands keep their target.
                    if (rules141 && stopped && (order.op == Op.AttackMove || order.op == Op.Patrol))
                        a.victim = 0;
                }
                else a.victim = 0;
                return;
            }
            if (a.cooldown > Tick) return;
            a.lastAction = Tick;
            a.cooldown = Tick + a.d.cooldown*(emergency?3:1);
            RecordContact(a, victim);
            int shot = WeaponImpact(a, victim);
            if (a.kind == Kind.House) shot += (a.seated - 1) * 6;
            Strike(a, victim, UsesNations ? NationalShot(a,victim,shot) : shot);
            if (a.kind != Kind.Surge) return;
            for (int z = Math.Max(0, victim.cz - 2); z <= Math.Min(Map.height - 1, victim.cz + 2); ++z)
            for (int x = Math.Max(0, victim.cx - 2); x <= Math.Min(width - 1, victim.cx + 2); ++x)
            for (int id = grid[z * width + x]; id != 0; id = byId[id].next)
            {
                Actor b = byId[id];
                if (b == victim || b.owner < 0 || AirborneTarget(b) || !b.alive || Friend(a.owner, b.owner) || Dist(b, victim) > Dist(225, 0)) continue;
                Strike(a, b, a.d.damage / 2, splash:true);
            }
        }

        // Bonuses are mutually exclusive and apply once to a direct hit.
        // Target selection, visibility, range and cooldown are checked first.
        private int NationalShot(Actor source, Actor victim, int power)
        {
            if (source.quietSince >= 0)
            {
                if (Tick - source.quietSince >= 3 * Hz) power += power / 5;
                source.quietSince = Tick;
                return power;
            }
            int nation = players[source.owner].faction;
            if (nation == 3 && (source.kind == Kind.Lancer || source.kind == Kind.Surge || source.kind == Kind.Bastion) &&
                FriendlySupport(source,victim,Kind.Scout,6)) return power + power * 15 / 100;
            if (nation == 9 && source.kind == Kind.Spire && !FriendlySupport(source,source,Kind.Spire,8))
                return power + power * 18 / 100;
            return power;
        }

        private bool FriendlySupport(Actor source, Actor around, Kind type, int radius)
        {
            // The grid indexes the previous step, so include a one-cell rim
            // for moving scouts and test exact current distance with integers.
            int reach = radius * U, r = radius + 1;
            for (int z = Math.Max(0, around.cz-r); z <= Math.Min(Map.height-1, around.cz+r); ++z)
            for (int x = Math.Max(0, around.cx-r); x <= Math.Min(width-1, around.cx+r); ++x)
            for (int id = grid[z*width+x]; id != 0; id = byId[id].next)
            {
                var a = byId[id];
                if (a != source && a.kind == type && a.alive && a.ready && Friend(a.owner,source.owner) &&
                    Dist(a,around) <= reach*reach) return true;
            }
            return false;
        }

        private void Strike(Actor source, Actor victim, int power, bool splash=false)
        {
            bool towerVsArmour=UsesVeterancy && source.kind==Kind.Spire &&
                victim.unit && !victim.d.air && !CollisionRules.IsFoot(victim.kind);
            if(towerVsArmour)power=(power*60+50)/100;
            if(UsesVeterancy && source.unit)power=Veterancy.Boost(power,Veterancy.Stars(source.experience));
            if (players[victim.owner].tech == 1) power = power * 88 / 100;
            // Credit only the part that can still hit this target. Defer rank
            // changes so one shell's splash cannot boost its own damage.
            // Blind fire must not reveal hidden contacts via the XP counter.
            if(UsesVeterancy && source.unit && !Friend(source.owner,victim.owner) && Visible(source.owner,victim))
            {
                int effective=Math.Min(Math.Max(1,power),Math.Max(0,victim.hp-victim.pendingDamage));
                source.pendingExperience+=effective;
            }
            if (config.mission!=0 && source.owner==0 && source.kind==Kind.Sniper && victim.hp>victim.pendingDamage)
                MissionAction(Kind.Sniper,victim);
            victim.pendingDamage += Math.Max(1, power);
            if (UsesFieldDamage && !splash && victim.d.damage > 0 && !victim.disarmed && FieldDamage.HasWeapon(victim.kind))
            {
                int wear=FieldDamage.Wear(FieldDamage.Contact(config.seed, Tick, source.id, victim.id), power);
                victim.pendingWear += towerVsArmour ? wear/2 : wear;
            }
            if(UsesManeuvers && victim.d.building)victim.counterfire=source.id;
            if (victim.pendingDamage - power < victim.hp) victim.damageFrom = source.owner;
        }

        private void ResolveDamage()
        {
            foreach(var credit in supportCredits)
                if(credit.patient.alive && (!AirOps.FixedWing(credit.patient.kind)||AtBerth(credit.patient)))
                    credit.source.pendingExperience+=credit.amount;
            supportCredits.Clear();
            int keep = 0;
            bool buildingsChanged = false;
            for (int i = 0; i < live.Count; ++i)
            {
                var a = live[i];
                if (a.owner < 0) { live[keep++] = a; continue; }
                // Settle ground service after all shots for this step. Support
                // crews can't heal a plane that has already started its roll.
                if (UsesManeuvers && a.alive && a.hp<a.d.hp && AirOps.FixedWing(a.kind))
                {
                    if (!AtBerth(a)) a.pendingRepair=0;
                    else if (a.pendingDamage==0 && Tick-a.lastHit>=2*Hz && (Tick+a.id)%5==0 &&
                        Powered(a.owner) && Get(a.fieldId) is {} pad && pad.ready && pad.owner==a.owner && pad.kind==Kind.Hangar)
                        a.pendingRepair+=Math.Max(1,a.d.hp/100);
                }
                if(UsesVeterancy && a.alive && a.unit)
                {
                    a.experience=Math.Min(Veterancy.Third,a.experience+a.pendingExperience);
                    a.pendingExperience=0;
                    if(a.experience==Veterancy.Third && a.pendingDamage==0 && Tick-a.lastHit>=Veterancy.RecoveryDelay &&
                        (a.hp<a.d.hp || a.weaponDamage>0) && (Tick+a.id)%Hz==0)
                        a.pendingRepair+=Math.Max(1,(a.d.hp+25)/50);
                }
                if (a.alive && a.pendingRepair > 0)
                {
                    if (a.hp < a.d.hp) lastEconomyChange = Tick;
                    a.hp = Math.Min(a.d.hp, a.hp + a.pendingRepair);
                }
                if (a.alive && a.pendingDamage > 0)
                {
                    lastEconomyChange = Tick;
                    Damage += Math.Min(a.hp, a.pendingDamage);
                    a.hp -= a.pendingDamage;
                    a.lastHit = Tick;
                    if(UsesManeuvers && a.hp>0 && (a.kind==Kind.Spire || a.kind==Kind.Core || a.kind==Kind.Flak))
                    {
                        var shot=Get(a.counterfire);
                        bool powered=Powered(a.owner);
                        if(shot!=null && !Friend(a.owner,shot.owner) && CanEngage(a,shot) && Visible(a.owner,shot) &&
                            (powered || a.kind==Kind.Core || a.kind==Kind.Spire && !AirborneTarget(shot)) &&
                            Dist(a,shot)<=Dist(Catalog.WeaponReach(a.d,true,powered,UsesTowerRange)+shot.d.size/2*U,0))
                            a.victim=shot.id;
                        a.counterfire=0;
                    }
                    if (a.hp <= 0) Remove(a, true);
                    else if (Tick - a.lastAlert >= 25)
                    {
                        a.lastAlert = Tick;
                        Emit(EventKind.Damaged, a);
                    }
                }
                if(UsesVeterancy && a.alive && a.d.building && !a.ready)AdvanceConstruction(a,Powered(a.owner));
                if (a.alive && (a.pendingWear != 0 || a.weaponDamage != 0)) ResolveWeapon(a);
                a.pendingDamage = a.pendingRepair = 0;
                if (a.alive) live[keep++] = a;
                else
                {
                    if (a.d.building) buildingsChanged = true;
                    byId[a.id] = null;
                }
            }
            if (keep < live.Count) live.RemoveRange(keep, live.Count - keep);
            if (!buildingsChanged) return;
            keep = 0;
            for (int i = 0; i < structures.Count; ++i)
                if (structures[i].alive) structures[keep++] = structures[i];
            if (keep < structures.Count) structures.RemoveRange(keep, structures.Count - keep);
        }
    }
}
