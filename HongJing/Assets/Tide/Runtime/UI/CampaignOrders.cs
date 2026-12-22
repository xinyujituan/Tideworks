using Tide.Sim;
using UnityEngine;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // A shortcut selects an existing unit, producer or blueprint. The
        // player still decides where to travel, what to order and when to pay.
        static Kind MissionTool(MissionProgress m)
        {
            var g=m.Goal;
            return g.type switch
            {
                ObjectiveType.Infiltrate=>Kind.Spy,
                ObjectiveType.Strike=>Kind.Drone,
                ObjectiveType.Snipe=>Kind.Sniper,
                ObjectiveType.Board=>Kind.Guard,
                ObjectiveType.Garrison=>Kind.Carrier,
                ObjectiveType.Clear when m.id is 2 or 7 or 19=>Kind.Sniper,
                ObjectiveType.Build or ObjectiveType.Power or ObjectiveType.Research or
                ObjectiveType.Repair or ObjectiveType.Reach or ObjectiveType.Collect=>g.kind,
                ObjectiveType.Train=>Catalog.Get(g.kind).producer,
                ObjectiveType.Destroy when g.kind is Kind.Relay or Kind.Hangar=>Kind.Drone,
                ObjectiveType.Guard when m.id==6=>Kind.House,
                _=>Kind.None
            };
        }
        string MissionToolName(MissionProgress m)
        {
            if(m.Goal.type is ObjectiveType.Build or ObjectiveType.Power)return "准备建造";
            if(m.Goal.type==ObjectiveType.Train)return "打开生产";
            var kind=MissionTool(m);
            return kind switch
            {
                Kind.None=>"选中部队",Kind.Drone=>"选无人机",Kind.Carrier=>"选运兵车",
                Kind.Lab=>"选科技中心",Kind.Workshop=>"选维修厂",Kind.House=>"选值班楼",
                Kind.Guard=>"选步兵",Kind.Harvester=>"选采矿车",_=>"选"+CurrentDef(kind).name
            };
        }
        void AssistMission()
        {
            if(Demonstrating){FollowLesson(!followLesson);return;}
            if(!LiveStory||Game.Over)return;
            var m=Game.View.story;
            var tool=MissionTool(m);
            Command.Cancel();
            if(m.Goal.type is ObjectiveType.Build or ObjectiveType.Power)
            {
                FocusMission();
                SelectCategory(0);
                PlanCard(CurrentDef(tool));
                return;
            }
            if(tool==Kind.None){Command.Troops(false);return;}
            EntityState first=default,next=default;
            foreach(var unit in Game.View.Renderable())
            {
                if(unit.owner!=Game.Self||unit.kind!=tool)continue;
                if(first.id==0)first=unit;
                if(unit.id>Command.Primary&&next.id==0)next=unit;
            }
            if(next.id==0)next=first;
            if(next.id==0)
            {
                if(!m.NoBuild&&tool is Kind.Drone or Kind.Spy)
                {
                    SelectCategory(tool==Kind.Drone?3:1);
                    Note("请先补充"+CurrentDef(tool).name);
                }
                else if(m.Goal.type==ObjectiveType.Train)
                {
                    SelectCategory(0);construction=true;
                    Note("需要重建"+CurrentDef(tool).name);
                }
                else Note("当前没有可选的"+CurrentDef(tool).name+"，检查车内或驻楼的队员");
                return;
            }
            if(!m.NoBuild)SelectCategory(0);
            Command.Select(next.id);
            previousPrimary=Command.Primary;
            queuePage=0;
            Rig.Seek(Catalog.Get(tool).air?Rig.Above(next.x,next.z,FleetRenderer.Altitude(next)):
                new Vector2(next.x,next.z),true);
            Fleet.Pulse(next.x,next.z,Mint);
            if(m.Goal.type==ObjectiveType.Train)
                SelectCategory(tool==Kind.Hangar?3:tool==Kind.Workshop?4:tool==Kind.Yard?2:1);
        }

        // Transmission text is presentation only. Authoritative stage changes,
        // reinforcements and objectives come from the simulation.
        static string Transmission(int id,int stage)=>(id,stage) switch
        {
            (1,1)=>"值班员    /    路口有两名哨兵。别让队员单独过去。",
            (1,2)=>"值班员    /    信号箱就在前面。我把车票放在了里面。",
            (2,1)=>"司机    /    钟楼背面还有人。远远看着那条街就好。",
            (2,2)=>"司机    /    东街安全，过来接我们！",
            (3,1)=>"工程兵    /    车修好了，我们和你一起走。",
            (3,2)=>"工程兵    /    晚点几分钟没关系，先清理前面的敌人。",
            (4,1)=>"电工    /    电机在转了。等矿车把第一批货送回来。",
            (4,2)=>"值班员    /    矿款到账。把兵营建在矿道外。",
            (4,3)=>"教官    /    名册上有三个空位，去步兵栏招人吧。",
            (4,4)=>"教官    /    新兵到齐。老队员带路，向路卡出发。",
            (5,1)=>"电工    /    电表稳了。听见了吗？塔上的炮座在转。",
            (6,1)=>"车长    /    全员坐稳，北仓大道直行。",
            (6,2)=>"车长    /    到站。把队员送进路旁的值班楼。",
            (6,3)=>"报务员    /    给我四十秒，先别撤出楼里的守卫。",
            (7,1)=>"情报员    /    哨兵已经离岗。接下来交给我。",
            (7,2)=>"情报员    /    抄下这个频率。沿东侧的街撤出去！",
            (8,1)=>"会计    /    账本拿到了。桥头有辆车，钥匙在我这儿。",
            (8,2)=>"车长    /    接应车已到。护送我们到检查站。",
            (9,1)=>"车长    /    敌塔已停火。装甲队抵达，集火广播前哨！",
            (10,1)=>"回声    /    两架待命，先帮我们找到干扰站。",
            (10,2)=>"回声    /    命中。再补一击。",
            (11,1)=>"气象员    /    山口风向变了。矿道也要留一辆防空车。",
            (11,2)=>"气象员    /    北面出现低空编队。",
            (12,1)=>"老师傅    /    行车能用了，下一步去科技中心取图纸。",
            (12,2)=>"老师傅    /    装甲还是机动？两条路线都能支援攻城。",
            (12,3)=>"老师傅    /    到维修厂来，我给你备两辆攻城车。",
            (12,4)=>"车长    /    看见塔再开火，尽量别进它的射程。",
            (13,1)=>"司机    /    桥西就位。先稳住对岸，再给我放行信号。",
            (13,2)=>"司机    /    东岸在发信号，小心最后一段。",
            (14,1)=>"报务员    /    有人冒用换岗口令。检查发电站！",
            (14,2)=>"报务员    /    查到了，名单是从东侧兵营发出来的。",
            (15,1)=>"医护员    /    最后一名伤员上车了，带我们离开这里。",
            (15,2)=>"车长    /    东街已过，注意北边绕过来的直升机。",
            (16,1)=>"工程兵    /    山口的地基稳了，给前哨配上防御塔。",
            (16,2)=>"值班员    /    保持灯光。我正在对准海峡。",
            (16,3)=>"值班员    /    找到了，装甲车从山谷工厂开出来的。",
            (17,1)=>"电工    /    收到我的信号了吗？我也能关掉他们的电。",
            (17,2)=>"电工    /    闸已拉下。装甲队，出发！",
            (18,1)=>"回声    /    空域开放。地面部队先等一等。",
            (18,2)=>"回声    /    三架就位，请指定敌方机场。",
            (18,3)=>"回声    /    跑道受损，还有一部分机库完好。",
            (19,1)=>"情报员    /    第一道锁在雷达站。电工随时准备接手。",
            (19,2)=>"电工    /    口令正确，看见东侧发电站了。",
            (19,3)=>"值班员    /    灯灭了，趁现在穿过街口！",
            (20,1)=>"总台    /    四路敌军正在集结。留人守住电站。",
            (20,2)=>"总台    /    夺回中央路口，让后续车队跟上。",
            (20,3)=>"总台    /    敌方战车工厂还在送出增援，先打工厂。",
            (20,4)=>"值班员    /    所有灯塔都在等你发出最后的信号。",
            _=>""
        };
    }
}
