using System;

namespace Tide.Sim
{
    public enum ObjectiveType : byte
    {
        Reach, Clear, Snipe, Build, Collect, Train, Power, Guard, Board, Garrison,
        Infiltrate, Strike, Destroy, Repair, Research, Secure
    }

    public enum MissionFailure : byte
    {
        None, Surrender, Timeout, Core, Squad, Escort, Agent, Intel, Defence, Crew
    }

    [Serializable]
    public struct MissionProgress
    {
        public int id, stage, value, x, z, since, waves, nextWave;
        public MissionFailure reason;
        public bool NoBuild => id!=0 && Campaign.Get(id).squad;
        public CampaignGoal Goal => id==0 ? null : Campaign.Get(id).goals[stage];
    }

    public sealed class CampaignGoal
    {
        public readonly ObjectiveType type;
        public readonly Kind kind;
        public readonly int number, x, z;
        public readonly string title, hint;
        public int WaveCount => type!=ObjectiveType.Guard ? 0 : number>=80 ? 4 : number>=60 ? 3 : 2;
        internal CampaignGoal(ObjectiveType type,Kind kind,int number,int x,int z,string title,string hint)
        {
            this.type=type; this.kind=kind; this.number=number; this.x=x; this.z=z;
            this.title=title; this.hint=hint;
        }
    }

    public sealed class MissionPlan
    {
        public readonly int id, map, country, credits, medalLosses;
        public readonly string title, opening, ending;
        public readonly CampaignGoal[] goals;
        public bool squad => credits==0;
        public int Chapter => (id-1)/Campaign.PerChapter;
        internal MissionPlan(int id,string title,int map,int country,int credits,int medalLosses,
            string opening,string ending,params CampaignGoal[] goals)
        {
            this.id=id; this.title=title; this.map=map; this.country=country; this.credits=credits;
            this.medalLosses=medalLosses; this.opening=opening; this.ending=ending; this.goals=goals;
        }
    }

    // Serializable local progress. The platform account supplies the directory,
    // and the client publishes it separately from battles, replays and ranking.
    [Serializable]
    public sealed class CampaignRecord
    {
        public int schema=1, cleared, medals, challenges;
        public bool introduced;
        public int[] best=new int[Campaign.Count];
        public bool Valid => schema==1 && (uint)cleared<=Campaign.Count &&
            (uint)medals<(1u<<cleared) && (uint)challenges<(1u<<cleared) &&
            best?.Length==Campaign.Count && Array.TrueForAll(best,t=>t>=0 && t<=2400*World.Hz);
        public int Unlocked => Math.Min(Campaign.Count,cleared+1);

        public bool Credit(Snapshot view, bool personalPlay)
        {
            if (!personalPlay || !Valid || view==null || !view.UsesOperations || !view.ended ||
                view.seat!=0 || view.winner!=0 || view.story.id==0 || view.players?.Length!=2 ||
                view.tick<=0 || view.tick>2400*World.Hz || !Campaign.ValidProgress(view)) return false;
            // Finishing a genuine save still works after the separate progress
            // file was lost. Winning an earlier mission never erases a reward.
            int id=view.story.id;
            int bit=1<<(id-1);
            cleared=Math.Max(cleared,id);
            introduced=true;
            if (view.players[0].losses<=Campaign.Get(id).medalLosses) medals|=bit;
            if (CampaignChallenge.Earned(view)) challenges|=bit;
            if (best[id-1]==0 || view.tick<best[id-1]) best[id-1]=view.tick;
            return true;
        }
    }

    // IDs, balance and stage order are part of the 1.14 replay contract.
    public static class Campaign
    {
        public const int PerChapter=5, Count=20;
        public const string Name="熄灯海岸";
        public static string Chapter(int n) => n switch
        {
            0=>"一  ·  失联的港口", 1=>"二  ·  灯下的来客",
            2=>"三  ·  穿过封锁线", _=>"四  ·  天亮以前"
        };
        public static string Rank(int cleared) => cleared>=Count ? "老兵" :
            cleared>=15 ? "战地指挥官" : cleared>=10 ? "分队长" : cleared>=5 ? "领队" : "新兵";
        public static string Failure(MissionFailure f) => f switch
        {
            MissionFailure.Surrender=>"行动已中止。可以重新部署。",
            MissionFailure.Timeout=>"潮汐窗口已经关闭。优先完成当前目标。",
            MissionFailure.Core=>"指挥中心失守。把防御和预备队留在矿道入口。",
            MissionFailure.Squad=>"小队已失去作战能力。让狙击手留在后排，受伤时撤回医疗兵身边。",
            MissionFailure.Escort=>"护送目标损毁。先清掉路口的敌人，再让车辆通过。",
            MissionFailure.Agent=>"没有可执行任务的间谍。清理哨兵后再让他靠近。",
            MissionFailure.Intel=>"任务设施提前被摧毁。先派专员行动，让主力在射程外等候。",
            MissionFailure.Defence=>"守备目标失守。留队守住标记处，工程兵能持续维修。",
            MissionFailure.Crew=>"没有足够的步兵或载具。把搭车和驻楼的兵力留到交接完毕。",
            _=>"重新部署即可再试。"
        };
        public static MissionPlan Get(int id)
        {
            if ((uint)(id-1)>=Count) throw new ArgumentOutOfRangeException(nameof(id));
            return plans[id-1];
        }
        public static MatchConfig Setup(int id)
        {
            var p=Get(id);
            return new MatchConfig { mission=id, map=p.map, seed=41000+id, timeLimit=2400,
                credits=StartingFunds(p), seats=new[]{
                    new Seat { team=0, faction=p.country, name="灯塔小队" },
                    new Seat { team=1, faction=Enemy(p), name="封港军" }
                } };
        }
        private static int StartingFunds(MissionPlan p) => p.squad ? 1200 : p.credits;
        // The interceptors on sentry duty and the jetpack assault use the
        // same faction rosters as their counterparts in regular matches.
        private static int Enemy(MissionPlan p) => p.id switch
        {
            2 or 20 => 2, 11 => 8, _ => 5
        };
        internal static string Validate(MatchConfig c)
        {
            if ((uint)(c.mission-1)>=Count) return "未知剧情任务";
            var p=Get(c.mission);
            return c.map==p.map && c.seed==41000+p.id && c.credits==StartingFunds(p) &&
                c.timeLimit==2400 && c.victory==0 && !c.tutorial && c.seats.Length==2 &&
                c.seats[0].team==0 && c.seats[1].team==1 && c.seats[0].ai==0 && c.seats[1].ai==0 &&
                c.seats[0].faction==p.country && c.seats[1].faction==Enemy(p) ? "" : "剧情任务部署不匹配";
        }
        internal static bool ValidProgress(Snapshot s)
        {
            var m=s.story;
            if (m.id==0) return m.stage==0 && m.value==0 && m.x==0 && m.z==0 && m.since==0 &&
                m.waves==0 && m.nextWave==0 && m.reason==MissionFailure.None;
            if ((uint)(m.id-1)>=Count || s.players.Length!=2 || s.victory!=0) return false;
            var p=Get(m.id);
            if ((uint)m.stage>=(uint)p.goals.Length || m.reason>MissionFailure.Crew) return false;
            var goal=p.goals[m.stage];
            if (!s.ended)
            {
                if (s.winner!=-1 || m.reason!=MissionFailure.None || m.value>=goal.number) return false;
            }
            else if (m.reason==MissionFailure.None)
            {
                if (s.winner!=0 || m.stage!=p.goals.Length-1 || m.value!=goal.number) return false;
            }
            else if (s.winner!=1) return false;
            if ((uint)m.waves>(uint)goal.WaveCount || (m.waves<goal.WaveCount ? m.nextWave<=s.tick : m.nextWave!=0))
                return false;
            int edge=MapData.Side(s.map,s.UsesFrontline);
            return s.map==p.map && s.seed==41000+p.id && s.timeLimit==2400 &&
                s.players[0].team==0 && s.players[1].team==1 && s.players[0].faction==p.country &&
                s.players[1].faction==Enemy(p) &&
                (uint)m.x<(uint)edge && (uint)m.z<(uint)edge && (uint)m.since<=(uint)s.tick &&
                (uint)m.value<=(uint)goal.number && (uint)m.nextWave<=s.timeLimit*World.Hz+120*World.Hz;
        }

        private static CampaignGoal Go(int x,int z,string title,string hint,Kind kind=Kind.None) =>
            new CampaignGoal(ObjectiveType.Reach,kind,1,x,z,title,hint);
        private static CampaignGoal Clear(int x,int z,string title,string hint) =>
            new CampaignGoal(ObjectiveType.Clear,Kind.None,1,x,z,title,hint);
        private static CampaignGoal Build(Kind k,int x,int z,string title,string hint) =>
            new CampaignGoal(ObjectiveType.Build,k,1,x,z,title,hint);
        private static CampaignGoal Train(Kind k,int count,string title,string hint) =>
            new CampaignGoal(ObjectiveType.Train,k,count,0,0,title,hint);
        private static CampaignGoal Raid(Kind k,int x,int z,string title,string hint) =>
            new CampaignGoal(ObjectiveType.Infiltrate,k,1,x,z,title,hint);
        private static CampaignGoal Break(Kind k,int x,int z,string title,string hint) =>
            new CampaignGoal(ObjectiveType.Destroy,k,1,x,z,title,hint);
        private static CampaignGoal Hold(Kind k,int seconds,int x,int z,string title,string hint) =>
            new CampaignGoal(ObjectiveType.Guard,k,seconds,x,z,title,hint);
        private static CampaignGoal Secure(int seconds,int x,int z,string title,string hint) =>
            new CampaignGoal(ObjectiveType.Secure,Kind.None,seconds,x,z,title,hint);
        private static CampaignGoal Hit(Kind k,int x,int z,string title,string hint) =>
            new CampaignGoal(ObjectiveType.Strike,k,1,x,z,title,hint);
        private static CampaignGoal Tech() => new CampaignGoal(ObjectiveType.Research,Kind.Lab,1,0,0,
            "完成一条研究路线","选中科技中心。装甲路线更耐打，机动路线转场快，任选一条。");

#pragma warning disable UAL0010, UAL0013
        private static readonly MissionPlan[] plans={
            new MissionPlan(1,"最后的路标",0,0,0,0,
                "盐港的灯一盏接一盏熄了。值班员只来得及发出三个坐标。你带四名步兵沿盐路找他。",
                "信号箱里有一张雪汀镇的车票。背面写着「救护队还在等车」。",
                Go(19,16,"带一名士兵到路标","点选己方步兵，再点光圈移动。电脑用左键选人、右键下令。点目标栏可以定位。"),
                Clear(27,23,"清除路障旁的两名哨兵","框选全队，使用「进攻」点路口，或直接点敌人集火。普通移动途中不会还击。"),
                Go(32,32,"走到盐路中央的信号箱","把队伍带到第二个光圈。以后也可以点目标栏，在地图上寻找任务地点。")),
            new MissionPlan(2,"雪地长镜",6,3,0,0,
                "救护队被困在钟楼背面。两名狙击手、侦察兵和医疗兵从南街进入。镇里没有兵营。",
                "路口安全了。最后一名司机说，救护车已经绕去盐港，车上还带着一名电工。",
                new CampaignGoal(ObjectiveType.Snipe,Kind.Sniper,1,26,22,"让狙击手击中哨兵","选狙击手向前进攻。射程超过十一格，一枪能击倒普通步兵。让医疗兵跟在后面。"),
                Clear(32,32,"清空钟楼广场","侦察兵探路，狙击手远射。狙击手装填时不要冲进人群，也不要让医疗兵顶在最前面。"),
                Go(41,31,"在东街接应救护队","广场已经安全。派一名队员穿过东街到达光圈。")),
            new MissionPlan(3,"迟到的车",0,0,0,1,
                "救护车断了传动轴。工程兵在废车场里敲了三下车门，这是灯塔小队的暗号。",
                "电工交出配电图。海堤主站被切断，第一批备用发电机得靠我们自己造。",
                Go(23,20,"抵达废车场","先让装甲步兵进攻路口。到达后，工程兵和救护车会加入队伍。"),
                Go(32,32,"把运兵车护送到中转站","单选运兵车下令。让步兵先探路，工程兵会自动修复附近的车。",Kind.Carrier),
                Go(43,41,"护送运兵车离开盐路","车辆损毁就会失败。派步兵集火反装甲车，确认安全再带车通过。",Kind.Carrier)),
            new MissionPlan(4,"第一笔电费",0,0,1200,1,
                "电工把控制台钥匙交给了你。守港队要靠这里的潮晶买下第一批电缆。",
                "港区亮了十二秒。雪镇紧接着发来求援，老电网带不动新增的守备塔。",
                Build(Kind.Turbine,12,6,"建成一座发电站","打开建造，选发电站，在基地附近绿色空地确认。别堵住矿场和精炼厂之间的路。"),
                new CampaignGoal(ObjectiveType.Collect,Kind.Harvester,144,5,18,"累计运回 144 潮晶","两辆采矿车会自动出发，卸完矿才到账。选中闲置矿车可点自动采矿。"),
                Build(Kind.Barracks,17,10,"建成兵营","发电站竣工后才能建兵营。留出门前空地，士兵需要位置出营。"),
                Train(Kind.Guard,3,"训练三名装甲步兵","打开步兵栏，点三次装甲步兵。轮到队首才扣款，留意等待资金的提示。"),
                Clear(29,22,"带新兵清除路卡","框选新兵和老队员，进攻标记处。让部队一起抵达。")),
            new MissionPlan(5,"全城熄灯",6,6,1100,1,
                "积雪压断了外线。防御塔没有回应，雷达屏幕一片黑。城外还有两拨敌人。",
                "电工没找到烧断的线。有人改动了开关，并在现场留下北仓的通行证。",
                new CampaignGoal(ObjectiveType.Power,Kind.Turbine,1,12,6,"恢复基地供电","断电时小地图和基地武器离线。建造发电站，供电达到用量后自动恢复。"),
                Hold(Kind.Core,45,11,11,"守住指挥中心 45 秒","通电后塔会自动射击。选中受损建筑点维修，保留一队步兵守住发电站。")),

            new MissionPlan(6,"北仓末班车",7,4,0,1,
                "北仓的道闸只认运输车。让两名队员带着通行证上车，占住公路旁的值班楼。",
                "楼上藏着一部收报机。对方把每晚的断电时间发往雪汀镇，频率只在雷达站内公开。",
                new CampaignGoal(ObjectiveType.Board,Kind.Carrier,2,39,39,"至少两名步兵登车","选中步兵，再点己方装甲运兵车。只需要两人，其他人可以步行掩护。"),
                Go(50,39,"让运兵车驶抵北仓","带车到大道光圈。装甲运兵车可以边打边接应，别让它单独闯入路口。",Kind.Carrier),
                new CampaignGoal(ObjectiveType.Garrison,Kind.House,1,56,34,"派步兵进驻值班楼","选车卸载，再选步兵点标记的空楼。驻军能借楼房掩护自动开火。"),
                Hold(Kind.House,40,56,34,"保住值班楼 40 秒","保持楼内有驻军。工程兵能维护楼房，其他人掩护侧门。")),
            new MissionPlan(7,"雪线耳语",6,3,0,0,
                "侦察兵在雪地里找到一排脚印，走到雷达站就消失了。狙击手负责清掉哨兵，间谍负责找频率。",
                "截获的呼号属于港区自己的运输队。有人正用我们的潮晶，给封锁线上的部队发饷。",
                Clear(26,22,"清除反间谍巡逻队","敌方侦察兵八格内能识破间谍。两名狙击手先行，让间谍留在原地。"),
                Raid(Kind.Relay,40,31,"让间谍潜入雷达站","单选间谍，靠近后点敌方雷达站。通电雷达十格内能报警，哨兵已清除就能通过。"),
                Go(48,39,"沿截获的路线撤离","雷达共享十六格视野二十秒。间谍完成任务后离场，带任意队员到达出口。")),
            new MissionPlan(8,"失踪的账本",0,8,0,1,
                "仓库拒绝出示账本。我们的接应车被扣在对岸，得从精炼厂取回通行费。",
                "账本上没有采购记录，只有一笔又一笔的停电补偿。下一个收款人驻扎在盐桥。",
                Raid(Kind.Depot,27,22,"从精炼厂取回资金","间谍绕开近身步兵，点敌方精炼厂潜入。别让护卫先打坏厂房。"),
                Go(33,32,"接回被扣的车辆","钱已经到账，先派护卫去桥边接车。狙击手能在桥头掩护。"),
                Go(47,43,"把车和账本送回检查站","先处理路口的反装甲车。车上有账本，不能损失。",Kind.Carrier)),
            new MissionPlan(9,"二十四秒",0,9,0,1,
                "盐桥守军把广播接进了塔群电网。切断供电，趁备用机还没启动，拆掉他们的广播前哨。",
                "广播戛然而止。短暂的静默里，传来一支无人机分队的求救信号。",
                Raid(Kind.Turbine,27,22,"潜入发电站","间谍不用开火。贴近并点选敌方发电站，断电后装甲增援从盐路抵达。"),
                Break(Kind.Beacon,38,35,"趁停火摧毁广播前哨","全队集火前哨。断电持续二十四秒，错过窗口可再派间谍，或用攻城车拆塔。")),
            new MissionPlan(10,"回声首飞",6,Nations.Ukraine,1700,1,
                "机场里只剩一条跑道。乌克兰分队把两架「回声」的图纸摊在机库门上，目标是街对面的干扰站。",
                "干扰消失了。来自云塔高地的气象员报告，一支低空编队正在顺风接近。",
                Train(Kind.Drone,2,"在机场制造两架回声","打开空军栏，点两次自爆无人机。它们不占固定翼机位，每架只能撞击一次。"),
                Hit(Kind.Relay,33,32,"用无人机命中干扰站","先移动到光圈附近侦察，再点敌方雷达站攻击。攻击移动不会自行引爆，丢失视野需重新指定。"),
                Break(Kind.Relay,33,32,"摧毁干扰站","再派一架命中同一座雷达站。被拦截或中途停下时，可以继续从机场补充。")),
            new MissionPlan(11,"风从北面来",4,5,1900,2,
                "气象站认出了直升机的声音。机群会沿山谷进入基地，塔群只有一条射界，得给矿线留一辆防空车。",
                "最后一架直升机在山口折返。它一直盯着雪镇的旧维修厂，那里一定有值得保护的东西。",
                Build(Kind.Flak,24,23,"建成双联高射炮","在矿线旁留下射界。高炮只能打空中单位，和防御塔一样需要供电。"),
                Train(Kind.Weaver,1,"从维修厂调出防空车","支援栏可以生产防空车。它能伴随车队转场，断电也照常开火。"),
                Hold(Kind.Core,60,17,17,"守住指挥中心 60 秒","三波空地来袭。把防空车留在直升机航线上，装甲步兵处理地面的突破口。")),
            new MissionPlan(12,"车间里的灯",6,0,2600,3,
                "车间里有一盏用电池点亮的小灯。老师傅说，只要把行车修好，他就能让攻城车重新上路。",
                "墙后的货单指向折光双堤。桥上已经有人在等我们，但他们把车灯都关了。",
                new CampaignGoal(ObjectiveType.Repair,Kind.Workshop,1,16,5,"修好受损的维修厂","选中维修厂，点维修直到满血。维修需要潮晶，工程兵也能帮助修复。"),
                Build(Kind.Lab,6,6,"建成科技中心","看清供电余量再造。必要时先加一座发电站，给研究和生产留出功率。"),
                Tech(),
                Train(Kind.Rook,2,"制造两辆攻城车","科技中心竣工后，打开支援栏生产攻城车。它们对建筑伤害高，不能独自顶住步兵。"),
                Break(Kind.Spire,40,32,"拔掉街口防御塔","让侦察兵提供视野，攻城车直接点塔。受损车辆撤回维修厂，避免炮座失能。")),
            new MissionPlan(13,"盐桥接力",3,4,0,2,
                "车队没开灯，因为桥另一端架起了反装甲炮。让采矿车装着备用电池经过双堤，潮水再高也得过去。",
                "电池抵达北岸。第一台恢复的雷达发现一个穿我方制服的陌生人，正在替哨兵带路。",
                Go(89,89,"把采矿车护送至桥西","中坦先行，反装甲车拉开距离。只需护送，不要让载货矿车去采矿。",Kind.Harvester),
                Secure(12,103,89,"在桥东稳住 12 秒","派地面部队占住光圈，敌我同时在内会暂停计时。过桥时别把维修车留在前面。"),
                Go(119,89,"护送采矿车到北岸站台","集火反装甲车，再让采矿车越过永久桥面。防空车可以掩护最后一段。",Kind.Harvester)),
            new MissionPlan(14,"认不出的哨兵",7,3,2000,3,
                "北仓换岗名单被调了包。雷达一旦倒下，整条运输线就只剩肉眼。派人沿仓库外墙巡查。",
                "冒名者交出了下一张名单。雪镇医院的末班车被列在了封锁计划的第一行。",
                Train(Kind.Scout,2,"增派两名侦察兵","把侦察兵放在发电站与雷达之间。靠近就会自动识破间谍，狙击手能远距离拦阻。"),
                Hold(Kind.Relay,65,34,34,"护住雷达站 65 秒","间谍混在袭击中。断电后小地图会熄灭，靠机动部队守住雷达站，等供电恢复。"),
                Break(Kind.Barracks,66,40,"摧毁冒名者的兵营","确认雷达安全后派一支装甲队沿大道反攻。沿路空楼能驻军掩护回程。")),
            new MissionPlan(15,"空座位",6,1,0,2,
                "运兵车给最后一名伤员留了空位。先占住广场，再把他送过两条街。没有后方基地，也没有替补司机。",
                "伤员拿出一枚灯塔钥匙。钥匙齿上刻着云塔高地的高度，那里能看清整个海峡。",
                Secure(16,32,32,"守住广场接应伤员","让地面小队进入光圈并清理威胁。医疗兵留在后排，维修车留给运兵车。"),
                Go(42,32,"护送运兵车至东街","路口有反装甲车，先用坦克分担第一轮火力，再让运兵车跟进。",Kind.Carrier),
                Go(52,50,"护送运兵车撤出雪镇","东街北段有伏兵。防空车拦截直升机，狙击手掩护拐角，别让车队分散。",Kind.Carrier)),

            new MissionPlan(16,"向前一座塔",4,7,2600,4,
                "站在山脚看不见灯塔。把前哨推进到标记的山口，让守备队在这里接住下一波冲击。",
                "第一束灯光照到了海峡，却没有照回盐港。后方发来最后一条短报，只有四个字「电工失踪」。",
                Build(Kind.Beacon,31,29,"在山口四格内建前哨","先派侦察兵点亮光圈，在标记四格内建前哨站。前哨可以离己方建筑二十三格。"),
                Build(Kind.Spire,35,27,"在山口六格内建防御塔","选前哨查看扩张范围。塔要靠近目标圈，留出通道。挑战双塔请先再建一座电站。"),
                Hold(Kind.Beacon,60,31,29,"守住山口前哨 60 秒","先把维修车、反装甲车和防空车调到前沿，再补塔和生产。守住东北和东侧。"),
                Break(Kind.Yard,57,43,"摧毁山谷战车工厂","补充反装甲和攻城部队。让中坦扛住火力，支援车从后方跟上。")),
            new MissionPlan(17,"停电之后",0,9,2300,4,
                "一名间谍已经进了控制室。备用机需要二十四秒，盐路上却已经响起发动机声。我们也有一张底牌。",
                "供电恢复。电工从对方控制室传来坐标，附言是「别往跑道上飞，先看高炮」。",
                Hold(Kind.Core,50,11,11,"断电期间守住基地","间谍破坏会自行解除。用坦克守住路口，防空车保护矿线。多建电站不能缩短破坏时间。"),
                Raid(Kind.Turbine,33,31,"派间谍切断对方电网","单选间谍前往盐路。别让护卫误伤发电站，间谍损失时可以在雷达站和兵营齐备后补训。"),
                Break(Kind.Core,46,44,"反攻敌方指挥中心","塔群重新通电前尽快集火。错过窗口可补训间谍，或用远程攻城车逐个清除。")),
            new MissionPlan(18,"别往跑道飞",2,Nations.Ukraine,2700,4,
                "「回声」分队重新归队。高射炮挡在通往机场的航线上，地面部队得先为他们开一条路。",
                "跑道上没有飞机，只有运往北仓的空油桶。敌军放弃空运，正把最后一批人送入地下。",
                Break(Kind.Flak,40,29,"地面部队拆除高炮","高炮不会攻击地面部队。先派装甲车队解决它，再让无人机进入这片空域。"),
                Train(Kind.Drone,3,"制造三架回声","在空军栏制造无人机。机位满了也能生产。先把地面部队停在机场射程外。"),
                Hit(Kind.Hangar,54,40,"无人机命中敌方机场","先侦察找到机场，再向建筑直接下攻击命令。集中多架可以连续命中。"),
                Break(Kind.Hangar,54,40,"关闭敌方机场","如果只剩残血，地面部队也能收尾。别忘了分散躲避自行火炮。")),
            new MissionPlan(19,"没有回程票",7,3,0,2,
                "北仓地下的电缆有两道锁。情报员从雷达站取口令，电工再切断外线。没有基地，只有背包里的补给。",
                "地下室里没有敌军，只有一排定时开关。电工把所有开关推回原位，留下一路供黎明总攻使用。",
                Clear(55,39,"消灭大道上的侦察哨","狙击手分两组交替开火，保护三名间谍。至少留两名间谍完成后续任务。"),
                Raid(Kind.Relay,65,40,"从雷达站取回口令","先用间谍靠近雷达站。别让步兵攻击设施，拿到视野后立刻找东侧发电站。"),
                Raid(Kind.Turbine,76,44,"切断东侧发电站","换另一名间谍行动。让其他人停在塔群射程外，待停火信号发出再冲过街道。"),
                Go(85,53,"至少一人抵达撤离点","派侦察兵快速通过。若供电恢复，可再派间谍，或从北侧绕过塔群。")),
            new MissionPlan(20,"把灯留给黎明",0,0,3300,6,
                "所有港口都在等同一个信号。守住主站，夺回中央路口，再拆除封港军的指挥中心。天亮之前，由你指挥。",
                "第一艘运输船应着灯光进港。值班员把那张旧车票还给你。背面多了一行小字「老兵，下一班岗交给你了」。",
                Tech(),
                Hold(Kind.Core,85,11,11,"迎击四波联合反攻","自行选择科技路线，修复基地，保护采矿车。留一支机动预备队防止侧翼突袭。"),
                Secure(25,32,32,"控制盐路枢纽 25 秒","地面部队进入光圈，清除争夺者。后方补充兵力，工程兵和医疗兵保持持续战斗力。"),
                Break(Kind.Yard,44,39,"摧毁敌方战车工厂","先拆工厂切断增援。可派间谍破坏供电，也可以用攻城车在防御塔射程外开火。"),
                Break(Kind.Core,53,53,"攻占最后的指挥中心","最后一次集火。留下守军和电力，掩护攻城车靠近，击毁指挥中心即可完成战役。")),
        };
#pragma warning restore UAL0010, UAL0013
    }
}
