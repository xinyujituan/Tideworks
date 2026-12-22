using System;

namespace Tide.Sim
{
    // Quantization and mechanics live here, independent of any prefab or rendered size.
    public sealed class Def
    {
        public readonly Kind kind, producer, requires;
        public readonly string name, description;
        public readonly int cost, hp, size, power, ticks, sight, damage, cooldown, tech;
        public readonly bool building, air;
        public readonly float speed, range;

        internal readonly int step, reach;
        internal Def(Kind kind, string name, string description, int cost, int hp, int size,
                     int power, int ticks, int sight, int damage, int cooldown, int tech,
                     bool air, int step, int reach, Kind producer, Kind requires)
        {
            this.kind = kind;
            this.name = name;
            this.description = description;
            this.cost = cost;
            this.hp = hp;
            this.size = size;
            this.power = power;
            this.ticks = ticks;
            this.sight = sight;
            this.damage = damage;
            this.cooldown = cooldown;
            this.tech = tech;
            this.air = air;
            this.step = step;
            this.reach = reach;
            this.producer = producer;
            this.requires = requires;
            building = kind == Kind.Flak || kind == Kind.Barracks || kind == Kind.House || kind >= Kind.Core && kind <= Kind.Spire;
            speed = step * (20f / 128);
            range = reach / 128f;
        }
    }

    // Definition data is immutable and contains no mutable match state.
#pragma warning disable UAL0010, UAL0013
    public static class Catalog
    {
        public const int ResearchCost = 400, QueueLimit = 32, CommandLimit = 12;
        public static int Capacity(Snapshot view) => view.UsesManeuvers ? QueueLimit : 8;
        public const int UnitLimit = 256, BuildingLimit = 80;
        public static int ProductionBonus(Kind building, int ready)
        {
            if(building!=Kind.Barracks && building!=Kind.Yard && building!=Kind.Hangar && building!=Kind.Workshop)return 0;
            return ready>=4?30:ready==3?25:ready==2?15:0;
        }
        public static int Sight(Def d,bool current,bool powered=true,bool towerRange=true,bool operations=false)
        {
            if (operations && !powered && Operations.StaticWeapon(d.kind)) return d.kind == Kind.Core ? 9 : 4;
            if(!powered && d.kind==Kind.Relay)return 5;
            if(!current)return d.sight;
            return d.kind switch
            {
                // Fog samples rounded cells. Leave a margin around the full firing circle.
                Kind.Spire => powered ? 14 : towerRange ? 11 : 8,
                Kind.Flak => powered ? 15 : 6, Kind.Core => 16, _ => d.sight
            };
        }
        public static int WeaponReach(Def d,bool current,bool powered=true,bool towerRange=true,bool operations=false)
        {
            if (operations && !powered && Operations.StaticWeapon(d.kind)) return 0;
            if (!current || d.kind != Kind.Spire) return d.reach;
            if (!towerRange) return (powered ? 9 : 6) * CollisionRules.Tile;
            // A Weaver can force-fire at a 3x3 tower corner from 7.5 + 1.5√2 tiles.
            // Keep the next quarter tile above that, short of a Rook's 9 + 1 direct attack.
            return 39 * CollisionRules.Tile / 4;
        }
        public static readonly Kind[] Buildings = {
            Kind.Turbine, Kind.Depot, Kind.Barracks, Kind.Yard, Kind.Hangar, Kind.Lab,
            Kind.Relay, Kind.Beacon, Kind.Workshop, Kind.Spire
        };
        private static Kind[] Join(Kind[] first, params Kind[] extra)
        {
            var all = new Kind[first.Length + extra.Length];
            first.CopyTo(all, 0);
            extra.CopyTo(all, first.Length);
            return all;
        }
        private static readonly Kind[] EarlierBuildings = {
            Kind.Turbine, Kind.Depot, Kind.Yard, Kind.Hangar, Kind.Lab,
            Kind.Relay, Kind.Beacon, Kind.Workshop, Kind.Spire
        };
        private static readonly Kind[] ClassicUnits = {
            Kind.Harvester, Kind.Scout, Kind.Guard, Kind.Lancer, Kind.Surge, Kind.Mender,
            Kind.Bastion, Kind.Glider, Kind.Wisp, Kind.Tempest, Kind.Weaver, Kind.Rook
        };
        private static readonly Kind[] CombinedUnits = Join(ClassicUnits, Kind.Runner, Kind.Carrier, Kind.Modular, Kind.Engineer,
            Kind.Missile);
        private static readonly Kind[] AirUnits = Join(CombinedUnits,Kind.Rotor,Kind.Jetpack);
        private static readonly Kind[] MedicalUnits = Join(AirUnits,Kind.Medic);
        public static readonly Kind[] Units = Join(MedicalUnits, Kind.Spy, Kind.Sniper, Kind.Drone);
        public const int KindCount = (int)Kind.Drone + 1;
        private static readonly Kind[] GunBuildings = Join(Buildings,Kind.Flak);
        public static readonly string[] Factions = {
            "中国", "美国", "俄罗斯", "英国", "法国", "德国", "日本", "印度", "韩国", "瑞典", "巴西", "土耳其", "乌克兰"
        };
        public static string FactionName(int faction, bool usesNations) =>
            usesNations ? Nations.Short(faction) : faction == 1 ? "逐风协约" : "灰堤工联";
        private static readonly Def[][] PreviousNations = LoadNations(false);
        private static readonly Def[][] NationalTable = LoadNations(true);
        private static Def[][] LoadNations(bool logistics)
        {
            var tables = new Def[Nations.Count][];
            for (int i = 0; i < tables.Length; ++i) tables[i] = Load(i,true,true,logistics);
            return tables;
        }
        private static readonly Def[][] Table = { Load(0, true), Load(1, true) };
        private static readonly Def[][] EarlierTable = { Load(0, false), Load(1, false) };
#pragma warning restore UAL0010, UAL0013

        public static Kind[] BuildingsFor(bool usesBarracks) =>
            !usesBarracks ? EarlierBuildings : Buildings;
        public static Kind[] BuildingsFor(Snapshot view) =>
            view.UsesAirOps && view.seat>=0 && AirOps.Available(view.players[view.seat].faction,Kind.Flak,true)
                ? GunBuildings : BuildingsFor(view.UsesBarracks);
        public static Kind[] UnitsFor(bool combined) => combined ? CombinedUnits : ClassicUnits;
        public static Kind[] UnitsFor(Snapshot view) => view.UsesOperations ? Units : view.UsesFieldDamage ? MedicalUnits :
            view.UsesAirOps ? AirUnits : UnitsFor(view.UsesCombinedArms);

        public static Def Get(Kind kind, int faction = 0) => Get(kind, faction, true);

        public static Def Get(Kind kind, int faction, bool usesBarracks) =>
            Get(kind, faction, usesBarracks, usesBarracks);

        public static Def Get(Kind kind,int faction,Snapshot view) =>
            Get(kind,faction,view.UsesBarracks,view.UsesNations,view.UsesLogistics);

        public static Def Get(Kind kind, int faction, bool usesBarracks, bool usesNations, bool logistics=true)
        {
            var table = usesNations && usesBarracks ? (logistics?NationalTable:PreviousNations)[(uint)faction < Nations.Count ? faction : 0] :
                (usesBarracks ? Table : EarlierTable)[faction == 1 ? 1 : 0];
            return (int)kind < table.Length ? table[(int)kind] ?? table[0] : table[0];
        }

        public static string TechName(int route, int faction = 0)
        {
            if ((uint)faction < Nations.Count) faction = Nations.Family(faction);
            if (route == 1) return faction == 1 ? "锚帆屏障" : "陶铠联构";
            if (route == 2) return faction == 1 ? "借流疾航" : "轻质风廊";
            return "未选择";
        }

        public static string TechDescription(int route) => route == 1
            ? "解锁重型坦克，全军减伤 12%，维修厂恢复加快"
            : route == 2 ? "解锁轰炸机，全军移速提高 15%，生产加速" : "两条路线互斥，选定后本局生效";

        public static string Validate()
        {
            foreach (var tables in new[] { NationalTable, PreviousNations, Table, EarlierTable })
            foreach (var table in tables)
            {
                for (int i = 1; i < table.Length; ++i)
                {
                    var d = table[i];
                    if (i > (int)Kind.Medic && i < (int)Kind.House) continue;
                    if (d == null || d.kind != (Kind)i || string.IsNullOrWhiteSpace(d.name) ||
                        d.hp <= 0 || d.ticks < 1 || d.size < 1 || d.size % 2 == 0 || d.cost < 0 ||
                        (uint)d.tech > 2 || (d.damage > 0 && (d.cooldown < 1 || d.reach <= 0)))
                        return "配置项缺失或范围无效：" + (Kind)i;
                    if (!d.building && d.kind != Kind.Ore && (!table[(int)d.producer].building || d.step <= 0))
                        return "单位缺少生产建筑或行速：" + d.name;
                    Kind k = d.requires;
                    for (int depth = 0; k != Kind.None; depth++)
                    {
                        if (depth > table.Length || !table[(int)k].building) return "建筑前置依赖无效：" + d.name;
                        k = table[(int)k].requires;
                    }
                }
            }
            return "";
        }

        // Base quotes in crystals and seconds. Apply these before national
        // production modifiers. The original definitions below stay replayable.
        private static (int cost,int seconds) Quote(Kind k,int cost,int seconds) => k switch
        {
            Kind.Turbine => (220,10), Kind.Depot => (360,14), Kind.Barracks => (300,12),
            Kind.Yard => (550,18), Kind.Hangar => (700,22), Kind.Lab => (600,18),
            Kind.Relay => (260,10), Kind.Beacon => (300,12), Kind.Workshop => (450,15),
            Kind.Spire => (420,14), Kind.Flak => (310,11),
            Kind.Harvester => (200,8), Kind.Lancer => (160,7), Kind.Runner => (220,9),
            Kind.Bastion => (330,12), Kind.Surge => (200,8), Kind.Rook => (250,10),
            Kind.Weaver => (165,6), Kind.Mender => (135,6), Kind.Carrier => (165,7),
            Kind.Modular => (190,8), Kind.Jetpack => (180,7), Kind.Rotor => (265,10),
            Kind.Glider => (220,8), Kind.Wisp => (150,6), Kind.Tempest => (380,14),
            _ => (cost,seconds)
        };

        private static Def[] Load(int faction, bool usesBarracks, bool national = false,bool logistics=false)
        {
            bool wind = faction == 1;
            var table = new Def[(int)(national ? Kind.Drone : usesBarracks ? Kind.Barracks : Kind.Rook) + 1];
            void Building(Kind k, string a, string b, string text, int cost, int hp, int size, int power, int seconds,
                          int sight, Kind requires = Kind.None, int damage = 0, int cooldown = 0, int reach = 0)
            {
                if (national)
                {
                    if(logistics)(cost,seconds)=Quote(k,cost,seconds);
                    table[(int)k] = Nations.Structure(faction,k,a,text,cost,hp,size,power,seconds,sight,requires,damage,cooldown,reach);
                    return;
                }
                table[(int)k] = new Def(k, wind ? b : a, text, cost, wind ? hp : hp * 115 / 100, size,
                    power, wind ? seconds * 16 : seconds * 20, sight, damage, cooldown, 0, false, 0, reach * 128,
                    Kind.None, requires);
            }
            void Unit(Kind k, string a, string b, string text, Kind producer, int cost, int hp, int seconds,
                      int sight, int step, int damage, int cooldown, int rangeQuarter, bool air = false,
                      int tech = 0, Kind requires = Kind.None)
            {
                if (national)
                {
                    if(logistics)(cost,seconds)=Quote(k,cost,seconds);
                    table[(int)k] = Nations.Vehicle(faction,k,a,text,producer,cost,hp,seconds,sight,step,damage,cooldown,rangeQuarter,air,tech,requires);
                    return;
                }
                table[(int)k] = new Def(k, wind ? b : a, text, cost, wind ? hp * 94 / 100 : hp, 1, 0,
                    wind ? seconds * 18 : seconds * 20, sight, damage, cooldown, tech, air, wind ? step * 9 / 8 : step,
                    rangeQuarter * 32, producer, requires);
            }
            table[0] = new Def(Kind.None, "无", "", 0, 1, 1, 0, 1, 0, 0, 0, 0, false, 0, 0, Kind.None, Kind.None);
            table[1] = new Def(Kind.Ore, "潮晶矿场", "派遣采矿车开采潮晶，运回己方精炼厂卸矿", 0, 3000, 3, 0, 1, 0,
                               0, 0, 0, false, 0, 0, Kind.None, Kind.None);
            Building(Kind.Core, "堤防指挥中心", "远帆指挥中心", usesBarracks ? "生产采矿车，自动防御附近敌军" : "接收潮晶，生产采矿车和侦察兵", 0, 2050, 5, 28, 1, 14, Kind.None, 19, 20, 6);
            Building(Kind.Turbine, "发电站", "发电站", "提供 52 点供电。缺电时基地武器停火、小地图离线、生产减速", 140, 560, 3, 52, 5, 7);
            Building(Kind.Depot, "矿石精炼厂", "矿石精炼厂", "南北各两个卸矿位。请留出车道，倒料完成后资金到账", 180, 680, 3, -6, 6, 8);
            if (usesBarracks)
                Building(Kind.Barracks, "兵营", "兵营", "同类建筑能并行生产，通电时第二座训练提速 15%，最高提速 30%", 180, 650, 3, -8, 6, 8, Kind.Turbine);
            Building(Kind.Yard, "战车工厂", "战车工厂", usesBarracks ? "生产反装甲车、维修车及科技解锁的重型车辆" : "训练装甲步兵，生产反装甲车及其他车辆", 280, 890, 5, -16, 8, 8, usesBarracks ? Kind.Barracks : Kind.None);
            Building(Kind.Hangar, "机场", "机场", "双机位补给。供电时维修脱离火力的停场飞机，另可生产直升机", 350, 740, 5, -18, 10, 9, Kind.Yard);
            Building(Kind.Lab, "科技中心", "科技中心", "在两条互斥路线中研究一条，解锁进阶单位", 320, 600, 3, -12, 9, 8, Kind.Yard);
            Building(Kind.Relay, "雷达站", "雷达站", "远距离侦察，通电时在十格内识破间谍。缺电时仅保留近距视野", 150, 390, 3, -9, 5, 19);
            Building(Kind.Beacon, "前哨站", "前哨站", "向已探索区域扩张，延伸建造范围", 160, 550, 3, -5, 5, 12);
            Building(Kind.Workshop, "维修厂", "维修厂", "维护周边友军及建筑，生产防空车与攻城车", 240, 760, 3, -14, 7, 8, Kind.Yard);
            Building(Kind.Spire, "防御塔", "防御塔", "射程 9.75 格，视野 14 格。断电时停止射击，视野缩小", 210, 590, 3, -11, 6, 10, Kind.Turbine, 28, 15, 8);
            Unit(Kind.Harvester, "采矿车", "采矿车", "运回己方精炼厂，在车位停稳并卸矿 2 秒后入账", Kind.Core, 160, 220, 6, 7, 17, 0, 0, 0);
            Unit(Kind.Scout, "堤防侦察兵", "远帆侦察兵", "视野远，机动快，擅长探路和截击采矿车", usesBarracks ? Kind.Barracks : Kind.Core, 65, 73, 3, 13, 36, 7, 14, 13);
            Unit(Kind.Guard, "堤防装甲步兵", "远帆装甲步兵", "近程地面主力，擅长压制侦察兵与支援单位", usesBarracks ? Kind.Barracks : Kind.Yard, 85, 155, 4, 8, 22, 19, 16, 17);
            Unit(Kind.Lancer, "反装甲车", "反装甲车", "远距离单体压制，克制重型坦克和攻城车", Kind.Yard, 125, 102, 5, 9, 20, 26, 22, 25);
            Unit(Kind.Surge, "自行火炮", "自行火炮", "地面范围攻击，适合对付密集的轻型部队", Kind.Yard, 155, 112, 6, 9, 15, 23, 27, 24, false, 0, Kind.Lab);
            Unit(Kind.Mender, "维修车", "维修车", "自动维修附近友军，需要其他部队护卫", Kind.Yard, 110, 97, 5, 8, 21, 0, 16, 21);
            Unit(Kind.Bastion, "堤防重型坦克", "远帆重型坦克", "承受持续攻击，对建筑造成额外伤害", Kind.Yard, 240, 425, 9, 9, 14, 40, 26, 21, false, 1, Kind.Lab);
            Unit(Kind.Glider, "攻击机", "攻击机", "携带三枚导弹，以对地压制为主，兼顾空战。弹尽自动返场补给", Kind.Hangar, 145, 108, 6, 11, 30, 17, 16, 19, true);
            Unit(Kind.Wisp, "截击机", "截击机", "携带五枚空空导弹，截击敌机和飞行兵，巡逻可自动再出击", Kind.Hangar, 95, 75, 4, 15, 39, 21, 15, 24, true);
            Unit(Kind.Tempest, "轰炸机", "轰炸机", "占两个机位。发射重型导弹后返航，对建筑和重坦增伤，波及附近地面敌军", Kind.Hangar, 265, 210, 10, 10, 24, 49, 32, 25, true, 2, Kind.Lab);
            Unit(Kind.Weaver, "防空车", "防空车", "拦截空中单位，也能牵制地面轻型部队", Kind.Workshop, 130, 143, 5, 11, 19, 20, 16, 30);
            Unit(Kind.Rook, "攻城车", "攻城车", "远程摧毁建筑，需要机动部队掩护", Kind.Workshop, 190, 140, 8, 11, 13, 32, 32, 36, false, 0, Kind.Lab);
            if (national)
            {
                Unit(Kind.Runner, "巡弋中坦", "巡弋中坦", "主炮兼顾步兵与装甲，速度快，正面不敌重坦", Kind.Yard, 175, 250, 7, 10, 20, 28, 23, 20);
                Unit(Kind.Carrier, "装甲运兵车", "装甲运兵车", "搭载四名步兵，轻机枪掩护抵近和撤离", Kind.Yard, 135, 232, 6, 11, 28, 10, 12, 15);
                Unit(Kind.Modular, "多用途战车", "多用途战车", "搭载一人，切换火力、侦察、防空、抢修或救护模块", Kind.Yard, 150, 194, 6, 10, 23, 12, 15, 16);
                Unit(Kind.Engineer, "工程兵", "工程兵", "修理附近友军载具及建筑，搭乘多用途战车可加速抢修车辆和复原武器", Kind.Barracks, 95, 71, 5, 8, 19, 0, 20, 12);
                Unit(Kind.Medic, "医疗兵", "医疗兵", "自动救治己方及盟友受伤步兵，伤势减轻后恢复行速。搭乘多用途战车扩大救护范围", Kind.Barracks, 90, 76, 4, 8, 22, 0, 16, 16);
                Unit(Kind.Missile, "导弹兵", "导弹兵", "肩射导弹拦截飞机。乘多用途战车变为机动防空", Kind.Barracks, 100, 84, 5, 11, 19, 19, 27, 24);
                Unit(Kind.Rotor, "武装直升机", "武装直升机", "悬停掩护，对地反装甲，远离防空火力", Kind.Hangar, 205, 148, 8, 11, 22, 22, 21, 21, true);
                Unit(Kind.Jetpack, "喷气突击兵", "喷气突击兵", "移动中持续射击，可对地及攻击敌方飞行兵，惧防空", Kind.Barracks, 155, 66, 6, 9, 22, 9, 11, 17, true, 0, Kind.Yard);
                Unit(Kind.Spy, "间谍", "间谍", "隐蔽潜入敌方发电站、精炼厂或雷达站。侦察兵、通电雷达与近身步兵能识破。任务后撤离", Kind.Barracks, 240, 62, 8, 12, 25, 0, 0, 0, false, 0, Kind.Relay);
                Unit(Kind.Sniper, "狙击手", "狙击手", "远距离狙击地面步兵，装填较慢。对载具和建筑无效，需友军保护", Kind.Barracks, 155, 68, 7, 14, 18, 164, 60, 45, false, 0, Kind.Turbine);
                Unit(Kind.Drone, "回声自爆无人机", "回声自爆无人机", "乌克兰专属。点选可见地面敌军后撞击，波及附近敌军。不占机位，不会自行引爆", Kind.Hangar, 145, 52, 5, 10, 42, 210, 1, 4, true);
                Building(Kind.Flak, "双联高射炮", "双联高射炮", "只打空中目标，射程远，需持续供电", 150, 370, 3, -8, 5, 12, Kind.Turbine, 24, 11, 9);
                Building(Kind.House, "临街楼房", "临街楼房", "最多驻扎四名步兵。驻军越多火力越强，全部撤离后恢复中立", 0, 530, 3, 0, 1, 12, Kind.None, 15, 20, 7);
            }
            return table;
        }

        // An extended enum or an unexpected wire value must not silently
        // unlock a production recipe. These are conventional units only.
        internal static bool Buildable(Kind k) => k switch
        {
            Kind.Turbine or Kind.Depot or Kind.Barracks or Kind.Yard or Kind.Hangar or Kind.Lab or
            Kind.Relay or Kind.Beacon or Kind.Workshop or Kind.Spire or Kind.Flak => true,
            _ => false
        };
        internal static bool Trainable(Kind k) => k switch
        {
            Kind.Harvester or Kind.Scout or Kind.Guard or Kind.Lancer or Kind.Surge or Kind.Mender or
            Kind.Bastion or Kind.Glider or Kind.Wisp or Kind.Tempest or Kind.Weaver or Kind.Rook or
            Kind.Runner or Kind.Carrier or Kind.Modular or Kind.Engineer or Kind.Missile or Kind.Rotor or Kind.Jetpack or Kind.Medic or Kind.Spy or Kind.Sniper or Kind.Drone => true,
            _ => false
        };
        internal static bool Known(Kind k) => k == Kind.None || k == Kind.House || k == Kind.Ore || k == Kind.Core || Buildable(k) || Trainable(k);

        public static bool FiresProjectile(Kind k) => AirOps.FixedWing(k) ||
            k == Kind.Runner || k == Kind.Bastion || k == Kind.Lancer || k == Kind.Surge || k == Kind.Rook;

        public static bool CanHit(Kind attacker, Kind target, bool grounded=false)
        {
            if (target == Kind.Ore || target == Kind.None || !Known(target) || !Known(attacker) || Get(attacker).damage == 0) return false;
            bool air = !grounded && Get(target).air;
            if (attacker == Kind.Sniper) return CombinedArms.Infantry(target);
            if (attacker == Kind.Drone) return !air;
            if (attacker == Kind.Wisp || attacker == Kind.Missile || attacker == Kind.Flak) return air;
            if (attacker == Kind.Jetpack && target == Kind.Jetpack) return true;
            if (!air) return true;
            return attacker == Kind.Core || attacker == Kind.Spire || attacker == Kind.Glider || attacker == Kind.Weaver;
        }

        public static int DirectImpact(Def a, Def b, bool modern, bool grounded=false)
        {
            int damage=Impact(a,b,grounded);
            if(!modern || !CombinedArms.Infantry(b.kind))return damage;
            return a.kind switch
            {
                Kind.Runner => damage*235/100,
                Kind.Bastion => damage*265/100,
                Kind.Surge => damage*2,
                Kind.Spire => damage*3/2,
                _ => damage
            };
        }

        internal static int Impact(Def a, Def b, bool grounded=false)
        {
            int pct = 100;
            switch (a.kind)
            {
                case Kind.Drone: pct = b.building ? 125 : CombinedArms.Infantry(b.kind) ? 70 : 100; break;
                case Kind.Core: if(b.kind==Kind.Jetpack)pct=60; break;
                case Kind.Guard: if (b.kind == Kind.Scout || b.kind == Kind.Mender) pct = 155; break;
                case Kind.Runner: if (b.kind == Kind.Bastion) pct = 70; break;
                case Kind.Carrier: pct = CombinedArms.Infantry(b.kind) ? 127 : 52; break;
                case Kind.Lancer: if (b.kind == Kind.Bastion || b.kind == Kind.Rook || b.kind == Kind.Runner) pct = 190; break;
                case Kind.Bastion: if (b.building) pct = 145; break;
                case Kind.Missile: if(b.kind==Kind.Jetpack || b.kind==Kind.Rotor)pct=145; break;
                case Kind.Jetpack: pct = CombinedArms.Infantry(b.kind) ? 130 : b.building ? 44 : b.kind == Kind.Harvester ? 90 : 70; break;
                case Kind.Rotor: pct = b.kind==Kind.Bastion || b.kind==Kind.Runner || b.kind==Kind.Lancer ? 150 : b.building ? 66 : 100; break;
                case Kind.Weaver: pct = b.air && !grounded ? 200 : 48; break;
                case Kind.Tempest: if (b.building || b.kind == Kind.Bastion) pct = 150; break;
                case Kind.Rook: pct = b.building ? 255 : 55; break;
                case Kind.Scout: if (b.kind == Kind.Harvester) pct = 190; break;
            }
            return a.damage * pct / 100;
        }
    }
}
