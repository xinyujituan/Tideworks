using System;

namespace Tide.Sim
{
    // Country IDs are stable wire values. Chassis and Family select art,
    // never simulation strengths. Legacy sides retain their original names.
    // Unity reports static fields at the containing type. Models is a private
    // table of immutable definitions and never stores mutable match state.
#pragma warning disable UAL0010, UAL0013
    public static class Nations
    {
        public const int LegacyCount = 12, Ukraine = 12, Count = 13;
        public static int Limit(bool operations) => operations ? Count : LegacyCount;
        public static int Family(int id) => Chassis(id) & 1;
        public static string Short(int id) => Catalog.Factions[Valid(id)];
        public static int Chassis(int id) => Valid(id) switch
        {
            0 => 0,
            1 => 1,
            2 => 2,
            3 => 3,
            4 => 3,
            5 => 2,
            6 => 0,
            7 => 2,
            8 => 1,
            9 => 3,
            10 => 1,
            Ukraine => 2,
            _ => 0
        };
        public static string Ability(int id) => Valid(id) switch
        {
            0 => "工程抢修",
            1 => "空运保障",
            2 => "重炮伏击",
            3 => "预警校射",
            4 => "轮式急行",
            5 => "精密装甲",
            6 => "应急供电",
            7 => "高地前哨",
            8 => "模块转产",
            9 => "分散设防",
            10 => "生质发电",
            Ukraine => "蜂群突击",
            _ => "无人侦察"
        };
        public static string Strength(int id) => Valid(id) switch
        {
            0 => "手动抢修每次恢复9点，维修厂覆盖七格",
            1 => "飞机生产省时15%，机场视野更远",
            2 => "重坦与火炮静止停火三秒，首击增伤20%",
            3 => "友军侦察兵距目标六格，装甲直击增伤15%",
            4 => "轮式战车移速提升15%，适合侧击",
            5 => "重坦耐久高，维修厂每次多恢复四点",
            6 => "电站快建，缺电时生产保留一半速度",
            7 => "前哨建造圈扩大三格，矿车耐久提升",
            8 => "车厂队列换型时，下一辆新车省时20%",
            9 => "八格内无友军防御塔时，塔增伤18%",
            10 => "精炼厂提供六点电力，兼顾采矿",
            Ukraine => "机场可造自爆无人机，不占机位",
            _ => "侦察兵和截击机视野增加三格"
        };
        public static string Weakness(int id) => Valid(id) switch
        {
            0 => "重坦较慢，维修厂耗电高",
            1 => "机场高耗电，重坦防护较轻",
            2 => "坦克转场慢，射击间隔长",
            3 => "重坦装甲薄，雷达站不耐打",
            4 => "机动作战车辆防护较轻",
            5 => "重坦和战车工厂生产周期长",
            6 => "电站耐久较低",
            7 => "前哨与精炼厂防护较轻",
            8 => "战车工厂耗电高，防护偏低",
            9 => "密集布塔失去加成，塔耐久较低",
            10 => "电站供电偏低，精炼厂较脆",
            Ukraine => "重坦装甲较薄，无人机一击即耗",
            _ => "侦察单位较脆，重坦射程偏短"
        };
        public static string Counter(int id) => Valid(id) switch
        {
            0 => "切断电力，远程压制维修厂",
            1 => "部署防空车，突袭电站",
            2 => "轻兵引出首炮，趁装填绕后",
            3 => "清除前沿侦察兵，切断雷达供电",
            4 => "在侧翼部署反装甲车",
            5 => "用反装甲车集火，绕袭维修厂",
            6 => "打击电站后继续压制生产线",
            7 => "摧毁前哨，拦截补给线",
            8 => "切断供电，堵住出车口",
            9 => "攻城车逐座拆除孤立防御塔",
            10 => "突袭精炼厂，压制供电与采集",
            Ukraine => "散开车队，用防空车拦截无人机",
            _ => "用步兵与防空车拦截侦察单位"
        };
        // Costs, tech prerequisites, queues and footprints remain common.
        // A country replaces selected existing definitions; art families
        // cannot import the old double set of faction-wide bonuses.
        private readonly struct Model
        {
            internal readonly string tank, yard;
            internal readonly int yardHp, yardTicks, power, sight, hp, step, damage, cooldown, range, ticks;
            internal Model(string tank, string yard, int yardHp, int yardTicks, int power, int sight,
                int hp, int step, int damage, int cooldown, int range, int ticks)
            {
                this.tank=tank; this.yard=yard; this.yardHp=yardHp; this.yardTicks=yardTicks;
                this.power=power; this.sight=sight; this.hp=hp; this.step=step;
                this.damage=damage; this.cooldown=cooldown; this.range=range; this.ticks=ticks;
            }
        }
        private static readonly Model[] Models = {
            new Model("磐岳重坦", "筑垒战车工厂", 910, 155, -16, 8, 442, 13, 39, 26, 21, 180),
            new Model("隼卫重坦", "空陆战车工厂", 865, 159, -16, 8, 408, 15, 38, 25, 21, 180),
            new Model("霜牙重坦", "重炮战车工厂", 918, 169, -17, 8, 423, 12, 46, 31, 23, 180),
            new Model("海隼重坦", "哨卫战车工厂", 873, 160, -16, 10, 401, 14, 38, 26, 22, 180),
            new Model("疾锋重坦", "轮式战车工厂", 858, 152, -16, 8, 393, 17, 36, 24, 21, 180),
            new Model("铁橡重坦", "精工战车工厂", 954, 172, -17, 8, 470, 13, 40, 27, 21, 198),
            new Model("潮峰重坦", "韧性战车工厂", 860, 161, -15, 8, 414, 15, 39, 26, 22, 180),
            new Model("岩隼重坦", "山地战车工厂", 898, 160, -16, 10, 420, 14, 41, 27, 21, 180),
            new Model("浪锋重坦", "模块战车工厂", 847, 158, -19, 8, 416, 14, 39, 25, 21, 180),
            new Model("雪松重坦", "林地战车工厂", 873, 163, -14, 9, 410, 15, 38, 26, 23, 180),
            new Model("森雨重坦", "生质战车工厂", 871, 165, -16, 8, 430, 14, 39, 26, 21, 180),
            new Model("岬角重坦", "遥测战车工厂", 881, 160, -16, 10, 427, 15, 40, 25, 20, 180),
            new Model("麦穗重坦", "原野战车工厂", 850, 160, -16, 8, 392, 15, 39, 26, 21, 180)
        };
#pragma warning restore UAL0010, UAL0013

        internal static Def Structure(int country, Kind k, string title, string text, int cost, int hp, int size,
            int power, int seconds, int sight, Kind requires, int damage, int cooldown, int reach)
        {
            int ticks = seconds * World.Hz;
            if (k == Kind.Core) title = Short(country) + "指挥中心";
            if (k == Kind.Yard)
            {
                var m = Models[country];
                title=m.yard; hp=m.yardHp; ticks=ticks*m.yardTicks/160; power=m.power; sight=m.sight;
                text = country == 8 ? "连续生产不同车型，下一辆未开工战车工时减少20%" :
                    "生产反装甲车、维修车及科研解锁的" + m.tank;
            }
            switch (country)
            {
                case 0 when k == Kind.Workshop:
                    title="工程维修厂"; text="覆盖七格，维护友军及建筑，也可生产防空车和攻城车";
                    power=-17; break;
                case 1 when k == Kind.Hangar:
                    title="空运保障站"; text="保障各型飞机，生产用时减少15%，耗电提高";
                    power=-22; sight=11; break;
                case 2 when k == Kind.Spire:
                    title="掩体防御塔"; hp=614; ticks=ticks*128/120; break;
                case 3 when k == Kind.Relay:
                    title="远海预警站"; text="通电时覆盖二十二格，断电时无法反间谍";
                    sight=22; hp=344; break;
                case 4 when k == Kind.Workshop:
                    title="轮式维修厂"; ticks=ticks*132/140; hp=727; break;
                case 5 when k == Kind.Workshop:
                    title="精工维修厂"; text="每次维护多恢复四点耐久，可生产防空车和攻城车";
                    ticks=ticks*149/140; break;
                case 6 when k == Kind.Turbine:
                    title="应急发电站"; text="建造用时减少20%，提供52点供电，耐久较低";
                    ticks=ticks*4/5; hp=463; break;
                case 7 when k == Kind.Beacon:
                    title="高地前哨站"; text="增加前沿视野，普通工事建造范围延伸至十七格";
                    sight=18; hp=475; break;
                case 7 when k == Kind.Depot: hp=628; break;
                case 8 when k == Kind.Workshop:
                    title="模块维修厂"; hp=745; power=-13; break;
                case 5 when k == Kind.Flak:
                    title="装甲高射炮"; hp=460; ticks=ticks*6/5; break;
                case 6 when k == Kind.Flak:
                    title="速设高射炮"; hp=330; ticks=ticks*3/4; break;
                case 9 when k == Kind.Flak:
                    title="远距高射炮"; reach=10; cooldown=13; break;
                case 9 when k == Kind.Spire:
                    title="林间哨塔"; text="八格内无其他已完工友军防御塔时，单次攻击伤害提高18%";
                    hp=525; break;
                case 10 when k == Kind.Depot:
                    title="生质精炼厂"; text="接收潮晶，并提供六点电力，不额外产生资源";
                    hp=616; power=6; break;
                case 10 when k == Kind.Turbine:
                    text="提供44点供电，精炼厂可辅助供电"; power=44; break;
                case 11 when k == Kind.Relay:
                    title="遥测雷达站"; sight=20; hp=362; break;
            }
            return new Def(k,title,text,cost,hp,size,power,ticks,sight,damage,cooldown,0,false,0,reach * 128,
                Kind.None,requires);
        }

        internal static Def Vehicle(int country, Kind k, string title, string text, Kind producer, int cost,
            int hp, int seconds, int sight, int step, int damage, int cooldown, int range, bool air, int tech, Kind requires)
        {
            int ticks = seconds * World.Hz;
            if (k == Kind.Scout) title = "侦察兵";
            if (k == Kind.Guard) title = "装甲步兵";
            if (k == Kind.Bastion)
            {
                var m = Models[country];
                title=m.tank; hp=m.hp; step=m.step; damage=m.damage; cooldown=m.cooldown; range=m.range; ticks=ticks*m.ticks/180;
                text="重型坦克，对建筑增伤，惧怕反装甲车";
            }
            switch (country)
            {
                case 1 when air:
                    ticks=ticks*85/100; break;
                case 2 when k == Kind.Bastion || k == Kind.Surge || k == Kind.Rook:
                    text += "。静止停火三秒后首击增伤20%"; break;
                case 3 when k == Kind.Bastion || k == Kind.Lancer || k == Kind.Surge:
                    text += "。目标六格内有友军侦察兵时直击增伤15%"; break;
                case 4 when k == Kind.Lancer || k == Kind.Mender || k == Kind.Weaver || k == Kind.Surge:
                    step=(step*115+50)/100; hp=hp*95/100; text += "。轮式底盘，机动换防快"; break;
                case 7 when k == Kind.Harvester:
                    hp=240; sight=8; break;
                case 11 when k == Kind.Scout || k == Kind.Wisp:
                    title=k==Kind.Scout?"无人机侦察兵":"无人截击机";
                    sight+=3; hp=hp*9/10; text+="。视野更远，防护减轻"; break;
            }
            return new Def(k,title,text,cost,hp,1,0,ticks,sight,damage,cooldown,tech,air,step,range*32,producer,requires);
        }

        private static int Valid(int id)
        {
            if ((uint)id >= Count) throw new ArgumentOutOfRangeException(nameof(id));
            return id;
        }
    }
}
