using System;

namespace Tide.Sim
{
    public static class Rules
    {
        internal const string BlockedSite = "选中的地面已被占用";
        public static int Snap(float value) => (int)Math.Floor(value + 0.5f);
        public static bool Inside(MapData map, float x, float z) =>
            x >= 0 && z >= 0 && x <= map.width - 1 && z <= map.height - 1;

        public static string CanBuild(MapData map, Snapshot view, Kind kind, float x, float z)
        {
            if (map == null || view?.players == null || (uint)view.seat >= (uint)view.players.Length || view.ended)
                return "当前无法建造";
            if (view.story.NoBuild) return "本关仅能指挥现有小队，不能建造";
            if (!Catalog.Buildable(kind) || !view.UsesCombinedArms && kind > Kind.Barracks) return "建筑不可用";
            var p = view.players[view.seat];
            var d = Catalog.Get(kind, p.faction, view);
            if (!AirOps.Available(p.faction,kind,view.UsesAirOps)) return "本国由防空兵负责近程防空";
            if (!d.building || kind == Kind.Core || p.eliminated) return "建筑不可用";
            if (p.buildings >= Catalog.BuildingLimit) return "建筑数量已达上限";
            if (!Inside(map, x, z)) return "超出地图边界";
            int cx = Snap(x), cz = Snap(z), r = d.size / 2;
            for (int iz = cz - r; iz <= cz + r; iz++)
            for (int ix = cx - r; ix <= cx + r; ix++)
            {
                if (!map.Inside(ix, iz)) return "仅能在平坦陆地建造";
                int cell = iz * map.width + ix;
                if (map.cells[cell] != TerrainKind.Ground && !Demolition.Cleared(view, cell))
                    return view.UsesFrontline && Demolition.CanClear(map, ix, iz)
                        ? "地面有障碍，选部队用强攻清除" : "仅能在平坦陆地建造";
                if (view.fog[iz * map.width + ix] != 2) return "需要完整的当前视野";
            }
            if (view.victory == TideLine.Mode && TideLine.Overlaps(view.nodes, cx, cz, r))
                return "不能占用泵站或信标的控制圈";
            var cells = view.blockedCells;
            if (cells != null && cells.Length != 0)
            {
                int min = (cz - r) * map.width + cx - r;
                int max = (cz + r) * map.width + cx + r;
                int pos = Array.BinarySearch(cells,min);
                if (pos < 0) pos = ~pos;
                for (; pos < cells.Length && cells[pos] <= max; ++pos)
                    if (Math.Abs(cells[pos] % map.width - cx) <= r) return BlockedSite;
            }
            bool inRange = false, unlocked = d.requires == Kind.None;
            for (int i = 0; i < view.EntityCount; i++)
            {
                var e = view.entities[i];
                var other = Catalog.Get(e.kind);
                int dx = Snap(e.x) - cx, dz = Snap(e.z) - cz;
                int gap = r + other.size / 2;
                if (view.UsesTraffic && !other.air && !other.building && e.kind != Kind.Ore)
                {
                    int ex = (int)(e.x * World.U + .5f), ez = (int)(e.z * World.U + .5f);
                    if (CollisionRules.HitsPad(ex,ez,CollisionRules.Radius(e.kind),cx*World.U,cz*World.U,r*World.U+World.Half))
                        return "地面单位尚未让开";
                }
                else if (!other.air && Math.Abs(dx) <= gap && Math.Abs(dz) <= gap)
                    return other.building || e.kind == Kind.Ore ? "建筑或矿床占用此处" : "地面单位尚未让开";
                if (e.owner != view.seat || !other.building || e.kind == Kind.House || e.progress < 1000) continue;
                if (e.kind == d.requires) unlocked = true;
                int radius = kind == Kind.Beacon ? 23 : (e.kind == Kind.Beacon || e.kind == Kind.Core ? 14 : 8);
                if (view.UsesNations && p.faction == 7 && e.kind == Kind.Beacon && kind != Kind.Beacon) radius += 3;
                if (dx * dx + dz * dz <= radius * radius) inRange = true;
            }
            if (!unlocked) return "需要先完成" + Catalog.Get(d.requires,p.faction,view).name;
            if (!inRange) return "超出建造范围，请先建前哨站";
            if (p.credits < d.cost) return "潮晶不足，还差 " + (d.cost - p.credits);
            return "";
        }

        public static string CanTrain(Snapshot view, int producerId, Kind kind)
        {
            if (view?.players == null || (uint)view.seat >= (uint)view.players.Length || view.ended)
                return "当前无法生产";
            if (view.story.NoBuild) return "本关没有增援生产线";
            if (!view.UsesOperations && Operations.Special(kind)) return "此版本未开放特战单位";
            if (!Catalog.Trainable(kind) || !view.UsesCombinedArms && kind > Kind.Barracks ||
                !view.UsesFieldDamage && kind == Kind.Medic) return "不能训练此目标";
            var p = view.players[view.seat];
            var d = Catalog.Get(kind, p.faction, view);
            var e = view.Find(producerId);
            if (!AirOps.Available(p.faction,kind,view.UsesAirOps))
                return kind==Kind.Missile ? "本国使用高射炮和防空车" : "本国未编入此兵种";
            if (d.producer == Kind.None || p.eliminated) return "不能训练此目标";
            if (e.id == 0 || e.owner != view.seat || e.kind != d.producer) return "请选择" + Catalog.Get(d.producer,p.faction,view).name;
            if (e.progress < 1000) return "建筑尚未竣工";
            if (view.UsesAirOps && AirOps.FixedWing(kind) && AirOps.Assigned(view,producerId)+AirOps.Slots(kind)>AirOps.Bays)
                return kind==Kind.Tempest ? "轰炸机需要同一机场的两个空机位" : "机位已满，请增建机场";
            if (p.units >= Catalog.UnitLimit) return "单位数量已达上限";
            if (e.queue != null && e.queue.Length >= Catalog.Capacity(view)) return "生产队列已满";
            if (d.tech != 0 && p.tech != d.tech) return "需要路线" + Catalog.TechName(d.tech, p.faction);
            if (d.requires != Kind.None)
            {
                bool found = false;
                for (int i = 0; i < view.EntityCount; ++i)
                {
                    var b = view.entities[i];
                    if (b.owner == view.seat && b.kind == d.requires && b.progress == 1000) { found = true; break; }
                }
                if (!found) return "需要先完成" + Catalog.Get(d.requires,p.faction,view).name;
            }
            return !view.UsesVeterancy && p.credits < d.cost ? "潮晶不足，还差 " + (d.cost - p.credits) : "";
        }
    }
}
