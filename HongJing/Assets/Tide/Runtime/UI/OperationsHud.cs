using System;
using Tide.Sim;
using TMPro;
using UnityEngine;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        RectTransform radarCover;
        TextMeshProUGUI radarHeading,radarCause,missionTitle,missionCounter,missionHint,missionStatus,missionShortcut;
        UnityEngine.UI.Image missionFill;
        bool missionFolded;
        int shownReport,shownCause,shownStage,shownValue,shownWave,shownSeconds;

        void RadarPanel()
        {
            radarCover=null;
            if(!Game.View.UsesOperations)return;
            Rect r=input.Minimap;
            radarCover=ui.Area("RadarOffline",r.x,r.y,r.width,r.height);
            var old=ui.In(radarCover);
            ui.Fill(0,0,r.width,r.height,Ink,true);
            for(int row=1;row<12;row++)ui.Fill(0,row*r.height/12,r.width,1,Fade(Steel,.22f));
            ui.Icon(Mark.Energy,r.width*.5f-19,r.height*.22f-14,38,Danger);
            ui.Mid("雷达离线",4,r.height*.4f,r.width-8,32,19,Danger,true);
            radarCause=ui.Mid("",3,r.height*.61f,r.width-6,34,15,Amber,true);
            ui.In(old);
            shownCause=shownReport=int.MinValue;
            RefreshRadar(Game.View);
        }

        void RefreshRadar(Snapshot snap)
        {
            if(!radarCover)return;
            bool off=Operations.Blackout(snap);
            if(radarCover.gameObject.activeSelf!=off)radarCover.gameObject.SetActive(off);
            if(radarHeading)
            {
                int cut=0,scan=0;
                if((uint)snap.seat<(uint)snap.players.Length)
                {
                    var reports=snap.players[snap.seat];
                    cut=Math.Max(0,(reports.sabotageUntil-snap.tick+World.Hz-1)/World.Hz);
                    scan=Math.Max(0,(reports.scanUntil-snap.tick+World.Hz-1)/World.Hz);
                }
                int key=cut*100+scan;
                if(shownReport!=key)
                {
                    shownReport=key;
                    radarHeading.color=key==0?Text:Amber;
                    radarHeading.text=cut>0&&scan>0?"停火 "+cut+"  侦察 "+scan:
                        cut>0?"敌塔停火 "+cut+" 秒":scan>0?"侦察 "+scan+" 秒":Game.Map.name;
                }
            }
            if(!off)return;
            var me=snap.players[snap.seat];
            int cause=me.outageUntil>snap.tick?(me.outageUntil-snap.tick+World.Hz-1)/World.Hz:
                Math.Min(-1,me.power-me.used);
            if(shownCause==cause)return;
            shownCause=cause;
            radarCause.text=cause>0?"间谍干扰   "+cause+" 秒":"缺电 "+(-cause)+"   /   建发电站";
        }

        void FocusMission()
        {
            if(!StoryBoard)return;
            if(Demonstrating)FollowLesson(false);
            var m=Game.View.story;
            Rig.Seek(new Vector2(m.x,m.z),true);
            Fleet.Pulse(m.x,m.z,Amber,3,1.2f);
        }

        void MissionPanel()
        {
            float w=Desktop?413:455, left=Desktop?14:18;
            if(Options.mirror)left=W-left-w;
            float y=Desktop?65:83, h=missionFolded?53:164;
            var area=ui.Area("Mission",left,y,w,h);
            var old=ui.In(area);
            ui.Fill(0,0,w,h,Fade(Ink,.94f),true);
            ui.Fill(0,0,3,h,Amber);
            var focus=ui.Button("",4,0,w-56,h,FocusMission,Fade(Ink,0));
            focus.name="Btn·定位任务";
            ui.Icon(Mark.Flag,15,15,21,Amber);
            missionTitle=ui.Label("",45,3,w-100,45,Desktop?17:18,White,TextAlignmentOptions.MidlineLeft,true);
            ui.Button("",w-49,4,44,43,()=>{missionFolded=!missionFolded;Open(Page.Board);},Deck,Muted,missionFolded?Mark.Plus:Mark.Minus);
            if(!missionFolded)
            {
                missionHint=ui.Wrap("",16,51,w-32,61,15,Text);
                ui.Button("",14,111,119,42,AssistMission,Steel).name="Btn·任务操作";
                missionShortcut=ui.Mid("",17,111,113,42,15,White,true);
                missionStatus=ui.Label("",144,111,w-268,42,14,Mint);
                missionCounter=ui.Label("",w-124,111,108,42,15,Amber,TextAlignmentOptions.MidlineRight,true);
                ui.Fill(3,h-4,w-3,4,Steel);
                missionFill=ui.Fill(3,h-4,0,4,Mint);
            }
            ui.In(old);
            shownStage=shownValue=shownWave=shownSeconds=-1;
            RefreshMission(Game.View);
        }

        void RefreshMission(Snapshot snap)
        {
            var m=snap.story;
            var g=m.Goal;
            var plan=Campaign.Get(m.id);
            int remaining=(snap.timeLimit*World.Hz-snap.tick+World.Hz-1)/World.Hz;
            int next=m.nextWave==0?0:Math.Max(0,(m.nextWave-snap.tick+World.Hz-1)/World.Hz);
            bool change=shownStage!=m.stage;
            if(change)
            {
                if(shownStage>=0)
                {
                    sound.Play(Cue.Ready);
                    var line=Transmission(m.id,m.stage);
                    if(line.Length>0&&toast&&(!toast.gameObject.activeSelf||message.color!=Danger))
                    {
                        Note(line);
                        expires=Time.unscaledTime+4.1f;
                    }
                }
                shownStage=m.stage;
                missionTitle.text=m.id.ToString("00")+"   /   "+(m.stage+1)+" · "+g.title;
                if(!missionFolded)
                {
                    missionHint.text=g.hint;
                    missionShortcut.text=Demonstrating?followLesson?"自由观察":"跟随部队":MissionToolName(m);
                }
            }
            if(Demonstrating)TrackLesson(snap,change);
            if(missionFolded)return;
            if(change||m.value!=shownValue)
            {
                shownValue=m.value;
                string unit=g.type is ObjectiveType.Guard or ObjectiveType.Secure?" 秒":"";
                missionCounter.text=g.number>1?m.value+" / "+g.number+unit:
                    (m.stage+1)+" / "+plan.goals.Length+" 项";
                BridgeUI.Layout(missionFill.rectTransform,3,160,(Desktop?410:452)*
                    (m.stage+(float)m.value/g.number)/plan.goals.Length,4);
            }
            if(Demonstrating)return;
            if(change||shownWave!=next||shownSeconds!=remaining)
            {
                shownWave=next;shownSeconds=remaining;
                missionStatus.color=remaining<120?Danger:next>0?Amber:Mint;
                missionStatus.text=remaining<120?"剩余 "+Math.Max(0,remaining)+" 秒":
                    next>0?"第 "+(m.waves+1)+"/"+g.WaveCount+" 波  "+next+" 秒":m.waves>0?"最后一波已出发":
                    g.type==ObjectiveType.Secure?"敌军入圈暂停计时":"定位   /   "+plan.title;
            }
        }

        bool OperationAlert(Snapshot s,SimEvent e)
        {
            if(e.kind is not (EventKind.Sabotage or EventKind.Theft or EventKind.Intelligence or
                EventKind.SpyExposed or EventKind.Relief))return false;
            bool ally=(uint)e.owner<(uint)s.players.Length&&s.players[e.owner].team==Game.Me.team;
            string who=e.owner==Game.Self?"我方":ally?"友军":"敌方";
            if(e.kind==EventKind.Relief){Note("后方送来 340 潮晶，优先恢复采矿");return true;}
            if(e.kind==EventKind.SpyExposed)
            {
                Note(ally?who+"间谍已被识破":"发现敌方间谍，派步兵拦截",true);
                if(!ally&&input!=null)input.Alert=new Vector2(e.x,e.z);
                Fleet.Pulse(e.x,e.z,ally?Amber:Danger);
                return true;
            }
            if(e.kind==EventKind.Sabotage)
            {
                sound.Play(Cue.Outage);
                if(ally)Haptic();
                Note(who+"发电站遭渗透    ·    基地武器和雷达停机 24 秒",ally);
            }
            else if(e.kind==EventKind.Theft)
                Note(ally?who+"精炼厂遭渗透，损失 "+e.target+" 潮晶":"间谍带回 "+e.target+" 潮晶",ally);
            else Note(ally?who+"雷达遭渗透，附近视野暴露 20 秒":"已获取敌方雷达附近视野 20 秒",ally);
            return true;
        }
    }
}
