using UnityEngine.UI;
using Tide.Sim;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Keep the short labels on small screens. Mouse users can pause over
        // an order before committing it, using the existing product readout.
        void InspectOrder(Button button,int slot,bool trucks=false)
        {
            if(!Desktop)return;
            InspectOnHover(button,()=>
            {
                bool hotkeys=!Options.customKeys;
                (string title,string action,string tip) help=slot switch
                {
                    0 when Command.SpecialSelection==Kind.Spy=>("潜入",hotkeys?"A 或 F   ·   点敌方电站、雷达或精炼厂":"点敌方发电站、雷达站或精炼厂","最近一人潜入后离场。可断电 24 秒、侦察 20 秒或转移资金。"),
                    0 when Command.SpecialSelection==Kind.Drone=>("无人机突击",hotkeys?"A 或 F   ·   点可见的地面敌军":"点可见的敌方地面目标","接触时引爆并波及附近敌军。中途可停止，目标脱离视野后需重新指定。"),
                    0 when trucks=>("指定矿床","点矿床中心","让矿车专采这一处。临时停产时会等回补，彻底采尽后再转场。"),
                    0=>("进攻移动",hotkeys?"A 或 F   ·   点目的地":"点目的地","向指定位置推进，途中遇敌会停下交战。想直接穿过战线时用强移。"),
                    1=>("停止",hotkeys?"S   ·   立即执行":"立即执行","取消当前命令和后续路线。固定翼会返航。矿车停止后，点「自动采矿」复工。"),
                    2=>("原地驻守",hotkeys?"G   ·   立即执行":"立即执行","地面部队守住当前位置，只打射程内的敌人。驻守的步兵不会给己方车辆让道。"),
                    3=>("巡逻",hotkeys?"Z   ·   点巡逻终点":"点巡逻终点","在出发地和终点之间往返，遇敌交战。按住 Shift 连点可增加路点，Esc 结束设点。"),
                    4=>("跟随","点己方或盟友的单位","部队会跟随目标移动。选择一支护卫队，再点矿车或运兵车。"),
                    5=>("撤回与返航",hotkeys?"V   ·   立即执行":"立即执行","命令地面部队撤回基地。固定翼返回可用机场补给。"),
                    6=>("追加选择","点选或框选","保留已选部队，再把新选中的单位加入。再次点此按钮可退出。"),
                    7=>("剔除选择","点选或框选","从当前选择里移除单位，保留它正在执行的任务。"),
                    8=>("连续下令","可按住 Shift 追加路点","把路点依次加到已有命令后面。停止、驻守、撤回和分散会立即生效。"),
                    9 when trucks=>("自动采矿","替换矿车的现有命令","有货的矿车先交货，空车在探明的矿区间自行调度。要集中开采一处，点「指定矿」。"),
                    9=>("强制对地开火","Ctrl + 点击地面",Game.View.UsesFrontline?
                        "点山岩、树木路障或废墟可开火清障。目标离开后仍压制原地，按停止解除。":
                        "向指定坐标射击。目标离开后火力仍落在原地。按停止或另下命令可解除。"),
                    10=>("强行移动",Options.leftOrders?"点目的地":"Alt + 右键","向目标位置前进。中坦、重坦可点敌方步兵尝试碾压，实际撞到才生效。"),
                    11=>("分散",hotkeys?"X   ·   立即执行":"立即执行","让部队向周围的空地散开，避开集中炮火或清空出口。固定翼保持原任务。"),
                    _=>("矿车调度","点余额轮选矿车","优先定位闲置或久未作业的矿车。缺少精炼厂或 60 秒未交矿时亮起警示。")
                };
                modelName.text=help.title;
                modelCost.text=help.action;
                modelTips.text=help.tip;
            });
        }

        string TargetHint(Op order)
        {
            if(Command.Multi||Command.Remove||Command.Chain)return OpName(order);
            return order switch
            {
                Op.ForceFire=>Game.View.UsesFrontline?"强制开火  ·  点地面或山岩清障":"强制开火  ·  点地面，固定落点",
                Op.Move=>Command.OnlyTrucks?"强移  ·  点目的地":"强移  ·  中坦、重坦可碾压敌兵",
                Op.Patrol=>"巡逻  ·  点终点，往返交战",
                Op.Harvest=>"指定矿  ·  点矿床中心",
                Op.Follow=>"跟随  ·  点己方或盟友",
                Op.Board when Command.SpecialSelection==Kind.Spy=>"搭乘  ·  点己方运兵车",
                Op.Board=>"进驻  ·  点载具或楼房",
                Op.Infiltrate=>"潜入  ·  点敌方电站、精炼厂或雷达站",
                Op.Attack=>"突击  ·  点可见的地面敌军",
                Op.AttackMove=>"进攻移动  ·  点目的地",
                _=>OpName(order)+"  ·  请选择目标"
            };
        }
    }
}
