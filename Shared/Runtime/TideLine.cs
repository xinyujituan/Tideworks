using System;

namespace Tide.Sim
{
    [Serializable]
    public struct LineNode
    {
        public int id, x, z, links, home, owner, captor, progress;
        public bool beacon, linked, contested;
    }

    public static class TideLine
    {
        public const int Mode = 2, Goal = 300, Radius = 3, CaptureTicks = 120,
            PulseTicks = 20, PumpCredits = 6, Count = 7;

        public static bool Supports(int map, int seats) =>
            (map == 0 || map == 3 || map == 4 || map == 5 || map == 6 || map == Frontier.Id) &&
            (seats == 2 || seats == 4 || seats == 8) && seats <= MapData.Capacities[map];

        public static string Validate(MatchConfig config)
        {
            if (config == null || config.victory != Mode || config.seats == null) return "潮线争夺的配置不完整";
            if (config.tutorial) return "教学模式不能开启潮线争夺";
            if (!Supports(config.map, config.seats.Length)) return "潮线争夺支持盐港、双堤、云塔、海眼、雪汀镇或北境走廊，人数为 2、4 或 8";
            int first = -1, second = -1, count = 0;
            foreach (var seat in config.seats)
            {
                if (seat == null || (uint)seat.team > 7) return "请为所有席位选择队伍";
                int team = seat.team;
                if (first < 0) first = team;
                if (team == first) count++;
                else if (second < 0) second = team;
                else if (second != team) return "潮线争夺限两支队伍";
            }
            return count * 2 == config.seats.Length ? "" : "潮线争夺要求两队人数相同";
        }

        public static string Name(int id)
        {
            switch (id)
            {
                case 0: return "甲岸一泵";
                case 1: return "甲岸二泵";
                case 2: return "西线信标";
                case 3: return "中央信标";
                case 4: return "东线信标";
                case 5: return "乙岸一泵";
                case 6: return "乙岸二泵";
                default: return "";
            }
        }

        // All sites rotate as id -> 6 - id. Equal teams occupy antipodal
        // quays. In a duel the front runs diagonally across the estuary.
        internal static LineNode Site(int map, int seats, int first, int second, int id, bool frontline = true)
        {
            int mid = MapData.Side(map, frontline) / 2;
            int x = mid, z = mid, side = id > 3 ? 6 - id : id, links;
            bool duel = seats == 2;
            if (side < 2)
            {
                if (mid > Frontier.Side / 2)
                {
                    x = 34; z = 49;
                    if (side == 1)
                    {
                        if (duel) { int t = x; x = z; z = t; }
                        else x = 2 * mid - x;
                    }
                }
                else if (duel)
                {
                    switch (map)
                    {
                        case 0:
                        case 6: x = 16; z = 23; break;
                        case 3: x = 20; z = 28; break;
                        case 4: x = 24; z = 36; break;
                        default: x = 21; z = 35; break;
                    }
                    if (side == 1) { int t = x; x = z; z = t; }
                }
                else
                {
                    switch (map)
                    {
                        case 3: x = 21; z = 26; break;
                        case 4: x = 25; z = 26; break;
                        default: x = 21; z = 24; break;
                    }
                    if (side == 1) x = 2 * mid - x;
                }
                links = (1 << 3) | (1 << (id == 0 || id == 5 ? 2 : 4));
            }
            else if (side == 2)
            {
                int span = duel ? (map == 0 || map == 6 ? 12 : map == 3 ? 22 : map == 4 ? 15 : map == Frontier.Id ? 14 : 16) :
                    (map == 3 ? 8 : map == 4 ? 13 : 14);
                x -= span;
                if (duel) z += span;
                links = id == 2 ? (1 << 0) | (1 << 5) : (1 << 1) | (1 << 6);
            }
            else links = (1 << 0) | (1 << 1) | (1 << 5) | (1 << 6);
            if (id > 3) { x = 2 * mid - x; z = 2 * mid - z; }
            return new LineNode { id = id, x = x, z = z, links = links, beacon = side >= 2,
                home = id < 2 ? first : id > 4 ? second : -1, owner = -1, captor = -1 };
        }

        public static bool CanCapture(Kind kind)
        {
            var def = Catalog.Get(kind);
            return !def.air && !def.building && kind != Kind.Harvester && def.damage > 0;
        }

        // Dormant nodes retain their owner. Only ownership determines
        // connectivity. Active disputes suspend this station's own yield.
        internal static int Connected(LineNode[] sites, int team, int add = -1, int remove = -1)
        {
            int owned = 0, reached = 0;
            for (int i = 0; i < Count; i++)
            {
                if (i == remove || (i != add && sites[i].owner != team)) continue;
                owned |= 1 << i;
                if (sites[i].home == team) reached |= 1 << i;
            }
            int previous;
            do
            {
                previous = reached;
                for (int i = 0; i < Count; i++)
                    if ((reached & 1 << i) != 0) reached |= sites[i].links & owned;
            } while (previous != reached);
            return reached;
        }

        internal static bool Overlaps(LineNode[] nodes, int x, int z, int radius)
        {
            if (nodes == null) return false;
            for (int i = 0; i < nodes.Length; i++)
            {
                int dx = Math.Max(0, Math.Abs(x - nodes[i].x) - radius);
                int dz = Math.Max(0, Math.Abs(z - nodes[i].z) - radius);
                if (dx * dx + dz * dz <= Radius * Radius) return true;
            }
            return false;
        }
    }
}
