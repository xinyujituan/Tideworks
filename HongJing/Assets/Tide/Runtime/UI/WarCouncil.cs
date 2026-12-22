using System;
using TMPro;
using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Only this staging page edits the lineup. The world receives fresh
        // seats, not these arrays. Continued games read their original seats.
        static readonly string[] SeatNames={"指挥官","灰鲸","云雀","灯影","风鸥","蓝礁","岩燕","海鹰"};
        readonly int[] draftTeam=new int[8],draftNation=new int[8],draftAI=new int[8];
        int draftMap=-1,draftMode=-1,draftLevel=-1,quickMap=SnowTown.Id;
        enum Brief { Custom, Quick, Winter, Harbor, District }
        Brief briefing;
        bool assaultBrief;
        int SeatCount=>briefing!=Brief.Custom?2:mode==4?MapData.Capacities[mapIndex]:2*(mode+1);

        void PrepareSeats(bool reset=false)
        {
            int n=SeatCount;
            bool custom=briefing==Brief.Custom;
            int nextLevel=custom?level:briefing==Brief.Quick?1:2;
            int marker=custom?mode:-1-(int)briefing;
            if(reset||draftMap!=mapIndex||draftMode!=marker)
            {
                for(int i=0;i<n;i++)
                {
                    draftNation[i]=(side+i)%Nations.Count;
                    draftTeam[i]=custom&&mode==4?i:i/(n/2);
                    draftAI[i]=i==0?0:nextLevel;
                }
                draftMap=mapIndex;draftMode=marker;
            }
            if(nextLevel!=draftLevel)
            {
                for(int i=1;i<n;i++)draftAI[i]=nextLevel;
                draftLevel=nextLevel;
            }
            draftNation[0]=side;
        }

        void LaunchCouncil(bool quick)=>OpenBrief(quick?Brief.Quick:Brief.Custom);
        void OpenBrief(Brief scenario,bool raid=false)
        {
            if(Session)return;
            briefing=scenario;quickMap=SnowTown.Id;assaultBrief=raid && scenario==Brief.District;
            // Only the explicit air-raid shortcut supplies a preset. The ordinary
            // district menu and the player's online faction are independent.
            if(assaultBrief)side=1;
            PrepareSeats(scenario!=Brief.Custom);
            if(assaultBrief)draftNation[1]=0;
            Open(Page.Council);
        }

        void CouncilBack()
        {
            if(briefing!=Brief.Custom)Port();else Open(Page.Skirmish);
        }

        MatchConfig DraftGame()
        {
            PrepareSeats();
            var cfg=briefing switch
            {
                Brief.Harbor=>HarborOpening.Config(side,draftNation[1]),
                Brief.District=>FrontierOpening.Config(side,draftNation[1],assaultBrief),
                Brief.Winter=>ColumnOpening.Config(side,draftNation[1]),
                Brief.Quick=>new MatchConfig{map=quickMap,credits=1400,victory=1,seed=42},
                _=>new MatchConfig{map=mapIndex,credits=credits,victory=victory,seed=Environment.TickCount&0x7fffffff}
            };
            cfg.seats=new Seat[SeatCount];
            for(int i=0;i<cfg.seats.Length;i++)
                cfg.seats[i]=new Seat{name=SeatNames[i],team=draftTeam[i],faction=draftNation[i],ai=draftAI[i],
                    style=briefing==Brief.Custom?style:briefing==Brief.District?3:briefing==Brief.Harbor?2:1};
            return cfg;
        }

        void PlaySetup()
        {
            if(ScreenPage!=Page.Council||Session)return;
            var cfg=DraftGame();
            var error=cfg.Validate();
            if(!string.IsNullOrEmpty(error)){Note(error,true);return;}
            if(briefing==Brief.Harbor||briefing==Brief.Winter||briefing==Brief.District)
                StartOpening(briefing==Brief.Winter,cfg.seats[0].faction,cfg.seats[1].faction,cfg.seats[1].ai,briefing==Brief.District,assaultBrief);
            else Begin(new Battle(cfg));
        }

        void PickSeatNation(int slot)
        {
            var page=ScreenPage;
            PickCountry(slot==0?side:draftNation[slot],slot==0?"选择出战国家":SeatNames[slot]+"的国家",id=>{
                if(slot==0)side=id;
                draftNation[slot]=id;
                Open(page);
            });
        }

        static int VacantTeam(int[] teams,int n)
        {
            int used=0;
            for(int i=0;i<n;i++)used|=1<<teams[i];
            for(int i=0;i<8;i++)if((used&(1<<i))==0)return i;
            return -1;
        }

        // Country, specialty and trade-off use one card on both setup paths.
        void AbilityStrip(int nation,float x,float y,float width,bool details,bool opponent=false)
        {
            if((uint)nation>=NationalArt.Length)return;
            Color accent=opponent?(Options.accessible?Amber:Danger):Mint;
            float h=details?114:84;
            ui.Fill(x,y,width,h,Color.Lerp(Ink,accent,.07f));
            ui.Fill(x,y,3,h,accent);
            CommandArt.Icon(ui.Pane,NationalArt[nation],x+12,y+(h-70)/2,70);
            string title=(opponent?"对手   /   ":"")+Catalog.Factions[nation]+"   /   "+Nations.Ability(nation);
            ui.Label(title,x+95,y+5,width-105,36,19,accent,TextAlignmentOptions.MidlineLeft,true);
            ui.Label(Nations.Strength(nation),x+95,y+41,width-105,32,17,Text);
            if(details)ui.Label(opponent?"应对    "+Nations.Counter(nation):"代价    "+Nations.Weakness(nation),
                x+95,y+74,width-105,32,16,Muted);
        }

        void WarCouncil()
        {
            var cfg=DraftGame();
            int n=cfg.seats.Length;
            var map=MapData.Create(cfg.map);
            string mission=briefing switch{Brief.District=>assaultBrief?"空中突袭":"街区突围",Brief.Harbor=>"盐港反击",Brief.Winter=>"雪镇突击",Brief.Quick=>"快速单挑",_=>""};
            var v=Sheet("战前部署",briefing!=Brief.Custom?mission+"    /    可更换双方国家":"选择国家与同盟    /    开战后锁定",1080,708,CouncilBack);
            float x=v.x+29,y=v.y+104;
            Survey(map,x+3,y+3,336,n,briefing==Brief.Custom&&mode==4,draftTeam);
            ui.Label(map.name,x,y+353,182,36,23,Text,TextAlignmentOptions.MidlineLeft,true);
            ui.Label(n+" 席  ·  初始 "+cfg.credits+" 晶",x+153,y+355,189,34,16,Muted,TextAlignmentOptions.MidlineRight);
            ui.Label(VictoryName(cfg.victory),x,y+395,192,33,18,Mint);
            if(briefing is Brief.Quick or Brief.Custom)
            {
                void Maps()=>ChooseMap(cfg.map,id=>{
                    if(id==cfg.map)return;
                    if(briefing==Brief.Quick)quickMap=id;
                    else
                    {
                        mapIndex=id;
                        if(mode<4&&2*(mode+1)>MapData.Capacities[id])mode=0;
                        if(SeatCount==n)draftMap=id;
                        CheckLineSetup();
                    }
                    Open(Page.Council);
                },goal:cfg.victory);
                MapTarget(x+3,y+3,336,Maps);
                ui.Button("选择地图",x+202,y+393,140,44,Maps,Steel,Mint,null,17,true);
            }
            ui.Label("常规作战    ·    禁用核武器",x,y+434,342,32,16,Muted);
            ui.Label(briefing==Brief.District?assaultBrief?"掩护前线机场，轰炸敌军车队":"接管装甲先头部队，运兵下车抢占路口":n==2?briefing==Brief.Harbor||briefing==Brief.Winter?"已采矿建厂，即将接管交战部队":"从指挥中心起步，自行采矿与建造":"盟友共享视野，共同结算胜负",x,y+473,344,32,16,Muted);
            x+=375;
            ui.Label("出生点与玩家",x+13,y,142,29,15,Muted);
            ui.Mid("出战国家",x+155,y,160,29,15,Muted);
            ui.Mid("同盟",x+328,y,92,29,15,Muted);
            ui.Mid("难度",x+427,y,96,29,15,Muted);
            ui.Mid("关系",x+531,y,112,29,15,Muted);
            for(int i=0;i<n;i++)
            {
                int j=i,t=draftTeam[j];
                bool mine=i==0,ally=t==draftTeam[0];
                float b=y+36+i*58;
                Color color=mine?Mint:ally?Ok:Options.accessible?Amber:Danger;
                ui.Fill(x,b,647,52,mine?C(0x183e46):Fade(Ink,.66f));
                ui.Fill(x,b,4,52,color);
                ui.Mid((i+1).ToString("00"),x+8,b,43,52,18,color,true);
                ui.Label(SeatNames[i],x+55,b,93,52,17,Text,TextAlignmentOptions.MidlineLeft,mine);
                CountryButton(draftNation[i],x+141,b+2,181,48,()=>PickSeatNation(j));
                ui.Button((t+1)+" 盟",x+329,b+2,91,48,n==2?null:()=>{
                    draftTeam[j]=(draftTeam[j]+1)%n;
                    Open(Page.Council);
                },Steel,Text,Mark.Flag,17,true).name="Btn·盟号"+j;
                if(mine)
                {
                    ui.Mid("玩家",x+427,b,96,52,16,Mint);
                }
                else
                {
                    int rank=draftAI[i];
                    var skill=ui.Button("",x+427,b+2,95,48,()=>{
                        draftAI[j]=draftAI[j]%3+1;Open(Page.Council);
                    },Deck);
                    skill.name="Btn·难度"+j;
                    var pane=ui.In(skill.GetComponent<RectTransform>());
                    Color ink=rank==1?Mint:rank==2?Amber:Danger;
                    for(int k=0;k<3;k++)
                        ui.Fill(12+k*8,26-k*7,5,9+k*7,k<rank?ink:Steel);
                    ui.Mid(LevelNames[rank],37,0,53,48,16,Text);
                    ui.In(pane);
                }
                if(mine)ui.Mid("我方",x+528,b,112,52,17,Mint,true);
                else if(n==2)ui.Mid(ally?"友军":"对手",x+528,b,112,52,17,color,true);
                else ui.Button(ally?"解除同盟":"与我结盟",x+528,b+2,115,48,()=>{
                    int target=ally?VacantTeam(draftTeam,n):draftTeam[0];
                    if(target>=0)draftTeam[j]=target;
                    Open(Page.Council);
                },ally?C(0x23504b):Deck,ally?Ok:Text,ally?Mark.RemoveSquad:Mark.AddSquad,16,true).name="Btn·结盟"+j;
            }
            if(n<=6)
            {
                float b=y+49+n*58;
                AbilityStrip(side,x,b,647,n<=4);
                if(n<=4)
                {
                    if(n==2&&briefing!=Brief.District)
                    {
                        b+=122;
                        AbilityStrip(draftNation[1],x,b,647,true,true);
                    }
                    ui.Label(n==2?"点双方国名可更换国家。点电脑难度调整强度。":"点国名查看装备与能力。点盟号分组，相同盟号并肩作战。",x+5,b+126,636,41,17,Mint);
                }
            }
            if(briefing==Brief.District)
            {
                float row=y+360;
                ui.Button("装甲突围",x,row,315,56,()=>{assaultBrief=false;Open(Page.Council);},
                    assaultBrief?Deck:Mint,assaultBrief?Text:Ink,Mark.Truck,18,true);
                ui.Button("空中突袭",x+325,row,322,56,()=>{assaultBrief=true;Open(Page.Council);},
                    assaultBrief?Mint:Deck,assaultBrief?Ink:Text,Mark.Wing,18,true);
                ui.Label(assaultBrief?AirOps.FlightTroops(side)?"2 队飞行兵扫射后回撤    ·    3 队直升机，4 队轰炸机":
                    "直升机 3 队，轰炸机 4 队    ·    美、法、韩有飞行兵":
                    "运兵车 2 队，改装车 3 队    ·    空中支援 4 队",x+6,row+67,638,39,17,Muted);
            }
            string error=cfg.Validate();
            ui.Fill(v.x+29,v.y+619,1022,1,Steel);
            ui.Button("恢复预设",v.x+29,v.y+633,169,54,()=>{assaultBrief=false;PrepareSeats(true);Open(Page.Council);},Deck,Text,Mark.Loop);
            ui.Label(error!=""?error:n==2?"双方各自为战，组队请在遭遇战设置中调整对阵方式":"相同盟号为盟友。点盟号调整，也可直接与电脑结盟。",v.x+213,v.y+633,558,54,16,error!=""?Danger:Muted);
            ui.Primary("开始对局",v.x+780,v.y+633,271,54,error==""?PlaySetup:null,Mark.Play);
        }
    }
}
