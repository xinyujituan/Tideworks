using System;
using TMPro;
using Tide.Sim;
using UnityEngine;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        static string MedalGoal(MissionPlan p)=>p.medalLosses==0?"零损失通关":"总损失不超过 "+p.medalLosses;
        string ServiceRecord()
        {
            int count=0,done=0;
            for(int i=1;i<=Campaign.Count;i++)
            {
                if(Medal(i))count++;
                if(Challenge(i))done++;
            }
            return Campaign.Rank(campaign.cleared)+"   /   "+campaign.cleared+"/"+Campaign.Count+"   /   勋章 "+count+"   /   挑战 "+done;
        }

        void StoryMenu()
        {
            ReadCampaign();
            var p=Campaign.Get(Mathf.Clamp(storyChoice,1,Campaign.Count));
            var o=Sheet("剧情战役   /   "+Campaign.Name,ServiceRecord(),1086,690,Port);
            float x=o.x+29,y=o.y+99;
            for(int i=0;i<Campaign.Count/Campaign.PerChapter;i++)
            {
                int first=i*Campaign.PerChapter+1;
                bool selected=p.Chapter==i;
                int focus=Mathf.Clamp(UnlockedMission,first,first+Campaign.PerChapter-1);
                ui.Button(Campaign.Chapter(i),x+259*i,y,251,49,()=>OpenCampaign(focus),
                    selected?Steel:Deck,selected?White:Muted,null,17,true);
                if(selected)ui.Fill(x+259*i,y+46,251,3,Amber);
            }
            x=o.x+29;y=o.y+165;
            for(int row=0;row<Campaign.PerChapter;row++)
            {
                int id=p.Chapter*Campaign.PerChapter+row+1;
                var q=Campaign.Get(id);
                bool selected=id==p.id,done=id<=campaign.cleared,locked=id>UnlockedMission;
                float top=y+row*85;
                var button=ui.Button("",x,top,372,78,()=>OpenCampaign(id),selected?Steel:Deck);
                button.name="Btn·任务"+id;
                var prior=ui.In((RectTransform)button.transform);
                if(selected)ui.Fill(0,0,4,78,Amber);
                ui.Mid(id.ToString("00"),8,0,61,78,24,locked?Muted:selected?Amber:Text,true);
                ui.Fill(69,15,1,48,Fade(Muted,.4f));
                ui.Label(q.title,86,5,225,38,20,locked?Muted:White,TextAlignmentOptions.MidlineLeft,true);
                ui.Label((q.squad?"限兵行动":"基地作战")+"    /    "+MapData.Names[q.map],86,40,237,29,15,Muted);
                if(Challenge(id))ui.Icon(Mark.Scope,291,27,23,Mint);
                ui.Icon(locked?Mark.Lock:Medal(id)?Mark.Flag:done?Mark.Check:Mark.Next,324,25,27,
                    locked?Muted:Medal(id)?Amber:Mint);
                ui.In(prior);
            }
            ui.Button("基础操作练习",x,o.y+606,181,54,()=>Quick(true),Deck,Mint,Mark.Book,17);
            ui.Button("返回主菜单",x+191,o.y+606,181,54,Port,Deck,Text,Mark.Home,17);

            float panel=x+388;
            ui.Fill(panel,y,640,418,Fade(Ink,.7f));
            x=panel+21;
            MapThumb(p.map,x,y+18,99);
            ui.Label(StoryCaption(p.id),x+119,y+15,474,46,26,White,TextAlignmentOptions.MidlineLeft,true);
            Flag(p.country,x+120,y+69,44,29);
            ui.Label(CountryName(p.country,true)+"    /    "+(p.squad?"限兵，不能建造或补兵":p.credits+" 潮晶，允许建设")+
                "    /    40 分钟",x+175,y+64,421,39,16,Mint);
            var entry=p.id<=UnlockedMission?RecentMission(p.id):null;
            bool lockedMission=p.id>UnlockedMission;
            ui.Wrap(lockedMission?"完成上一关后解锁本次行动。":p.opening,x,y+133,599,77,17,Text);
            ui.Fill(x,y+213,597,1,Steel);
            for(int i=0;i<p.goals.Length;i++)
            {
                float row=y+218+25*i;
                ui.Icon(Mark.Dot,x+2,row+5,15,i==0?Amber:Muted);
                ui.Label(p.goals[i].title,x+26,row,565,25,16,i==0?Amber:Text);
            }
            ui.Icon(Mark.Scope,x,y+349,21,Challenge(p.id)?Mint:Muted);
            ui.Label((Challenge(p.id)?"挑战达成    ":"可选挑战    ")+CampaignChallenge.Description(p.id),x+28,y+343,566,32,15,Challenge(p.id)?Mint:Text);
            ui.Icon(Mark.Flag,x,y+380,21,Medal(p.id)?Amber:Muted);
            ui.Label((Medal(p.id)?"已获勋章    ":"勋章条件    ")+MedalGoal(p),x+28,y+373,360,34,15,Medal(p.id)?Amber:Muted);
            if(campaign.best[p.id-1]>0)
                ui.Label("最佳  "+TimeLabel(campaign.best[p.id-1]),x+389,y+373,206,34,15,Mint,TextAlignmentOptions.MidlineRight);

            if(lockedMission)ui.Button("通过第 "+(p.id-1)+" 关后开放",panel,o.y+606,640,54,null);
            else
            {
                Action start=()=>Begin(new Battle(Campaign.Setup(p.id)));
                if(entry!=null)
                {
                    ui.Button("从头开始",panel,o.y+606,150,54,start,Deck,Text,Mark.Replay,17);
                    ui.Button("通关示范",panel+160,o.y+606,154,54,()=>WatchLesson(p.id),Deck,Mint,Mark.Eye,17);
                    ui.Primary("继续第 "+p.id+" 关    /    "+TimeLabel(entry.header.tick),panel+324,o.y+606,316,54,()=>BeginLoad(entry),Mark.Play);
                }
                else
                {
                    ui.Button("通关示范",panel,o.y+606,205,54,()=>WatchLesson(p.id),Deck,Mint,Mark.Eye,17);
                    ui.Primary(p.id<=campaign.cleared?"再次出击":"开始第 "+p.id+" 关",panel+216,o.y+606,424,54,start,Mark.Play);
                }
            }
        }

        void MissionJournal(float x,float y)
        {
            var m=Game.View.story;
            var p=Campaign.Get(m.id);
            ui.Fill(x-14,y,1,368,Steel);
            ui.Label(Campaign.Chapter(p.Chapter)+"    /    行动日志",x+10,y,237,34,17,Amber,TextAlignmentOptions.MidlineLeft,true);
            int lost=Game.Me.losses;
            ui.Label("勋章    /    损失 "+lost+"    上限 "+p.medalLosses,x+250,y,208,34,16,
                lost<=p.medalLosses?Mint:Danger,TextAlignmentOptions.MidlineRight,true);
            string line=Transmission(m.id,m.stage);
            ui.Wrap(line.Length==0?p.opening:line,x+10,y+39,448,70,16,Text);
            for(int i=0;i<p.goals.Length;i++)
            {
                float top=y+104+i*26;
                var tint=i<m.stage?Mint:i==m.stage?Amber:Muted;
                ui.Icon(i<m.stage?Mark.Check:i==m.stage?Mark.Next:Mark.Dot,x+10,top+4,19,tint);
                string count=i==m.stage&&m.Goal.number>1?"    "+m.value+" / "+m.Goal.number:"";
                ui.Label(p.goals[i].title+count,x+39,top,421,26,16,tint);
            }
            ui.Icon(Mark.Scope,x+10,y+238,20,Amber);
            ui.Label("可选挑战    "+CampaignChallenge.Description(p.id),x+39,y+235,421,27,15,Amber);
            ui.Fill(x+10,y+266,448,1,Steel);
            ui.Wrap(m.Goal.hint,x+10,y+276,448,55,15,Text);
            ui.Button("返回战场并定位目标",x+10,y+336,448,42,()=>{Open(Page.Board);FocusMission();},Steel,Mint,Mark.Flag,16);
        }

        void MissionResult()
        {
            ReadCampaign();
            var s=Game.View;
            var m=s.story;
            var p=Campaign.Get(m.id);
            bool won=s.winner==Game.Me.team,medal=won&&Game.Me.losses<=p.medalLosses;
            bool finale=won&&p.id==Campaign.Count,challenge=CampaignChallenge.Earned(s);
            Color tint=won?Mint:Danger;
            var o=Sheet(finale?"战役完成   /   老兵":won?"任务完成":"行动失利",StoryCaption(p.id),952,609,null);
            float x=o.x+33,y=o.y+106;
            ui.Fill(x,y,887,116,Fade(Deck,.76f));
            ui.Fill(x,y,4,116,tint);
            ui.Label(won?"前线来电":"行动报告",x+20,y+5,330,34,18,tint,TextAlignmentOptions.MidlineLeft,true);
            ui.Wrap(won?p.ending:Campaign.Failure(m.reason),x+20,y+45,840,66,18,Text);
            y+=134;
            for(int i=0;i<p.goals.Length;i++)
            {
                bool ok=won||i<m.stage;
                Color ink=ok?Mint:i==m.stage?Danger:Muted;
                ui.Icon(ok?Mark.Check:i==m.stage?Mark.Cross:Mark.Dot,x,y+9+35*i,19,ink);
                ui.Label(p.goals[i].title,x+29,y+35*i,415,35,17,ink);
            }
            ui.Fill(x+450,y+4,1,164,Steel);
            ui.Label(ServiceRecord(),x+479,y,409,40,18,Amber,TextAlignmentOptions.MidlineLeft,true);
            ui.Label("用时 "+TimeLabel(s.tick)+"    /    击破 "+Game.Me.kills+"    /    损失 "+Game.Me.losses,x+479,y+43,410,38,17,Text);
            ui.Label((medal?"获得勋章    ":"勋章条件    ")+MedalGoal(p),x+479,y+84,410,39,16,medal?Amber:Muted);
            ui.Label((challenge?"挑战达成    ":"可选挑战    ")+CampaignChallenge.Description(m.id),x+479,y+125,410,39,15,challenge?Mint:Muted);
            ui.Fill(x,o.y+426,887,1,Steel);
            if(campaignDirty)
            {
                ui.Wrap("本机记录写入失败。请检查存储空间后重试。",x,o.y+452,633,57,17,Danger);
                ui.Button("重试保存",x+687,o.y+443,200,48,()=>{WriteCampaign();Open(Page.Result);},Deck,Amber);
            }
            else if(won)ui.Wrap(finale?"四章全部完成。重玩可补齐勋章和战术挑战，也可以前往遭遇战。":
                "下一关    /    "+Campaign.Get(p.id+1).title,x,o.y+450,883,62,17,Mint);
            else
            {
                ui.Wrap("重试建议    /    "+m.Goal.hint,x,o.y+443,660,66,16,Text);
                if(p.id<=UnlockedMission)
                    ui.Button("通关示范",x+686,o.y+449,201,51,()=>WatchLesson(p.id),Deck,Mint,Mark.Eye,17);
            }
            y=o.y+521;
            ui.Button("战役选关",x,y,188,55,()=>OpenCampaign(p.id),Deck,Text,Mark.Map);
            ui.Button("观看回放",x+199,y,188,55,()=>Begin(new Battle(Game.Simulation.Replay())),Deck,Text,Mark.Replay);
            bool retry=!won&&m.stage>0&&m.reason!=MissionFailure.Surrender;
            ui.Button(won||retry?"重玩本关":"返回主菜单",x+398,y,188,55,won||retry?Restart:Port,Deck,Text);
            if(retry)ui.Primary("重试第 "+(m.stage+1)+" 项目标",x+597,y,290,55,RetryObjective,Mark.Play);
            else if(!won)ui.Primary("重新部署",x+597,y,290,55,Restart,Mark.Play);
            else if(finale)ui.Primary("返回主菜单",x+597,y,290,55,Port,Mark.Home);
            else ui.Primary("下一关",x+597,y,290,55,()=>OpenCampaign(p.id+1),Mark.Next);
        }
    }
}
