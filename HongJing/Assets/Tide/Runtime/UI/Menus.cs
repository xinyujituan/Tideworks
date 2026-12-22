using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Tide.Sim;
using TMPro;
using static Tide.Client.Palette;
namespace Tide.Client
{
    public sealed partial class TideGame
    {
        int mapIndex=5,side,level=1,style,mode,credits=1400,victory=1;
        int benchIndex=2,benchScene;
        bool showBench,benchFog,benchControl;
        int replayPage,compendiumPage;
        static readonly string[] Modes={"单挑  1 v 1","双人组队  2 v 2","三人组队  3 v 3","四人组队  4 v 4","自由混战"};
        static readonly string[] LevelNames={"玩家","简单","普通","困难"};
        static readonly string[] StyleNames={"自适应","发展","推进","控制"};
        static readonly string[] BenchNames={"中心混战","分散采集","八席 AI","大范围行军"};
        static readonly int[] BenchCounts={250,500,1000,2000};
        string Objective=>Game.View.story.id!=0?Game.View.story.Goal.title:Game.View.victory==0?"摧毁敌方指挥核心":Game.View.victory==TideLine.Mode?"连通信标，争夺 300 分":"清除敌方全部建筑";

        void MenuKey()
        {
            var keyboard=Keyboard.current;
            if(keyboard==null)return;
            if(picker){if(keyboard.escapeKey.wasPressedThisFrame)ClosePicker();return;}
            if(WaitingForKey(keyboard))return;
            if(keyboard.escapeKey.wasPressedThisFrame)
            {
                switch(ScreenPage)
                {
                    case Page.Pause:Open(Page.Board);break;
                    case Page.Confirm:confirmNo();break;
                    case Page.Settings:case Page.FieldGuide:Open(Session?Page.Pause:Page.Port);break;
                    case Page.Story:case Page.Skirmish:case Page.Logbook:case Page.Saves:Port();break;
                    case Page.Country:CancelCountry();break;
                    case Page.Council:CouncilBack();break;
                    case Page.Login:case Page.Lobby:case Page.Profile:case Page.Room:case Page.Load:NetworkBack();break;
                }
            }
            else if(ScreenPage==Page.Port&&keyboard.enterKey.wasPressedThisFrame)LaunchCouncil(true);
        }
        void MissionButton(string name,int scene,Action start,float x,float y,Color tint)
        {
            var button=ui.Button("",x,y,278,75,start,C(0x152b3a,.995f));
            button.name="Btn·"+name;
            var previous=ui.In((RectTransform)button.transform);
            CommandArt.Scene(ui,scene,3,3,135,69);
            ui.Fill(138,3,2,69,tint);
            ui.Mid(name,140,0,138,75,18,Text,true);
            ui.In(previous);
        }
        void PortMenu()
        {
            ui.Harbor(.06f);
            if(platformPass!=null)PlatformBadge();
            float x=Mathf.Max(65,W*.085f), y=H*.5f-300;
            Starport.Titles.Logo(ui,x-4,y+17,375);
            ui.Fill(x,y+138,52,3,Amber);
            var sub=ui.Label("T I D E W O R K S",x+66,y+126,310,27,15,Amber,TextAlignmentOptions.MidlineLeft,true);
            sub.characterSpacing=3;
            y+=192;
            ui.Primary("快速开战",x,y,302,62,()=>LaunchCouncil(true),Mark.Play).name="Btn·快速开战";
            ui.Button("遭遇战设置",x,y+74,302,56,()=>{showBench=false;Open(Page.Skirmish);},Fade(Deck,.94f),Text,Mark.Map).name="Btn·遭遇战设置";
            ReadCampaign();
            string storyLabel=campaign.cleared==0?"剧情战役":campaign.cleared==Campaign.Count?"剧情战役    /    老兵":
                "剧情战役    /    "+campaign.cleared+" · "+Campaign.Count;
            ui.Button(storyLabel,x,y+140,302,56,()=>OpenCampaign(),Fade(Deck,.97f),Amber,Mark.Book,19,true).name="Btn·剧情战役";
            NetworkPort(x,y+206,302);
            float right=W-314,missions=H-527;
            MissionButton("街区突围",0,DistrictStart,right,missions,Amber);
            MissionButton("雪镇突击",1,ColumnStart,right,missions+83,Mint);
            MissionButton("盐港反击",2,HarborStart,right,missions+166,Amber);
            MissionButton("空中突袭",3,AirRaidStart,right,missions+249,Mint);
            ui.Button("继续作战",right,H-188,278,55,()=>{savePage=0;Open(Page.Saves);},Fade(Navy,.96f),Mint,Mark.Replay,18,true);
            ui.Button("战术演练",right,H-124,278,53,()=>{showBench=true;Open(Page.Skirmish);},Fade(Ink,.89f),Text,Mark.Aim,17);
            ui.Button("作战手册",x,y+272,145,48,()=>Open(Page.FieldGuide),Fade(Ink,.79f),Text,Mark.Book,16);
            ui.Button("本地回放",x+155,y+272,147,48,()=>Open(Page.Logbook),Fade(Ink,.79f),Text,Mark.Replay,16);
            ui.Button("设置",x,y+332,145,48,()=>Open(Page.Settings),Fade(Ink,.79f),Text,Mark.Settings,16);
            ui.Button("退出",x+155,y+332,147,48,()=>Ask("确认退出潮界工事？",Quit),Fade(Ink,.79f),Text,Mark.Exit,16);
            ui.Label("v"+Application.version,x,H-53,330,27,15,Muted);
            string platform=Application.platform==RuntimePlatform.Android?"Android":
                Application.platform==RuntimePlatform.IPhonePlayer?"iOS / iPadOS":"Windows";
            ui.Label((platformPass==null||platformPass.Local?"离线练习":"已登录")+"    /    "+platform,W-337,H-54,301,27,15,Text,TextAlignmentOptions.MidlineRight);
        }
        void Quit()
        {
            #if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying=false;
            #else
            Application.Quit();
            #endif
        }
        Vector2 Sheet(string title,string note,float width,float height,Action back)
        {
            if(Session)ui.Shade(.59f);else ui.Harbor(.68f);
            var o=new Vector2((W-width)/2,(H-height)/2);
            ui.Panel(o.x,o.y,width,height,Fade(Navy,.977f));
            ui.Fill(o.x,o.y,67,4,Amber);
            ui.Label(title,o.x+29,o.y+18,width*.5f,53,31,Text,TextAlignmentOptions.MidlineLeft,true);
            ui.Label(note,o.x+width*.47f,o.y+23,width*.53f-99,46,15,Muted,TextAlignmentOptions.MidlineRight);
            ui.Fill(o.x+28,o.y+83,width-56,1,Steel);
            if(back!=null)ui.Button("",o.x+width-68,o.y+21,43,43,back,Deck,Muted,Mark.Cross);
            return o;
        }
        void BriefingLabel(string caption,float x,float y,float width)
        {
            ui.Label(caption,x,y,width-8,49,18,Muted);
        }
        void MapThumb(int id,float x,float y,float size)
        {
            // Reuse the authored survey texture without creating a world for each row.
            var chart=(uint)id<MapData.Names.Length?Resources.Load<Texture2D>("Tide/Survey"+id):null;
            if(chart)ui.Picture(chart,x,y,size,size).name="SurveyThumb";
            else CommandArt.Icon(ui.Pane,19,x,y,size);
        }
        void ValueButton(Func<string> read,float x,float y,float w,float h,Action change)
        {
            UnityEngine.UI.Button button=null;
            button=ui.Button(read(),x,y,w,h,()=>{
                change();
                if(!button||!button.gameObject.activeInHierarchy)return;
                var value=read();
                button.GetComponentInChildren<TextMeshProUGUI>().text=value;
                button.name="Btn·"+value;
            },Deck,Text,null,17);
            ui.Icon(Mark.Arrow,x+w-30,y+(h-19)/2,19,Muted);
        }
        void Row(string caption,string value,float x,float y,float w,Action change)
        {
            BriefingLabel(caption,x,y,w*.33f);
            ui.Button(value,x+w*.33f,y,w*.67f,49,change,Deck,Text,null,17);
            ui.Icon(Mark.Arrow,x+w-31,y+15,19,Muted);
        }
        void Skirmish()
        {
            var v=Sheet(showBench?"战术演练":"离线遭遇战",showBench?"大规模演练   /   八席":"6 张大图  ·  2 张小图  ·  不计入线上战绩",1040,660,Port);
            float x=v.x+32,y=v.y+112;
            int m=showBench?5:mapIndex;
            var map=MapData.Create(m);
            Survey(map,x+3,y+3,401,showBench?0:mode==4?map.capacity:(mode+1)*2,mode==4);
            ui.Label(map.name,x,y+419,233,43,25,Text,TextAlignmentOptions.MidlineLeft,true);
            int assigned=mode==4?map.capacity:(mode+1)*2;
            string occupancy=showBench||assigned==map.capacity?map.capacity+" 席":"本局 "+assigned+" / 最多 "+map.capacity;
            ui.Label(map.width+" × "+map.height+"   ·   "+occupancy,x+165,y+419,242,43,16,Muted,TextAlignmentOptions.MidlineRight);
            ui.Wrap(!showBench&&victory==TideLine.Mode?"接通泵站，争夺三个信标。先积满 "+TideLine.Goal+" 分或摧毁敌方核心获胜。":Passage(map.id),x,y+470,413,55,16,Mint);
            x+=451;
            Action refresh=()=>Open(Page.Skirmish);
            if(showBench)
            {
                int count=BenchCounts[benchIndex];
                Row("规模",count+" 单位  +  "+count/5+" 建筑",x,y,524,()=>{benchIndex=(benchIndex+1)%4;refresh();});
                Row("场景",BenchNames[benchScene],x,y+65,524,()=>{benchScene=(benchScene+1)%4;refresh();});
                Row("范围",benchFog?"首席迷雾":"全图可见",x,y+130,524,()=>{benchFog=!benchFog;refresh();});
                Row("操作",benchControl?"接管 1 号席位":"自动观测",x,y+195,524,()=>{benchControl=!benchControl;refresh();});
                ui.Wrap("本机每秒模拟 20 步。损失后会额外补员。左上显示全场存活和同屏数量。"+
                    (benchControl?"接管后可以调兵、建造、编队。操作会影响复测结果。":"可以移动镜头、改变速度和缩放观察。"),x,y+264,488,159,18,Muted);
                ui.Primary("开始演练",x,y+448,524,59,()=>StartBenchmark(count,benchScene,!benchFog,benchControl),Mark.Play);
                return;
            }
            void Maps()=>ChooseMap(mapIndex,j=>{
                if(mapIndex==j)return;
                mapIndex=j;
                if(mode<4&&2*(mode+1)>MapData.Capacities[j])mode=0;
                CheckLineSetup();refresh();
            });
            MapTarget(x-448,y+3,401,Maps);
            BriefingLabel("战场地图",x,y+6,172);
            ui.Button("选择地图",x+173,y+6,351,49,Maps,Steel,Mint,null,18,true);
            ui.Icon(Mark.Arrow,x+493,y+21,19,Mint);
            ui.Fill(x,y+82,524,1,Steel);
            ui.Button("潮线争夺",x+399,y+381,125,49,OpenLineSetup,victory==TideLine.Mode?Amber:Steel,
                victory==TideLine.Mode?Ink:Text,Mark.Relay,16,true);
            Row("对阵方式",Modes[mode],x,y+111,524,()=>{
                mode=(mode+1)%Modes.Length;
                if(mode!=4 && (mode+1)*2>MapData.Capacities[mapIndex])mapIndex=mode==1?2:4;
                CheckLineSetup();
                refresh();
            });
            BriefingLabel("出战国家",x,y+165,172);
            CountryButton(side,x+173,y+165,351,49,()=>PickSeatNation(0),"");
            ui.Label(Nations.Ability(side),x+340,y+165,149,49,15,Mint,TextAlignmentOptions.MidlineRight);
            void Rule(string caption,Func<string> read,int offset,Action change)
            {
                BriefingLabel(caption,x,y+offset,172);
                ValueButton(read,x+173,y+offset,351,49,change);
            }
            Rule("电脑难度",()=>LevelNames[level],219,()=>level=level%3+1);
            Rule("电脑风格",()=>StyleNames[style],273,()=>style=(style+1)%4);
            Rule("初始潮晶",()=>credits.ToString(),327,()=>credits=credits==1400?2500:credits==2500?5000:credits==5000?800:1400);
            BriefingLabel("胜利目标",x,y+381,172);
            ValueButton(()=>VictoryName(victory),x+173,y+381,220,49,()=>{
                int target=(victory+1)%3;
                if(target==TideLine.Mode&&!CanLine())
                {
                    OpenLineSetup();
                    return;
                }
                victory=target;refresh();
            });
            ui.Primary("部署与结盟",x,y+448,524,59,()=>LaunchCouncil(false),Mark.Flag);
        }
        static string VictoryName(int key)=>key switch {
            0=>"摧毁指挥核心",1=>"清除全部建筑",TideLine.Mode=>"潮线争夺",_=>"未知规则"};
        static string LineScore(int[] scores,int teamA,int teamB)
        {
            if(scores==null||(uint)teamA>=scores.Length||(uint)teamB>=scores.Length||teamA==teamB)return "等待计分";
            return scores[teamA]+" 比 "+scores[teamB];
        }
        bool CanLine()=>mode!=4&&TideLine.Supports(mapIndex,2*(mode+1));
        void CheckLineSetup()
        {
            if(victory!=TideLine.Mode||CanLine())return;
            victory=1;
            Note("当前地图或队伍不支持潮线争夺，已切至清除全部建筑");
        }
        void OpenLineSetup()
        {
            if(victory==TideLine.Mode){victory=1;Open(Page.Skirmish);return;}
            if(!CanLine())
            {
                Ask("潮线争夺支持 1 对 1、2 对 2、4 对 4。切换至雪汀镇单挑并启用此规则？",()=>{
                    mapIndex=SnowTown.Id;mode=0;victory=TideLine.Mode;Open(Page.Skirmish);
                });
                return;
            }
            victory=TideLine.Mode;Open(Page.Skirmish);
        }
        void PauseMenu()
        {
            var v=Sheet(Game.Network?"对局菜单":"已暂停",StoryBoard?StoryCaption(Game.View.story.id):Game.Network?"联机仍在进行":"本地时间已停止",StoryBoard?1026:526,505,()=>Open(Page.Board));
            if(StoryBoard)MissionJournal(v.x+524,v.y+105);
            float x=v.x+32,y=v.y+105;
            ui.Primary("继续对局",x,y,462,58,()=>Open(Page.Board),Mark.Play);
            ui.Button("设置",x,y+70,462,55,()=>Open(Page.Settings),icon:Mark.Settings);
            ui.Button("作战手册",x,y+136,462,55,()=>Open(Page.FieldGuide),icon:Mark.Book);
            if(!Game.Network)
            {
                ui.Button("重新开始",x,y+202,Resumable?225:462,55,()=>Ask("重开后将放弃当前进度，确认重开？",Restart),icon:Mark.Replay);
                if(Resumable)
                {
                    ui.Button("保存进度",x+237,y+202,225,55,SaveHere,Deck,Mint,Mark.Anchor);
                    ui.Button("保存并返回主菜单",x,y+315,462,53,SaveAndLeave,Deck,Text,Mark.Home);
                }
                else if(Game.Player!=null)ui.Button(Demonstrating?"返回选关":fromHub?"返回战绩":"结束观看",x,y+315,462,53,LeaveReview,Ink,Muted,Mark.Exit);
                else ui.Button("返回主菜单",x,y+315,462,53,()=>Ask("将离开当前对局，确认返回主菜单？",Port),Ink,Muted,Mark.Exit);
            }
            if(!Game.Spectating&&!Game.Benchmark)
                ui.Button(LiveStory?"中止任务":"投降",x,y+(Game.Network?219:264),462,45,()=>Ask(LiveStory?"中止本次行动？已获勋章和解锁的关卡会保留。":"确认投降？队友仍可继续作战。",()=>{
                    Open(Page.Board);Command.Submit(new Cmd{op=Op.Surrender});
                }),Ink,Danger,Mark.Flag);
        }
        void Ask(string title,Action yes)
        {
            var prev=ScreenPage;question=title;confirmYes=yes;confirmNo=()=>Open(prev);Open(Page.Confirm);
        }
        void ConfirmScreen()
        {
            var v=Sheet("确认操作","",565,262,confirmNo);
            ui.Wrap(question,v.x+30,v.y+106,506,67,19,Text);
            ui.Button("取消",v.x+29,v.y+181,243,52,confirmNo);
            ui.Primary("确认",v.x+289,v.y+181,246,52,confirmYes);
        }
    }
}
