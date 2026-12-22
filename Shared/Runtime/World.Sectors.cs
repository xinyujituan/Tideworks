using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // Each sector contains one or more locally connected regions. A thin
        // channel cutting a sector in half produces distinct graph vertices;
        // checking sector adjacency alone would route through the sea.
        private const int Sector = 8;
        private struct Gate
        {
            internal int other, first, step, count, link;
        }

        private sealed class Corridor
        {
            internal int end = -1, stamp;
            internal readonly ushort[] forward;
            internal Corridor(int total) { forward = new ushort[total]; }
        }

        private int sectorWidth, sectorHeight;
        private int[] sectorAt, sectorEdge;

        // Each square map has odd width. Mirror the sector boundaries
        // around one seven-cell centre sector. No sector exceeds the
        // eight-cell maximum assumed by the fixed local queue.
        private void Partition()
        {
            if (width != Map.height || (width & 1) == 0) throw new InvalidOperationException("地图尺寸不适合对称分区");
            sectorAt = new int[width];
            if (before131)
            {
                sectorWidth = (width + Sector - 1) / Sector;
                sectorEdge = new int[sectorWidth + 1];
                for (int i = 0; i <= sectorWidth; i++) sectorEdge[i] = Math.Min(width, i * Sector);
            }
            else
            {
                int flank = (width - 7) / 2;
                int bands = (flank + Sector - 1) / Sector;
                sectorWidth = bands * 2 + 1;
                sectorEdge = new int[sectorWidth + 1];
                for (int i = 0; i <= bands; i++)
                {
                    int edge = (flank * i + bands / 2) / bands;
                    sectorEdge[i] = edge;
                    sectorEdge[sectorWidth - i] = width - edge;
                }
            }
            sectorHeight = sectorWidth;
            for (int i = 0; i < sectorWidth; i++)
                for (int j = sectorEdge[i]; j < sectorEdge[i + 1]; j++) sectorAt[j] = i;
        }
        // Both graphs share the same sector partition. Foot nodes are tile
        // centres. A vehicle node sits between four tiles and needs all four.
        private sealed class RouteSurface
        {
            internal bool dirty;
            internal int links;
            internal readonly bool[] sectors;
            internal readonly int[] regions, heads;
            internal readonly Gate[] gates;
            internal readonly Corridor[] corridors = new Corridor[24];
            internal readonly Flow[] routes = new Flow[24];
            internal RouteSurface(int n, int sectors, int boundary)
            {
                this.sectors = new bool[sectors];
                regions = new int[n];
                heads = new int[n+1];
                gates = new Gate[boundary*2+1];
            }
        }
        private RouteSurface footGraph, laneGraph, graph;
        private int[] routeQueue;
        private bool topologyDirty { get => graph.dirty; set => graph.dirty = value; }
        private int gatesUsed { get => graph.links; set => graph.links = value; }
        private bool[] dirtySectors => graph.sectors;
        private int[] regions => graph.regions;
        private int[] heads => graph.heads;
        private Gate[] gates => graph.gates;
        private Corridor[] corridors => graph.corridors;
        private Flow[] routes => graph.routes;
        private bool RoutePass(int k) => Pass(k) && (graph != laneGraph ||
            Pass(k+1) && Pass(k+width) && Pass(k+width+1));
        public long RebuiltSectors { get; private set; }
        public long RoutedRegions { get; private set; }
        public long DeferredRoutes { get; private set; }

        private void InitSectors()
        {
            Partition();
            routeQueue = new int[length];
            int boundary = (sectorWidth - 1) * Map.height + (sectorHeight - 1) * width;
            if (UsesTraffic)
            {
                graph = laneGraph = new RouteSurface(length,sectorWidth * sectorHeight,boundary);
                AllDirty();
            }
            graph = footGraph = new RouteSurface(length,sectorWidth * sectorHeight,boundary);
            AllDirty();
        }

        private void AllDirty()
        {
            topologyDirty = true;
            Array.Fill(dirtySectors, true);
        }

        private void MarkDirty(int x, int z, int r)
        {
            for (int j = sectorAt[Math.Max(z - r, 0)]; j <= sectorAt[Math.Min(z + r, Map.height - 1)]; j++)
            for (int i = sectorAt[Math.Max(x - r, 0)]; i <= sectorAt[Math.Min(x + r, width - 1)]; i++)
                dirtySectors[j * sectorWidth + i] = true;
            topologyDirty = true;
        }

        private void RebuildSector(int sector)
        {
            int firstX = sectorEdge[sector % sectorWidth], firstZ = sectorEdge[sector / sectorWidth];
            int endX = sectorEdge[sector % sectorWidth + 1], endZ = sectorEdge[sector / sectorWidth + 1];
            for (int z = firstZ; z < endZ; ++z) Array.Clear(regions, z * width + firstX, endX - firstX);
            for (int z = firstZ; z < endZ; ++z)
            for (int x = firstX; x < endX; ++x)
            {
                int k = z * width + x;
                if (regions[k] != 0 || !RoutePass(k)) continue;
                int root = k + 1;
                int first = 0, end = 1;
                regions[k] = root;
                routeQueue[0] = k;
                while (first < end)
                {
                    int current = routeQueue[first++];
                    for (int j = 0; j < 4; ++j)
                    {
                        int n = current + direction[j];
                        int ax = n % width, az = n / width;
                        if (ax < firstX || ax >= endX || az < firstZ || az >= endZ || regions[n] != 0 || !RoutePass(n))
                            continue;
                        regions[n] = root;
                        routeQueue[end++] = n;
                    }
                }
            }
            RebuiltSectors++;
        }

        private void AddGate(int from, int to, int first, int step, int count)
        {
            int edge = ++gatesUsed;
            gates[edge] = new Gate { other = to, first = first, step = step, count = count, link = heads[from] };
            heads[from] = edge;
        }

        private void LinkBoundary(int start, int opposite, int stride, int size)
        {
            for (int l = 0; l < size; ++l)
            {
                int a = start + l * stride, b = a + opposite;
                int from = regions[a], to = regions[b];
                if (from == 0 || to == 0) continue;
                int run = 1;
                while (l + run < size && regions[a + run * stride] == from && regions[b + run * stride] == to) run++;
                AddGate(from, to, a, stride, run);
                AddGate(to, from, b, stride, run);
                l += run - 1;
            }
        }

        private void RefreshSectors()
        {
            if (!topologyDirty) return;
            for (int i = 0; i < dirtySectors.Length; i++)
            {
                if (!dirtySectors[i]) continue;
                RebuildSector(i);
                dirtySectors[i] = false;
            }
            Array.Clear(heads, 0, heads.Length);
            gatesUsed = 0;
            for (int i = 1; i < sectorWidth; i++)
                LinkBoundary(sectorEdge[i] - 1, 1, width, Map.height);
            for (int i = 1; i < sectorHeight; i++)
                LinkBoundary((sectorEdge[i] - 1) * width, width, 1, width);
            for (int i = 0; i < corridors.Length; ++i)
                if (corridors[i] != null) corridors[i].end = -1;
            topologyDirty = false;
        }

        private static int Octile(int dx, int dz)
        {
            dx = Math.Abs(dx); dz = Math.Abs(dz);
            return 10 * Math.Max(dx, dz) + 4 * Math.Min(dx, dz);
        }

        // Follow any adjacent region exactly one hop closer. Choose
        // between equal-length alternatives using the actual endpoints,
        // not the order in which boundary runs were enumerated.
        private int Landing(int start, int goal, int from, Corridor path, int hops)
        {
            int sx = start % width, sz = start / width;
            int gx = goal % width, gz = goal / width;
            int best = -1, price = int.MaxValue, bearing = int.MaxValue;
            for (int k = heads[from]; k != 0; k = gates[k].link)
            {
                if (path.forward[gates[k].other] != hops - 1) continue;
                // LinkBoundary appends the two sides consecutively.
                Gate entrance = gates[(k & 1) != 0 ? k + 1 : k - 1];
                int lateral = entrance.step == 1 ? sx - entrance.first % width : sz - entrance.first / width;
                int slot = Clamp(lateral, 0, entrance.count - 1);
                int cell = entrance.first + slot * entrance.step;
                int x = cell % width, z = cell / width;
                int cost = Octile(x - sx, z - sz) + Octile(gx - x, gz - z);
                int cross = (gx - sx) * (z - sz) - (gz - sz) * (x - sx);
                if (cost > price || cost == price && cross >= bearing) continue;
                best = cell; price = cost; bearing = cross;
            }
            return best;
        }

        private int Portal(int start, int goal)
        {
            RefreshSectors();
            int from = regions[start], to = regions[goal];
            if (from == 0 || to == 0) return -1;
            if (from == to) return goal;
            int candidate = 0;
            Corridor path = null;
            for (int i = 0; i < corridors.Length; ++i)
            {
                var c = corridors[i];
                if (c == null) { candidate = i; break; }
                if (c.end == to) { path = c; break; }
                if (c.end < 0 || c.stamp < corridors[candidate].stamp) candidate = i;
            }
            if (path == null)
            {
                path = corridors[candidate] ?? (corridors[candidate] = new Corridor(length + 1));
                path.end = to;
                Array.Clear(path.forward, 0, path.forward.Length);
                path.forward[to] = before131 ? ushort.MaxValue : (ushort)1;
                int first = 0, end = 1;
                routeQueue[0] = to;
                while (first < end)
                {
                    int region = routeQueue[first++];
                    RoutedRegions++;
                    for (int k = heads[region]; k != 0; k = gates[k].link)
                    {
                        int n = gates[k].other;
                        if (path.forward[n] != 0) continue;
                        path.forward[n] = before131 ? (ushort)k : (ushort)(path.forward[region] + 1);
                        routeQueue[end++] = n;
                    }
                }
            }
            path.stamp = Tick;
            int via = path.forward[from];
            if (via == 0) return -1;
            if (!before131) return Landing(start, goal, from, path, via);
            Gate gate = gates[via];
            // Enter the nearest lane instead of making all actors converge
            // on the midpoint of a wide bridge.
            int slot = gate.step == 1 ? start % width - gate.first % width : start / width - gate.first / width;
            return gate.first + Clamp(slot, 0, gate.count - 1) * gate.step;
        }
    }
}
