using System;

namespace Tide.Sim
{
    public static class Veterancy
    {
        public const int First=120, Second=360, Third=720;
        public const int RecoveryDelay=5*World.Hz;
        public static int Stars(int points) => points>=Third?3:points>=Second?2:points>=First?1:0;
        public static int Threshold(int stars) => stars>=3?Third:stars==2?Second:stars==1?First:0;
        public static int Boost(int value,int stars) => (value*(100+10*stars)+50)/100;
    }

    public static class FieldDamage
    {
        public const int Broken = 100;
        public static bool HasWeapon(Kind k) => k is Kind.Lancer or Kind.Surge or Kind.Bastion
            or Kind.Weaver or Kind.Rook or Kind.Runner or Kind.Carrier or Kind.Modular;

        public static bool Disabled(in EntityState e) => e.weaponDamage >= Broken && HasWeapon(e.kind);
        public static bool Limping(in EntityState e) => Limping(e.kind,e.hp,e.maxHp);
        internal static bool Limping(Kind kind,int hp,int maxHp) =>
            CombinedArms.Infantry(kind) && hp > 0 && hp * 5L <= maxHp * 2L;

        internal enum Zone : byte { Hull, Barrel, Mount }

        // Per direct impact, not a shared RNG stream. Neither scan order nor
        // other fights can alter the result. All arithmetic is fixed-width.
        internal static Zone Contact(int seed, int tick, int source, int victim)
        {
            unchecked
            {
                uint h = (uint)seed ^ (uint)tick * 0x9e3779b9u ^
                         (uint)source * 0x85ebca6bu ^ (uint)victim * 0xc2b2ae35u;
                h ^= h >> 16; h *= 0x7feb352du;
                h ^= h >> 15; h *= 0x846ca68bu;
                h ^= h >> 16;
                uint percentile = h % 100;
                return percentile < 12 ? Zone.Barrel : percentile < 30 ? Zone.Mount : Zone.Hull;
            }
        }

        // Even a heavy direct hit needs at least one further localized hit.
        internal static int Wear(Zone zone,int power) => zone switch
        {
            Zone.Barrel => Math.Min(58, 19 + power),
            Zone.Mount  => Math.Min(48, 12 + power),
            _ => 0
        };
    }

    public sealed partial class World
    {
        private static bool Medical(Actor a) => a.kind == Kind.Medic || a.module == Kind.Medic;
        private static bool Serves(Actor source, Actor target)
        {
            if (Medical(source)) return CombinedArms.Infantry(target.kind);
            if (CombinedArms.Infantry(target.kind)) return false;
            // A mobile repair module works on ground vehicles. A dismounted
            // engineer, a repair truck or a workshop can also service buildings.
            return source.module != Kind.Engineer || target.unit && !target.d.air;
        }

        // Drop stale attacks, including blind fire queued before the mount
        // broke. Keep move, retreat, follow and other non-firing orders.
        private static void CancelFiring(Actor a)
        {
            a.victim = 0;
            int keep = 0;
            for (int i=0; i<a.orderCount; i++)
                if (a.orders[i].op != Op.Attack && a.orders[i].op != Op.ForceFire)
                    a.orders[keep++] = a.orders[i];
            a.orderCount = keep;
            if (a.order.op == Op.Attack || a.order.op == Op.ForceFire) NextOrder(a);
        }

        private void ResolveWeapon(Actor a)
        {
            // All shots for this tick have already landed. A replacement
            // mount must be fitted before the vehicle can fire again.
            if (a.weaponDamage != 0 && a.pendingRepair > 0)
            {
                lastEconomyChange = Tick;
                if (a.disarmed)
                {
                    a.rebuild += a.pendingRepair;
                    if (a.rebuild >= 40)
                    {
                        a.weaponDamage = Math.Max(0, FieldDamage.Broken - a.rebuild);
                        a.rebuild = 0;
                    }
                }
                else a.weaponDamage = Math.Max(0, a.weaponDamage - a.pendingRepair);
            }
            if (a.pendingWear == 0) return;
            a.weaponDamage = Math.Min(FieldDamage.Broken, a.weaponDamage + a.pendingWear);
            a.pendingWear = 0;
            if (a.disarmed) CancelFiring(a);
        }
    }
}
