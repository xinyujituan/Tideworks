using System;

namespace Tide.Sim
{
    // One square = 128 fixed units. A hull fits inside its disc even while turning.
    // Altitude separates airframes from ground traffic. Buildings use their entire pad.
    public static class CollisionRules
    {
        public const int Tile = 128;
        public static bool IsFoot(Kind kind) => CombinedArms.Infantry(kind);
        public static bool CanCrush(Kind kind) => kind == Kind.Runner || kind == Kind.Bastion;

        public static int Radius(Kind kind) => kind switch
        {
            Kind.Guard or Kind.Engineer or Kind.Scout or Kind.Missile or Kind.Medic or Kind.Sniper or Kind.Spy => 64,
            Kind.Drone => 84,
            Kind.Harvester or Kind.Lancer or Kind.Surge or Kind.Mender or Kind.Bastion or
            Kind.Weaver or Kind.Rook or Kind.Runner or Kind.Carrier or Kind.Modular => 128,
            Kind.Rotor => 230,
            Kind.Jetpack => 84,
            Kind.Tempest => 220,
            Kind.Wisp => 152,
            Kind.Glider => 162,
            _ => 0
        };

        public static bool HitsPad(int x, int z, int radius, int cx, int cz, int half)
        {
            int dx = Math.Max(0, Math.Abs(x - cx) - half);
            int dz = Math.Max(0, Math.Abs(z - cz) - half);
            return dx * dx + dz * dz < radius * radius;
        }
    }
}
