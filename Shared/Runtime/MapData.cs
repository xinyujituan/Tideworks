using System;

namespace Tide.Sim
{
    public sealed class MapData
    {
        public static readonly string[] Names = { "盐港浅滩", "断帆潮门", "锈礁环港", "折光双堤", "云塔高地", "海眼回廊", "雪汀镇", "北境走廊" };
        // Match ids remain stable across the switch to the expanded islands.
        // At 249 cells the corner-to-corner squared distance in 1/128 units
        // is 2,015,363,072, still inside the simulation's Int32 distance key.
        public static readonly int[] Capacities = { 2, 8, 8, 8, 8, 8, 2, 8 };
        public static readonly int[] Widths = { 65, 201, 213, 225, 237, 249, 65, Frontier.Side };
        static readonly int[] previousCapacities = { 2, 2, 4, 4, 8, 8, 2, 8 };
        static readonly int[] previousWidths = { 65, 73, 89, 97, 117, 129, 65, Frontier.Side };
        public static int Side(int map, bool frontline) => (frontline ? Widths : previousWidths)[map];
        public static int Seats(int map, bool frontline) => (frontline ? Capacities : previousCapacities)[map];
        public bool Expanded => width > Frontier.Side;
        public readonly int id, width, height, capacity;
        public readonly bool tidal;
        public readonly string name;
        public readonly TerrainKind[] cells;
        public readonly int[] spawnX, spawnZ;

        public StreetSite[] StreetSites { get; private set; } = Array.Empty<StreetSite>();
        public bool SolidStreets { get; private set; }
        public static MapData Create(int map) => Create(map, false, true, true);
        public static MapData FromView(Snapshot view) => Create(view.map, false, view.UsesManeuvers, view.UsesFrontline);
        // The coastline importer verifies pre-fixture replay maps through
        // this exact two-argument signature, even in the editor.
        internal static MapData Create(int map, bool oldCoast) => Create(map,oldCoast,false);
        internal static MapData Create(int map, bool oldCoast, bool solidStreets) => Create(map,oldCoast,solidStreets,false);
        internal static MapData Create(int map, bool oldCoast, bool solidStreets, bool frontline)
        {
            var board = new MapData(map, oldCoast, frontline) { SolidStreets = solidStreets };
            if (solidStreets) board.StreetSites = StreetSite.Survey(board);
            return board;
        }
        public bool Inside(int x, int z) => (uint)x < (uint)width && (uint)z < (uint)height;
        public bool Walkable(int x, int z, bool open = false)
        {
            if (!Inside(x, z)) return false;
            TerrainKind cell = cells[z * width + x];
            return cell == TerrainKind.Ground || cell == TerrainKind.Bridge || (cell == TerrainKind.Tide && open);
        }

        // Index 0 starts at the southwest base. Higher indices follow the perimeter.
        private MapData(int index, bool oldCoast, bool frontline)
        {
            if ((uint)index >= (uint)Names.Length) throw new ArgumentOutOfRangeException(nameof(index));
            id = index;
            width = height = Side(id, frontline);
            int mid = width / 2, inset = Expanded ? 17 : 11, edge = width - inset - 1;
            capacity = Seats(id, frontline);
            name = Names[id];
            tidal = id != Frontier.Id && (id & 1) == 1;
            cells = new TerrainKind[width * height];
            if (id == Frontier.Id)
            {
                spawnX = new int[capacity];
                spawnZ = new int[capacity];
                Frontier.Fill(cells, spawnX, spawnZ);
                return;
            }
            if (capacity == 2)
            {
                spawnX = new[] { 11, edge };
                spawnZ = new[] { 11, edge };
            }
            else if (capacity == 4)
            {
                spawnX = new[] { 11, edge, edge, 11 };
                spawnZ = new[] { 11, 11, edge, edge };
            }
            else
            {
                spawnX = new[] { inset, mid, edge, edge, edge, mid, inset, inset };
                spawnZ = new[] { inset, inset, inset, mid, edge, edge, edge, mid };
            }

            for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
            {
                int a = x - mid, b = z - mid;
                int ax = Math.Abs(a), az = Math.Abs(b);
                int far = Math.Max(ax, az), near = Math.Min(ax, az);
                int square = a * a + b * b;
                int swell = ((ax * 31 + az * 17 + (a * b > 0 ? 7 : 0)) / 5) % 3;
                TerrainKind cell = TerrainKind.Ground;
                if (far > mid - 2 - swell || ax + az > mid * 2 - 8) cell = TerrainKind.Water;
                else if (Expanded) cell = OuterBasin(a, b, ax, az, far, near, swell);
                else switch (id)
                {
                    case 0:
                        // Two bays pointed at one another flank the central salt road.
                        if (ax < 4 + Math.Max(0, az - 17) / 3 && az > 8 + swell)
                            cell = az >= 18 && az <= 23 ? TerrainKind.Bridge : TerrainKind.Water;
                        else if (ax >= 14 && ax <= 20 && az < 3 - swell) cell = TerrainKind.Cliff;
                        else if (a * b < 0 && ax > 21 && az > 21 && ax + az > 44) cell = TerrainKind.Water;
                        break;
                    case 1:
                        // The shortest diagonal crosses a periodically flooded sill.
                        if (Math.Abs(a + b) < 6 + swell)
                            cell = Math.Abs(a - b) < 14 ? TerrainKind.Tide :
                                   Math.Abs(Math.Abs(a - b) - 31) <= 8 ? TerrainKind.Bridge : TerrainKind.Water;
                        else if (Math.Abs(ax - az) > 22 && far < 30) cell = TerrainKind.Cliff;
                        break;
                    case 2:
                        if (square < 10 * 10 + 12 * swell) cell = TerrainKind.Water;
                        else if (near > 12 && far < 23 && far - near < 6 - swell) cell = TerrainKind.Cliff;
                        else if (near < 4 + swell && far > 22)
                            cell = far > 28 && far < 35 ? TerrainKind.Bridge : TerrainKind.Water;
                        break;
                    case 3:
                        if (Math.Abs(ax - 14) < 4)
                            cell = az < 9 ? TerrainKind.Tide :
                                   Math.Abs(az - 23) <= 5 || az > 35 ? TerrainKind.Bridge : TerrainKind.Water;
                        else if (ax >= 24 && ax < 34 && az < 5 - swell) cell = TerrainKind.Cliff;
                        else if (ax < 6 && az > 27 + swell) cell = TerrainKind.Water;
                        break;
                    case 4:
                        if (near > 10 && near < 25 && far < 32 && far - near > 6 + swell) cell = TerrainKind.Cliff;
                        else if (near >= 18 && near < 26 && far > 34)
                            cell = far > 40 && far < 49 ? TerrainKind.Bridge : TerrainKind.Water;
                        else if (near < 6 - swell && Math.Abs(far - 27) < 4) cell = TerrainKind.Cliff;
                        break;
                    case 5:
                        if (far >= 29 && far <= 35)
                            cell = near < 7 ? TerrainKind.Tide :
                                   Math.Abs(near - 21) <= 5 ? TerrainKind.Bridge : TerrainKind.Water;
                        else if (far > 39 && far < 49 && Math.Abs(near - 23) < 5 - swell) cell = TerrainKind.Cliff;
                        break;
                }

                // Every starting platform is traversable, including each of its exits.
                int clearance = Expanded ? 14 : 9;
                for (int i = 0; i < capacity; i++)
                {
                    int dx = x - spawnX[i], dz = z - spawnZ[i];
                    if (Math.Abs(dx) <= clearance && Math.Abs(dz) <= clearance && far <= mid - 2) { cell = TerrainKind.Ground; break; }
                }
                if (id == 0 && !oldCoast && (CoastRidge(x,z) || CoastRidge(width-1-x,height-1-z)))
                    cell = TerrainKind.Cliff;
                if (id == 6) cell = SnowTown.Cell(x, z, cell);
                cells[z * width + x] = cell;
            }
        }

        // Expansion sites align with the eight approaches to the central
        // basin. Move the working face onto land beside a channel, so a
        // pipeline can reach it at either tide without blocking a bridge.
        internal void Expansion(int slot, bool outer, out int x, out int z)
        {
            int mid = width / 2;
            int scale = outer ? 18 : 10;
            x = (spawnX[slot] - mid) * scale / 25;
            z = (spawnZ[slot] - mid) * scale / 25;
            if (id == 1 && x + z == 0) x -= Math.Sign(x) * 13;
            if (id == 2 && (x == 0 || z == 0))
            {
                if (x == 0) x = Math.Sign(z) * 12;
                else z = -Math.Sign(x) * 12;
            }
            if (id == 3 && x == 0 && !outer) x = Math.Sign(z) * 8;
            x += mid;
            z += mid;
        }

        // Preserve the neutral landmarks in the central basin. The outer
        // shore has separate crossings and flanking routes for eight bases,
        // so a spring tide never splits a team or traps a central army.
        private TerrainKind OuterBasin(int a, int b, int ax, int az, int far, int near, int swell)
        {
            switch (id)
            {
                case 1:
                    int channel = Math.Abs(a - b);
                    if (Math.Abs(a + b) < 6 + swell && channel < 135)
                    {
                        if (channel < 14) return TerrainKind.Tide;
                        if (Math.Abs(channel - 31) <= 8 || Math.Abs(channel - 96) <= 13)
                            return TerrainKind.Bridge;
                        return TerrainKind.Water;
                    }
                    if (far > 24 && far < 32 && near < 6 - swell ||
                        far > 52 && far < 63 && Math.Abs(near - 23) < 5 - swell) return TerrainKind.Cliff;
                    break;
                case 2:
                    if (a*a + b*b < 100 + 12*swell) return TerrainKind.Water;
                    if (near < 4 + swell && far > 22 && far < 73)
                        return Math.Abs(far - 32) <= 4 || Math.Abs(far - 59) <= 6
                            ? TerrainKind.Bridge : TerrainKind.Water;
                    if (near > 12 && far < 23 && far - near < 6 - swell ||
                        far > 47 && far < 64 && Math.Abs(near + far - 88) < 5 - swell)
                        return TerrainKind.Cliff;
                    if (near >= 40 && near < 47 && far > 73 && far < 95)
                        return Math.Abs(far - 84) <= 4 ? TerrainKind.Bridge : TerrainKind.Water;
                    break;
                case 3:
                    if (Math.Abs(ax - 14) < 4 && az < 80)
                    {
                        if (az < 9) return TerrainKind.Tide;
                        return Math.Abs(az - 23) <= 5 || Math.Abs(az - 47) <= 7 || Math.Abs(az - 70) <= 5
                            ? TerrainKind.Bridge : TerrainKind.Water;
                    }
                    if (ax < 6 && az > 27 + swell && az < 60) return TerrainKind.Water;
                    if (ax >= 24 && ax < 34 && az < 5 - swell ||
                        ax >= 55 && ax < 63 && Math.Abs(az - 24) < 12 - swell) return TerrainKind.Cliff;
                    if (Math.Abs(az - 56) < 5 && ax >= 39 && ax <= 82)
                        return Math.Abs(ax - 59) <= 6 ? TerrainKind.Bridge : TerrainKind.Water;
                    break;
                case 4:
                    if (near > 10 && near < 25 && far < 32 && far - near > 6 + swell ||
                        near < 6 - swell && Math.Abs(far - 27) < 4 ||
                        near > 36 && near < 56 && Math.Abs(far - near - 28) < 4 - swell)
                        return TerrainKind.Cliff;
                    if (near >= 18 && near < 26 && far > 34 && far < 89)
                        return Math.Abs(far - 44) <= 4 || Math.Abs(far - 70) <= 6
                            ? TerrainKind.Bridge : TerrainKind.Water;
                    break;
                case 5:
                    if (far >= 29 && far <= 35)
                        return near < 7 ? TerrainKind.Tide :
                               Math.Abs(near - 21) <= 5 ? TerrainKind.Bridge : TerrainKind.Water;
                    if (far > 39 && far < 49 && Math.Abs(near - 23) < 5 - swell ||
                        far > 79 && far < 88 && Math.Abs(near - 39) < 9 - swell) return TerrainKind.Cliff;
                    if (Math.Abs(far - 66) < 5 && near > 12 && near < 56)
                        return Math.Abs(near - 35) <= 7 ? TerrainKind.Bridge : TerrainKind.Water;
                    break;
            }
            return TerrainKind.Ground;
        }

        // The two broken ridges border the road, leaving both resource
        // approaches, the initial construction sites and central route open.
        private static bool CoastRidge(int x, int z)
        {
            if (x >= 6 && x <= 14 && z >= 21 && z <= 24)
            {
                switch (z)
                {
                    case 21: return x == 8 || x == 9 || x == 13;
                    case 22: return x <= 9 || x >= 12;
                    case 23: return x == 7 || x == 8 || x >= 12;
                    case 24: return x == 12 || x == 13;
                }
            }
            if (x < 23 || x > 25 || z < 6 || z > 10) return false;
            return z == 6 ? x != 23 : z == 8 ? x == 24 : true;
        }
    }
}
