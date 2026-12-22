#if !TIDE_PUBLIC
using System;
using System.Collections;
using UnityEngine;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        IEnumerator GestureOptions()
        {
            var before=Game.Commands;
            float view=Rig.Size;
            var selection=Command.Selected.Count;
            Open(Page.Settings);
            yield return PressUI("触控手势");
            Check(preferences==2&&Game.Paused,"touch preferences suspend local sim");
            yield return PressUI("标准");
            yield return PressUI("标准速度");
            yield return PressUI("标准上移");
            yield return PressUI("标准范围");
            yield return PressUI(Options.SaveHold.ToString("0.00")+" 秒");
            yield return PressUI(Options.DoubleTap.ToString("0.00")+" 秒");
            yield return Picture("07-touch-settings",.062f);
            Check(ui.DragUnits==18&&Options.PinchRatio>1&&Options.PlanLift==87&&Options.TapRadius>1&&
                Options.SaveHold>.61f&&Options.DoubleTap>.39f,"touch settings applied");
            var round=JsonUtility.FromJson<ClientOptions>(JsonUtility.ToJson(Options));
            Check(round.PlanLift==87&&round.DragDistance==18&&Mathf.Approximately(round.DoubleTap,Options.DoubleTap),"touch settings roundtrip");
            yield return PressUI("恢复手势默认");
            Check(ui.DragUnits==13&&Options.PinchRatio==1&&Options.PlanLift==63&&Options.TapRadius==1&&
                Options.SaveHold==.47f&&Options.DoubleTap==.31f,"reset touch settings");
            Open(Page.Board);yield return null;
            Check(Game.Commands==before&&Mathf.Abs(Rig.Size-view)<.01f&&Command.Selected.Count==selection,
                "settings preserve deployment, order count and lens");
            Check(ResolutionScale(2400,1080,0,0)<.69f&&ResolutionScale(2400,1080,1,0)>.87f&&
                ResolutionScale(2400,1080,1,1)==1&&ResolutionScale(2400,1080,0,2)<ResolutionScale(2400,1080,0,0)&&
                ResolutionScale(960,540,0,0)==1,"pixel budget uses area and retains native opt-in");
        }
    }
}
#endif
