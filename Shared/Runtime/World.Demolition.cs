using System;
using System.Collections.Generic;

namespace Tide.Sim
{
    // Public topology stays immutable. Each commander sees only alterations
    // observed by their team, including after a replay seek or reconnect.
    public static class Demolition
    {
        public static bool CanClear(MapData map, int x, int z)
        {
            // Keep the permanent outer ring required by the vehicle graph.
            if (x < 2 || z < 2 || x >= map.width - 2 || z >= map.height - 2) return false;
            TerrainKind tile = map.cells[z * map.width + x];
            return tile == TerrainKind.Cliff || tile == TerrainKind.Fixture;
        }

        public static bool Cleared(Snapshot view, int cell) =>
            view != null && view.UsesFrontline && view.terrainDamage?.Length > 0 &&
            Array.BinarySearch(view.terrainDamage, (cell << 8) | 255) >= 0;

        public static int DamageAt(Snapshot view, int cell)
        {
            int[] changes = view.terrainDamage;
            if (changes == null || changes.Length == 0) return 0;
            // Zero damage isn't transmitted. Its insertion point is the
            // first (and only) possible entry for this cell.
            int index = ~Array.BinarySearch(changes, cell << 8);
            return (uint)index < (uint)changes.Length && (changes[index] >> 8) == cell
                ? changes[index] & 255 : 0;
        }

        public static bool Walkable(MapData map, Snapshot view, int x, int z, bool tide = false) =>
            map.Walkable(x, z, tide) || map.Inside(x, z) && Cleared(view, z * map.width + x);
    }

    public sealed partial class World
    {
        // Lazily allocated only when a shell hits a destructible cell. A
        // sparse sorted index keeps snapshots independent of map size.
        private byte[] terrainDamage;
        private readonly List<int> damagedTiles = new List<int>();
        private readonly byte[][] observedDamage = new byte[8][];
        private readonly int[] observedCount = new int[8];

        private bool ClearedGround(int k) => terrainDamage != null && terrainDamage[k] == 255;

        private void ObserveDamage(int team, int k)
        {
            var seen = observedDamage[team] ?? (observedDamage[team] = new byte[length]);
            if (seen[k] == 0) ++observedCount[team];
            seen[k] = terrainDamage[k];
        }

        private void FillDemolition(Snapshot target, int team, bool debug)
        {
            int count = debug ? damagedTiles.Count : observedCount[team];
            if (count == 0) { target.terrainDamage = Array.Empty<int>(); return; }
            if (target.terrainDamage == null || target.terrainDamage.Length != count)
                target.terrainDamage = new int[count];
            var source = debug ? terrainDamage : observedDamage[team];
            int n = 0;
            for (int i = 0; i < damagedTiles.Count; ++i)
            {
                int k = damagedTiles[i];
                if (source[k] > 0) target.terrainDamage[n++] = (k << 8) | source[k];
            }
        }

        partial void HashDemolition(Action<int> add)
        {
            add(damagedTiles.Count);
            foreach (int k in damagedTiles)
            {
                add((k << 8) | terrainDamage[k]);
                for (int team = 0; team < 8; ++team)
                    if (fog[team] != null) add(observedDamage[team]?[k] ?? 0);
            }
        }

        private bool DemolitionOrder(int seat, int x, int z) =>
            Demolition.CanClear(Map, x, z) && observedDamage[players[seat].team]?[z * width + x] != 255;

        private bool FinishedClearing(Actor unit)
        {
            if (!unit.order.demolish || DemolitionOrder(unit.owner, Cell(unit.order.x), Cell(unit.order.z)))
                return false;
            NextOrder(unit);
            return true;
        }

        private void HitTerrain(Actor unit, int x, int z)
        {
            int centre = z * width + x;
            if (!Demolition.CanClear(Map, x, z) || ClearedGround(centre)) return;
            terrainDamage ??= new byte[length];
            TerrainKind tile = Map.cells[centre];
            // A mountain impact works a 3x3 patch. Individual lamp posts
            // and trees are narrow targets. A town ruin falls as one lot.
            int radius = tile == TerrainKind.Fixture ? 0 : 1;
            int left = x - radius, top = z - radius, right = x + radius, bottom = z + radius;
            if (Map.id == SnowTown.Id && tile == TerrainKind.Cliff)
            {
                for (int i = 0; i < SnowTown.Count; ++i)
                {
                    var lot = SnowTown.At(i);
                    if ((uint)(x - lot.x) >= lot.w || (uint)(z - lot.z) >= lot.d) continue;
                    left = lot.x; top = lot.z;
                    right = left + lot.w - 1; bottom = top + lot.d - 1;
                    break;
                }
            }
            int power = unit.d.damage * (tile == TerrainKind.Fixture ? 6 : unit.kind == Kind.Tempest ? 5 : 2);
            bool opened = false;
            for (int iz = top; iz <= bottom; ++iz)
            for (int ix = left; ix <= right; ++ix)
            {
                int k = iz * width + ix;
                if (Map.cells[k] != tile || !Demolition.CanClear(Map, ix, iz) || ClearedGround(k)) continue;
                if (terrainDamage[k] == 0) damagedTiles.Insert(~damagedTiles.BinarySearch(k), k);
                terrainDamage[k] = (byte)Math.Min(255, terrainDamage[k] + power);
                for (int t = 0; t < fog.Length; ++t)
                    if (fog[t] != null && fog[t][k] == 2) ObserveDamage(t, k);
                opened |= terrainDamage[k] == 255;
            }
            if (opened)
            {
                int extent = Math.Max(Math.Max(x - left, right - x), Math.Max(z - top, bottom - z));
                Invalidate(x, z, extent);
            }
        }
    }
}
