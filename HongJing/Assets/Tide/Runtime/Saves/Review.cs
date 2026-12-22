using System;
using System.Threading.Tasks;
using TMPro;
using Tide.Sim;
using UnityEngine;
using static Tide.Client.Palette;
namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Key frames describe visibility, not a resumable World. Re-run the recorded
        // orders from tick zero off the main thread and publish the completed cursor once.
        sealed class ReviewJob
        {
            public volatile bool cancelled,done;
            public volatile int tick;
            public readonly int end;
            public ReplayPlayer result;
            public ReviewJob(ReplayData data,int goal)
            {
                end=goal;
                Task.Run(()=>{
                    try
                    {
                        var reader=new ReplayPlayer(data);
                        while(reader.World.Tick<goal&&!cancelled)
                        {
                            if(!reader.Step())break;
                            tick=reader.World.Tick;
                        }
                        if(!cancelled&&reader.World.Tick==goal&&(!reader.Finished||reader.Verified))result=reader;
                    }
                    catch(Exception){result=null;}
                    finally{done=true;}
                });
            }
        }
        ReviewJob review;
        bool still,fromHub;
        int dragTick=-1,timeSlot=-1;
        TextMeshProUGUI progressLabel;
        RectTransform timelineFill,timelinePoint;
        void ClearReview()
        {
            if(review!=null)review.cancelled=true;
            review=null;still=fromHub=false;dragTick=timeSlot=-1;
            timelineFill=timelinePoint=null;progressLabel=null;
        }
        void LeaveReview()
        {
            if(Demonstrating){OpenCampaign(Game.View.story.id);return;}
            bool online=fromHub;
            Port();
            if(!online)return;
            if(link.Player==null)NetLogin();
            else if(link.Room!=null)NetHome();
            else {NetShow(HubTab.Record);NetSend("history");}
        }
        bool ReviewPaused=>Game?.Player!=null&&(still||review!=null||dragTick>=0);
        void PlayPause()
        {
            if(review!=null)
            {
                review.cancelled=true;review=null;
                Note("已取消定位，保留原播放位置");
            }
            else still=!still;
            dragTick=-1;
            Game.Paused=ReviewPaused||ScreenPage!=Page.Board;
            dirty=true;
        }
        void ChangeRate()
        {
            Game.Speed=Game.Speed>=8?1:Game.Speed*2;
            dirty=true;
        }
        void Relative(int seconds)
        {
            if(Game.Player==null||review!=null)return;
            Jump(Mathf.Clamp(Game.View.tick+seconds*World.Hz,0,Game.Record.tick));
        }
        void Jump(int goal)
        {
            if(review!=null||Game.Player==null||ScreenPage!=Page.Board)return;
            dragTick=-1;
            if(goal==Game.View.tick){Game.Paused=still;return;}
            Game.Paused=true;
            review=new ReviewJob(Game.Record,Mathf.Clamp(goal,0,Game.Record.tick));
            dirty=true;
        }
        void Locate(float p,bool released)
        {
            if(Game?.Player==null||review!=null)return;
            dragTick=p<0?-1:Mathf.RoundToInt(Game.Record.tick*p);
            if(released&&dragTick>=0)Jump(dragTick);
            else Game.Paused=ReviewPaused||ScreenPage!=Page.Board;
            timeSlot=-1;
        }
        void NextSeat()
        {
            if(Game.Player==null||review!=null)return;
            if(Demonstrating){FollowLesson(!followLesson);return;}
            int seat=Game.Perspective+1;
            if(seat>=Game.Options.seats.Length)seat=-1;
            ApplyCursor(Game.Player,seat);
            if(seat>=0)
            {
                Rig.Seek(new Vector2(Game.Map.spawnX[seat],Game.Map.spawnZ[seat]));
                Note("跟随视野   ·   "+Game.Me.name);
            }
            else Note("全图可见   ·   资源栏显示 1 号席位");
        }
        void ApplyCursor(ReplayPlayer cursor,int seat)
        {
            Game.RestoreReplay(cursor,seat);trackedTick=trackedOrder=-1;
            input.DisableUntilRelease();
            Command.Cancel(true);
            foreach(var g in Command.Groups)g.Clear();
            Fleet.ClearFrame();
            sound.Reset();
            Fleet.Accept(Game.View,Game.Self,Game.Duration);
            chart.Update(Game.View,Game.Self,Rig,Options.accessible,true);
            lastGathered=Game.Me.gathered;
            lastTick=Game.View.tick;
            lastNotice=0;timeSlot=-1;
            Game.Paused=ReviewPaused||ScreenPage!=Page.Board;
            ResetHud();
        }
        void ReviewFrame()
        {
            if(review==null||!review.done||ScreenPage!=Page.Board)return;
            var job=review;
            review=null;
            if(job.result==null)
            {
                Game.Paused=still;dirty=true;
                Note("记录未通过校验，已保留原位置",true);
                return;
            }
            ApplyCursor(job.result,Game.Perspective);
        }
        void RefreshBar()
        {
            if(!progressLabel||!timelineFill||!timelinePoint)return;
            int tick=review!=null?review.tick:dragTick>=0?dragTick:Game.View.tick;
            float fraction=(float)tick/Math.Max(1,Game.Record.tick);
            float span=fraction*296;
            timelineFill.sizeDelta=new Vector2(Mathf.Max(1,span),5);
            timelinePoint.anchoredPosition=new Vector2(18+span,144);
            if(timeSlot==tick/World.Hz)return;
            timeSlot=tick/World.Hz;
            progressLabel.text=review!=null?"定位中    "+TimeLabel(tick)+"  /  "+TimeLabel(review.end):
                (dragTick>=0?"预览    ":still?"已暂停    ":"播放    ")+TimeLabel(tick)+"  /  "+TimeLabel(Game.Record.tick);
        }
        void ReviewControls()
        {
            bool busy=review!=null;
            timeSlot=-1;
            if(Desktop)Plate(0,-201,344,201,Mint);
            else ui.Panel(0,-201,344,201,Fade(Navy,.968f),true,"ReplayControls");
            progressLabel=ui.Mid("",12,-198,320,33,16,Text,true);
            ui.Fill(24,-138,296,5,Steel);
            timelineFill=ui.Fill(24,-138,2,5,Mint).rectTransform;
            timelinePoint=ui.Fill(18,-144,12,17,Amber).rectTransform;
            if(!busy)
            {
                var seek=ui.Fill(24,-158,296,45,Clear,true,"ReplayCursor").gameObject.AddComponent<ReplayCursor>();
                seek.ui=ui;seek.Preview=Locate;
                seek.Area=new Rect(DeckX+24*DeckScale,H-18-158*DeckScale,296*DeckScale,45*DeckScale);
            }
            ui.Button("−10 秒",10,-108,86,45,busy?null:()=>Relative(-10),Deck,Text,Mark.Previous,15);
            ui.Button(busy?"取消定位":still?"播放":"暂停",101,-108,137,45,PlayPause,Mint,Ink,
                busy?Mark.Cross:still?Mark.Play:Mark.Pause,16,true);
            ui.Button("+10 秒",243,-108,91,45,busy?null:()=>Relative(10),Deck,Text,Mark.Next,15);
            ui.Button(Game.Speed+" ×",10,-57,69,47,ChangeRate,Deck,Text,Mark.Thrust,16,true);
            if(Demonstrating)ui.Button("亲自上阵",84,-57,119,47,busy?null:TryLesson,Navy,Mint,Mark.Play,15);
            else ui.Button(Game.Reveal?"全图视野":(Game.Self+1)+" 号视野",84,-57,119,47,
                busy?null:NextSeat,Navy,Mint,Mark.Eye,15);
            ui.Button(Demonstrating?"返回选关":fromHub?"返回战绩":"结束观看",208,-57,126,47,LeaveReview,Deck,Text,Mark.Exit,15);
            RefreshBar();
        }
    }
}
