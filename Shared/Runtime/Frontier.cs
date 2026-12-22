using System;

namespace Tide.Sim
{
    // Road markings and industrial yards are ground. Obstacles belong to the
    // tile grid (rock) or the authoritative entity list (garrisons and ore).
#pragma warning disable UAL0010, UAL0013 // Fixed map data, never per-match state.
    public static class Frontier
    {
        public const int Id = 7, Side = 177;
        private const int Mid = Side / 2;
        private const byte Paved = 1, Works = 2, Rock = 4;
        public static readonly int[] HouseCells = Towns();
        private static readonly byte[] layout = Survey();
#pragma warning restore UAL0010, UAL0013

        public static bool Road(int x, int z) =>
            (uint)x < Side && (uint)z < Side && (layout[z * Side + x] & Paved) != 0;

        public static bool Industrial(int x, int z) =>
            (uint)x < Side && (uint)z < Side && (layout[z * Side + x] & Works) != 0;

        // Exact right-angle rotation, including the axial starts.
        private static int Turn(int x, int z, int q)
        {
            switch (q)
            {
                case 0: return z * Side + x;
                case 1: return x * Side + Side - 1 - z;
                case 2: return (Side - 1 - z) * Side + Side - 1 - x;
                default: return (Side - 1 - x) * Side + z;
            }
        }

        private static int[] Towns()
        {
            // Each approach has a roadside hamlet, a work camp and an inner
            // customs post. Both sides of the avenue have room for vehicles.
            int[] homes = new int[48];
            for (int q = 0; q < 4; ++q)
            {
                int i = q * 12;
                homes[i++] = Turn(56, 34, q);
                homes[i++] = Turn(56, 44, q);
                homes[i++] = Turn(34, 56, q);
                homes[i++] = Turn(44, 56, q);
                homes[i++] = Turn(79, 35, q);
                homes[i++] = Turn(97, 35, q);
                homes[i++] = Turn(58, 72, q);
                homes[i++] = Turn(72, 58, q);
                homes[i++] = Turn(75, 50, q);
                homes[i++] = Turn(101, 50, q);
                homes[i++] = Turn(76, 82, q);
                homes[i] = Turn(82, 76, q);
            }
            Array.Sort(homes);
            return homes;
        }

        private static void Mark(byte[] cells, int x, int z, byte type)
        {
            for (int q = 0; q < 4; ++q)
            {
                cells[Turn(x, z, q)] |= type;
                cells[Turn(z, x, q)] |= type;
            }
        }

        // Rasterise the centre line and its rounded ends using integers.
        // All routes are short. No float rounding enters either map or art.
        private static void Street(byte[] cells, int ax, int az, int bx, int bz, int radius)
        {
            int dx = bx - ax, dz = bz - az, length = dx * dx + dz * dz;
            int r2 = radius * radius;
            for (int z = Math.Min(az, bz) - radius; z <= Math.Max(az, bz) + radius; ++z)
            for (int x = Math.Min(ax, bx) - radius; x <= Math.Max(ax, bx) + radius; ++x)
            {
                int u = x - ax, v = z - az, projection = u * dx + v * dz, cross = u * dz - v * dx;
                if (projection < 0 ? u * u + v * v > r2 :
                    projection > length ? (x - bx) * (x - bx) + (z - bz) * (z - bz) > r2 :
                    cross * cross > r2 * length) continue;
                Mark(cells, x, z, Paved);
            }
        }

        private static void Roads(byte[] cells)
        {
            // Dual carriageways split around the north/south and east/west
            // mine mouths. Their inner junctions join the freight loop.
            Street(cells, 88, 8, 88, 48, 2);
            Street(cells, 88, 48, 82, 54, 1);
            Street(cells, 82, 54, 82, 64, 1);
            Street(cells, 82, 64, 88, 70, 1);
            Street(cells, 88, 70, 88, 88, 2);
            Street(cells, 64, 64, 88, 64, 1);
            Street(cells, 70, 75, 70, 88, 1);
            Street(cells, 70, 75, 75, 70, 1);
            // Inner service lane between the customs houses. This is already
            // traversable ground. The lane changes neither cover nor speed.
            Street(cells, 70, 79, 88, 79, 1);
            // Radial avenues and the outer urban ring have separate exits
            // towards the rear. A blocked junction never closes a whole base.
            Street(cells, 24, 24, 64, 64, 2);
            Street(cells, 39, 39, 68, 39, 2);
            Street(cells, 68, 39, 77, 30, 2);
            Street(cells, 77, 30, 88, 30, 2);
            Street(cells, 51, 32, 51, 46, 1);
            Street(cells, 51, 46, 61, 56, 1);
            Street(cells, 61, 56, 61, 61, 1);
            Street(cells, 61, 39, 61, 26, 1);
            Street(cells, 61, 26, 48, 26, 1);
            Street(cells, 48, 26, 39, 17, 1);
            Street(cells, 39, 17, 30, 17, 1);
            Street(cells, 30, 17, 22, 25, 1);
            Street(cells, 72, 35, 72, 44, 1);
            Street(cells, 72, 44, 82, 44, 1);
            Street(cells, 82, 44, 88, 38, 1);
        }

        private static bool Oval(int x, int z, int rx, int rz)
        {
            int a = rx * rx, b = rz * rz;
            return x * x * b + z * z * a <= a * b;
        }

        private static bool Ridge(int x, int z)
        {
            // Fold the eight sectors. The outer escarpment, detached spurs
            // and cuttings leave a wide approach on both sides of each town.
            int edge = (x / 3 + x / 7 + 2 * (x / 11)) % 3;
            if (z < 3 + edge || x < 15 || x <= 59 && z <= 9) return true;
            if (Oval(x - 22, z - 11, 10, 4) || Oval(x - 32, z - 9, 7, 3) ||
                Oval(x - 43, z - 10, 8, 4) || Oval(x - 49, z - 14, 6, 3)) return true;
            int crest = z - 17 + (x - 62) / 3;
            if (Oval(x - 61, crest, 7, 5) || Oval(x - 66, z - 11, 5, 4) ||
                Oval(x - 65, z - 22, 3, 5) || Oval(x - 68, z - 26, 2, 3)) return true;
            // The split around the knoll offsets the slower diagonal
            // approach on the other four lanes, without moving a deposit.
            if (Oval(x - 88, z - 54, 4, 2) || Oval(x - 86, z - 56, 2, 1)) return true;
            if (x - z < 10) return false;
            int saddle = z - 50 + (x - 63) / 4;
            return Oval(x - 63, saddle, 6, 3) || Oval(x - 67, z - 47, 3, 3) ||
                Oval(x - 65, z - 53, 3, 2) || Oval(x - 59, z - 49, 2, 2);
        }

        private static byte[] Survey()
        {
            var cells = new byte[Side * Side];
            Roads(cells);
            for (int x = 0; x <= Mid; ++x)
            for (int z = 0; z <= x; ++z)
            {
                if (Ridge(x, z) && (cells[z * Side + x] & Paved) == 0)
                    Mark(cells, x, z, Rock);
                else if ((x >= 67 && x <= 80 && z >= 55 && z <= 66 && x - z < 23) ||
                    (x >= 75 && x <= 84 && z >= 73 && z <= x && x + z >= 153) ||
                    (x >= 55 && x <= 65 && z >= 25 && z <= 32 && x + z >= 83))
                    Mark(cells, x, z, Works);
            }
            return cells;
        }

        internal static void Fill(TerrainKind[] cells, int[] spawnX, int[] spawnZ)
        {
            // R=69 for the axial start, R=49*sqrt(2) for the diagonal.
            // Map capacity order is preserved by World.Deploy for 2-8 seats.
            for (int q = 0; q < 4; ++q)
            {
                int diagonal = Turn(39, 39, q), axial = Turn(Mid, 19, q);
                spawnX[2*q] = diagonal % Side; spawnZ[2*q] = diagonal / Side;
                spawnX[2*q+1] = axial % Side; spawnZ[2*q+1] = axial / Side;
            }
            for (int i = 0; i < cells.Length; ++i)
                cells[i] = (layout[i] & Rock) != 0 ? TerrainKind.Cliff : TerrainKind.Ground;
        }
    }
}
