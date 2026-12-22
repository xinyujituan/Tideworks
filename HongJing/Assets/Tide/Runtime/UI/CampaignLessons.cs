using System;
using System.IO;
using Tide.Sim;
using TMPro;
using UnityEngine;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        bool Demonstrating=>Game?.Demonstration==true;
        bool StoryBoard=>LiveStory||Demonstrating;
        bool followLesson,lessonPaused;
        int trackedTick=-1,trackedOrder=-1;
        string lessonAction;

        void WatchLesson(int id)
        {
            ReadCampaign();
            if(id<1||id>UnlockedMission)return;
            Battle preview;
            try
            {
                // Each line is one independently validated, winning player replay.
                // It never enters the player's save directory or match history.
                var source=Resources.Load<TextAsset>("Tide/CoastLessons");
                if(!source)throw new InvalidDataException();
                var lines=source.text.Split('\n');
                var data=JsonUtility.FromJson<ReplayData>(lines[id-1]);
                if(data?.config==null||data.config.mission!=id||data.simulation!=World.RulesVersion||
                    data.config.Validate()!=""||data.actions==null||data.actions.Length==0||
                    Array.Exists(data.actions,a=>a.seat!=0||a.level>=0||a.cmd==null))throw new InvalidDataException();
                preview=new Battle(data,true);
            }
            catch(Exception e) when(!(e is OutOfMemoryException))
            {
                Note("示范与当前规则不匹配，仍可正常出击。",true);
                return;
            }
            Begin(preview);
        }
        void TryLesson()
        {
            if(Demonstrating)Begin(new Battle(Campaign.Setup(Game.View.story.id)));
        }
        void FollowLesson(bool value)
        {
            followLesson=value;
            trackedTick=-1;
            if(missionShortcut&&!missionFolded)missionShortcut.text=value?"自由观察":"跟随部队";
        }

        static string LessonAction(Cmd c)=>c.op switch
        {
            Op.Infiltrate=>"派间谍潜入",Op.Attack=>"指定目标集火",Op.Move=>"向指定点移动",
            Op.Follow=>"跟随友军",Op.AttackMove=>"沿途迎敌",Op.Board=>"登车或驻楼",
            Op.Disembark=>"卸下乘员",Op.Repair=>"维修建筑",Op.Research=>"研究科技",
            Op.Rally=>"设置集结点",Op.Build=>"建"+Catalog.Get(c.kind).name,
            Op.Train when c.kind==Kind.Drone=>"制造回声",
            Op.Train when c.kind==Kind.Bastion=>"生产重型坦克",
            Op.Train when c.kind==Kind.Guard=>"训练装甲步兵",
            Op.Train=>"生产"+Catalog.Get(c.kind).name,_=>"下达指令"
        };

        // Follow only a unit that is visible to the recorded player. Recompute
        // the command index from the cursor so seeking in either direction works.
        void TrackLesson(Snapshot snap,bool reset)
        {
            if(!Demonstrating||review!=null||dragTick>=0)return;
            int tick=snap.tick;
            if(!reset&&tick==trackedTick&&lessonPaused==still)return;
            var actions=Game.Record.actions;
            int lo=0,hi=actions.Length;
            while(lo<hi)
            {
                int mid=lo+(hi-lo)/2;
                if(actions[mid].tick<=tick)lo=mid+1;
                else hi=mid;
            }
            int index=lo-1;
            bool changed=reset||index!=trackedOrder;
            if(changed)
            {
                lessonAction=index<0?"观察部署":LessonAction(actions[index].cmd);
                trackedOrder=index;
            }
            bool recent=index>=0&&tick-actions[index].tick<7*World.Hz;
            if(!missionFolded&&(changed||trackedTick<0||lessonPaused!=still||
                recent!=(index>=0&&trackedTick-actions[index].tick<7*World.Hz)))
            {
                missionStatus.color=Amber;
                missionStatus.text=still?"已暂停  ·  点播放":recent?lessonAction:
                    snap.story.nextWave>0?"准备迎击下一波":"观察战况";
            }
            if(followLesson&&(changed||trackedTick<0||tick/4!=trackedTick/4))
            {
                var m=snap.story;
                Vector2 at=new Vector2(m.x,m.z);
                if(index>=0)
                {
                    var c=actions[index].cmd;
                    if(c.op==Op.Build)at=new Vector2(c.x,c.z);
                    else if(c.ids!=null&&c.ids.Length>0)
                    {
                        Vector2 sum=Vector2.zero;
                        int count=0;
                        foreach(int id in c.ids)
                        {
                            var a=snap.Find(id);
                            if(a.id==0||a.owner!=0)continue;
                            sum+=new Vector2(a.x,a.z);count++;
                        }
                        if(count>0)at=sum/count;
                    }
                    if(!recent&&m.Goal.type is ObjectiveType.Guard or ObjectiveType.Secure)
                        at=new Vector2(m.x,m.z);
                }
                if(changed||trackedTick<0||(Rig.Desired-at).sqrMagnitude>.56f)Rig.Seek(at);
                if(changed)Fleet.Pulse(at.x,at.y,Mint);
            }
            trackedTick=tick;lessonPaused=still;
        }

        void LessonResult()
        {
            var s=Game.View;
            int id=s.story.id;
            bool ok=Game.Player.Verified&&s.winner==0&&CampaignChallenge.Earned(s)&&
                s.players[0].losses<=Campaign.Get(id).medalLosses;
            var o=Sheet(ok?"示范完成":"示范校验失败",StoryCaption(id),824,440,null);
            float x=o.x+34,y=o.y+97;
            ui.Label("通关示范    /    "+TimeLabel(s.tick)+"    /    损失 "+s.players[0].losses,
                x,y,756,42,22,White,TextAlignmentOptions.MidlineLeft,true);
            ui.Fill(x,y+54,756,1,Steel);
            ui.Icon(Mark.Flag,x,y+79,24,Amber);
            ui.Label(MedalGoal(Campaign.Get(id)),x+38,y+70,705,43,17,Amber);
            ui.Icon(Mark.Scope,x,y+126,24,Mint);
            ui.Label(CampaignChallenge.Description(id),x+38,y+117,705,43,17,Mint);
            ui.Wrap(ok?"这次示范同时完成了勋章和挑战。亲自通关后才会写入你的战役记录。":
                "示范未通过校验，战役记录未变。",x,y+170,750,60,17,ok?Text:Danger);
            ui.Button("战役选关",x,y+253,209,55,LeaveReview,Deck,Text,Mark.Map);
            ui.Button("再看一次",x+221,y+253,209,55,Restart,Deck,Text,Mark.Replay);
            ui.Primary("亲自上阵",x+442,y+253,314,55,TryLesson,Mark.Play);
        }
    }
}
