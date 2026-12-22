#if !TIDE_PUBLIC
using System.Collections;
using System.Linq;
using Tide.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Isolated suite. Use the actual menu, combat orders and button raycasts for
        // the introductory victory. Later layout samples never grant unlocks.
        IEnumerator CoastChecks()
        {
            yield return PressUI("剧情战役");
            Check(ScreenPage==Page.Story&&UnlockedMission==1&&storyChoice==1,"enter at chapter one");
            yield return PressUI("任务2");
            Check(storyChoice==2&&ui.Base.GetComponentsInChildren<Button>().Any(
                b=>b.name=="Btn·通过第 1 关后开放"&&!b.interactable),"locked briefing");
            yield return PressUI("任务1");
            yield return Picture("01-briefing",.08f);
            yield return PressUI("通关示范");
            if(!Demonstrating){Check(false,"missing winning replay");yield break;}
            Check(Game.Spectating&&Game.Paused&&!Game.Reveal&&Game.Self==0,"coach begins paused in player view");
            yield return Picture("01-demo",.08f);
            yield return PressUI("播放");
            Game.Speed=4;
            yield return new WaitUntil(()=>ScreenPage==Page.Result||!Session);
            Check(Demonstrating&&Game.Player.Verified&&campaign.cleared==0&&UnlockedMission==1&&
                !Challenge(1)&&!Medal(1),"demo cannot unlock campaign progress");
            yield return Picture("01-demo-result",.08f);
            yield return PressUI("亲自上阵");
            if(!LiveStorySquad){Check(false,"no opening squad");yield break;}
            yield return LayoutReady();
            Check(Game.View.story.id==1&&Game.Me.units==4&&!PinnedBuild&&!construction&&cardCount==0,
                "only four infantry, production hidden");
            yield return PressUI("任务操作");
            Check(Command.Selected.Count==4,"mission shortcut selects the section");
            yield return PressUI("定位任务");
            yield return Picture("02-waypoint",.12f);
            Open(Page.Pause);
            yield return Picture("03-journal",.12f);
            yield return PressUI("返回战场并定位目标");
            Check(ScreenPage==Page.Board&&!Game.Paused,"return from journal");
            Game.Speed=4;
            for(int order=0;order<16&&!Game.Over;order++)
            {
                var m=Game.View.story;
                Command.Troops(false);
                Command.Order(m.Goal.type==ObjectiveType.Clear?Op.AttackMove:Op.Move,new Vector2(m.x,m.z));
                int until=Game.View.tick+7*World.Hz;
                yield return new WaitUntil(()=>Game.Over||Game.View.story.stage!=m.stage||Game.View.tick>=until);
            }
            yield return null;
            bool won=ScreenPage==Page.Result&&Game.View.winner==0&&campaign.cleared==1&&UnlockedMission==2;
            Check(won,"first win by player orders unlocks second mission");
            yield return Picture("04-result",.12f);
            if(!won)yield break;
            yield return PressUI("下一关");
            Check(ScreenPage==Page.Story&&storyChoice==2,"next briefing");
            yield return PressUI("开始第 2 关");
            yield return PressUI("任务操作");
            Check(LiveStorySquad&&Command.Focus.kind==Kind.Sniper,"sniper selected from objective");
            yield return Picture("05-sniper",.12f);
            RetireSave();Port();

            Begin(new Battle(Campaign.Setup(5)));
            yield return LayoutReady();
            Check(Operations.Blackout(Game.View)&&radarCover&&radarCover.gameObject.activeInHierarchy,
                "blackout hides radar");
            yield return Picture("06-no-power",.12f);
            yield return PressUI("任务操作");
            Check(Command.Blueprint==Kind.Turbine,"objective opens a generator blueprint");
            if(Command.Blueprint!=Kind.Turbine)yield break;
            var goal=Game.View.story;
            Command.Preview(new Vector2(goal.x,goal.z));
            Check(Command.Confirm(),"start repair of grid");
            Game.Speed=4;
            yield return WaitBuilt(Kind.Turbine);
            yield return LayoutReady();
            Check(Game.Me.Powered&&Game.View.story.stage==1&&radarCover&&!radarCover.gameObject.activeInHierarchy,
                "radar returns with power and wave timer starts");
            yield return Picture("07-powered",.12f);
            RetireSave();Port();

            Begin(new Battle(Campaign.Setup(10)));
            yield return LayoutReady();
            yield return PressUI("空军");
            Check(Game.Me.faction==Nations.Ukraine&&cards.Take(cardCount).Any(c=>c.def.kind==Kind.Drone),
                "drone available from air tab");
            yield return Picture("08-drone",.12f);
            RetireSave();Port();
            Check(campaign.cleared==1&&UnlockedMission==2,"layout samples never grant progression");
        }
    }
}
#endif
