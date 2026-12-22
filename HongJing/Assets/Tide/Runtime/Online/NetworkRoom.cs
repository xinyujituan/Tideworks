using System;
using Tide.Net;
using Tide.Sim;
using TMPro;
using UnityEngine;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        readonly TextMeshProUGUI[] netProgress = new TextMeshProUGUI[8];
        readonly RectTransform[] netBars = new RectTransform[8];
        readonly TextMeshProUGUI[] netStages = new TextMeshProUGUI[4];
        readonly UnityEngine.UI.Image[] netStageBars = new UnityEngine.UI.Image[4];
        static readonly string[] OpeningStages = {"等待空位","连接对局","加载战场","开局倒计时"};
        static readonly string[] ReturnStages = {"查找原局","确认席位","同步战场","进入战场"};
        TextMeshProUGUI netLoadHint, netRetryLabel, netLoadCount;
        MapData netBriefing;
        readonly float[] netTrackWidth = new float[8];
        (string,string,int,string,bool,int) netLoadShape;
        string netLoadMatch;
        double netLoadSince;
        float netLoadUpdate;
        int netLoadLocal;
        bool NetCanRetry => !link.RulesBlocked && (link.AddressBlocked || link.Recovering || link.LobbyDelayed);
        int NetInitialCredits => link.Policy.defaultCredits>=300 && link.Policy.defaultCredits<=10000
            ? link.Policy.defaultCredits : 1200;
        string NetCreditsCaption => netSettings.credits==link.Policy.defaultCredits
            ? "大厅默认 · "+netSettings.credits : netSettings.credits.ToString();

        // Only the immutable public map used by Survey. No player data, fog,
        // textures, scene objects or references to a running battle are cached.
        MapData NetBriefing(int id)
        {
            if (netBriefing==null || netBriefing.id!=id) netBriefing=MapData.Create(id);
            return netBriefing;
        }

        void NetBeginSettings(bool edit)
        {
            if (edit)
            {
                var r=link.Room;
                if (r == null || !link.Host || r.phase!="waiting" || r.quick) return;
                netSettings=new LobbyRequest {room=r.id,revision=r.revision,name=r.name,map=r.map,credits=r.credits,limit=r.limit,
                    victory=r.victory,timeLimit=r.timeLimit,takeover=r.takeover,hidden=r.hidden};
            }
            else
            {
                if (!NetNewGameMap(out int selected)) return;
                netSettings=new LobbyRequest {name=link.Player.name+"的房间",faction=netFaction,
                    map=selected,victory=netNewVictory,credits=NetInitialCredits};
            }
            NetShow(edit ? HubTab.Edit : HubTab.Create);
        }

        void NetConfigure()
        {
            bool edit=netTab==HubTab.Edit;
            var q=netSettings;
            Room frozen=edit ? link.Room : null;
            int cap=NetMaxSeats(q.map,q.victory,frozen);
            var o=Sheet(edit ? "修改房规" : "创建房间",edit?"变更将清除所有准备状态":"开局前确定国家与盟友    /    禁用核武器",1060,694,NetworkBack);
            float x=o.x+30,y=o.y+104;
            var map=NetBriefing(q.map);
            void Maps()=>ChooseMap(q.map,id=>{
                if(!NetCheckMap(id,q.victory,edit?link.Room:null)||q.map==id)return;
                q.map=id;
                q.limit=0;
                Redraw();
            },true,false,frozen,q.victory);
            Survey(map,x+24,y+3,316);
            MapTarget(x+24,y+3,316,Maps);
            ui.Label(map.name,x,y+328,210,38,23,Text,TextAlignmentOptions.MidlineLeft,true);
            ui.Label(map.width+" × "+map.height+"    /    最多 "+cap+" 席",x,y+365,215,30,16,Muted);
            ui.Button("选择地图",x+220,y+338,144,48,Maps,Steel,Mint,null,17,true);
            ui.Wrap(Passage(map.id),x,y+412,364,64,16,Muted);
            NetStatusLine(x,y+510,364);
            bool treaty=edit?frozen.freeAlliance:q.freeAlliance;
            bool locked=edit||q.victory==TideLine.Mode;
            x+=404;
            void Redraw(){Open(ScreenPage);}
            if(!edit)
            {
                NetField("title",q.name,"房间名",x,y,363,24,s=>q.name=s);
                ValueButton(()=>q.hidden?"私密房":"公开房",x+375,y,221,48,()=>q.hidden=!q.hidden);
                NetField("key",q.password,"房间密码，可留空",x,y+58,363,64,s=>q.password=s,true);
                CountryButton(q.faction,x+375,y+58,221,48,()=>PickCountry(q.faction,"选择出战国家",id=>{
                    q.faction=id;Open(Page.Lobby);
                }));
            }
            else
            {
                ui.Label(q.name,x,y,590,48,22,Text,TextAlignmentOptions.MidlineLeft,true);
                ui.Wrap("缩小阵容前请先清空超出上限的席位。保存后所有真人需要重新准备。",x,y+61,592,52,17,Muted);
            }
            ui.Fill(x,y+122,596,1,Steel);
            BriefingLabel("结盟方式",x,y+139,178);
            ui.Button("预设分队",x+186,y+139,201,48,locked?null:()=>{if(treaty){q.freeAlliance=false;Redraw();}},
                !treaty?Steel:Deck,!treaty?Mint:Text,null,17,true);
            ui.Button("自由结盟",x+395,y+139,201,48,locked?null:()=>{if(!treaty){q.freeAlliance=true;Redraw();}},
                treaty?Steel:Deck,treaty?Mint:Text,null,17,true);
            ui.Fill(x+(treaty?395:186),y+185,201,2,locked?Amber:Mint);
            ui.Label(q.victory==TideLine.Mode?"潮线争夺需要人数相等的两队":treaty?"双方确认后结盟，建议至少 3 席":"同队玩家自动结盟",
                x+186,y+191,410,28,15,Muted);
            void Rule(string caption,Func<string> value,int row,Action change)
            {
                float top=y+228+row*53;
                BriefingLabel(caption,x,top,178);
                ValueButton(value,x+186,top,410,46,change);
            }
            Rule("房间人数",()=>q.limit==0?"自动  ·  上限 "+cap:q.limit+" 席",0,()=>q.limit=NetNextSeats(q.limit,cap,q.victory));
            Rule("初始潮晶",()=>NetCreditsCaption,1,()=>{
                int[] picks={NetInitialCredits,500,800,1200,1500,2500,5000,10000};
                int index=Array.IndexOf(picks,q.credits);
                do { index=(index+1)%picks.Length; } while(index>0 && picks[index]==picks[0]);
                q.credits=picks[index];
            });
            Rule("胜利目标",()=>VictoryName(q.victory),2,()=>{
                q.victory=(q.victory+1)%(TideLine.Supports(q.map,2)&&!(edit&&frozen.freeAlliance)?3:2);
                if(q.victory==TideLine.Mode)q.freeAlliance=false;
                if(q.victory==TideLine.Mode&&!TideLine.Supports(q.map,q.limit))q.limit=0;
                Redraw();
            });
            Rule("时间上限",()=>q.timeLimit/60+" 分钟",3,()=>{
                int[] picks={300,600,900,1800,2700,3600,5400,7200};
                q.timeLimit=picks[(Array.IndexOf(picks,q.timeLimit)+1)%picks.Length];
            });
            Rule("掉线 120 秒后",()=>q.takeover?"电脑托管":"自动投降",4,()=>q.takeover=!q.takeover);
            ui.Button("返回",x,y+504,194,56,NetworkBack,Deck,Text,Mark.Back);
            ui.Primary(edit?"保存房规":"开设房间",x+206,y+504,390,56,()=>{
                if (edit && (link.Room==null || link.Room.id!=q.room || !link.Host || link.Room.revision!=q.revision)) {NetHome();NetNotice("阵容已变化，请重新调整房规",true);return;}
                if (!NetCheckMap(q.map,q.victory,edit?link.Room:null)) return;
                if (q.limit>NetMaxSeats(q.map,q.victory,edit?link.Room:null))
                {
                    NetNotice("人数上限已变，请重新选择席位数",true);return;
                }
                if (!edit) netFaction=q.faction;
                NetSend(edit?"config":"create",q);
            },Mark.Check);
        }

        void NetRoomPage()
        {
            var r=link.Room;
            bool final=link.Final;
            bool host=link.Host;
            bool canEdit=host && !r.quick && !final;
            bool tide=r.victory==TideLine.Mode;
            var occupiedSlots=Array.FindAll(r.slots,Taken);
            bool rivals=occupiedSlots.Length>1&&Array.Exists(occupiedSlots,t=>t.team!=occupiedSlots[0].team);
            bool teamsReady=rivals&&(!tide||NetLineTeams(r));
            var o=Sheet(r.quick?"快速匹配":final?"本局记录":"房间准备",
                "房号 "+r.id+(r.hidden?"   /   私密":"")+(r.locked?"   /   有密码":"")+"   /   禁用核武器",1060,694,NetworkBack);
            float x=o.x+28,y=o.y+104;
            if (NetKnownMap(r.map)) Survey(NetBriefing(r.map),x+3,y+3,290);
            else ui.Mid("请使用开局时的版本",x,y,296,296,19,Muted);
            ui.Label(NetMapName(r.map),x,y+304,190,41,22,Text,TextAlignmentOptions.MidlineLeft,true);
            ui.Label(r.limit+" 席",x+200,y+304,96,41,16,Muted,TextAlignmentOptions.MidlineRight);
            ui.Label("初始 "+r.credits+" 潮晶     /     "+r.timeLimit/60+" 分钟",x,y+345,296,24,16,Muted);
            ui.Label(NetObjective(r),x,y+370,296,24,16,Mint);
            ui.Label("掉线 120 秒后"+(r.takeover?"由电脑托管":"自动投降"),x,y+395,296,24,16,Muted);
            if (!final && !r.quick)
            {
                ui.Button("复制房号",x,y+422,141,45,()=>{
                    GUIUtility.systemCopyBuffer=r.id;NetNotice("房号已复制");
                },Deck,Text,Mark.Book,16);
                ui.Button("邀请好友",x+150,y+422,146,45,()=>NetShow(HubTab.Crew),Deck,Text,Mark.Group,16);
            }
            if(!final&&!tide)
                ui.Label(!rivals&&occupiedSlots.Length>1?"当前没有对手，请调整同盟":r.freeAlliance?"自由结盟   ·   开战锁定":"预设分队   ·   同队即盟友",
                    x,y+468,296,30,15,!rivals&&occupiedSlots.Length>1?Amber:Muted);
            if (tide && !final)
                ui.Label(teamsReady ? "两队等员 · "+NetMatchMode(r) : "两队需等员 · 1 对 1 / 2 对 2 / 4 对 4",
                    x,y+468,296,30,15,teamsReady?Mint:Amber);
            string score=NetFinalScore(r);
            if(score!="") ui.Label("我方  "+score+"  对方",x,y+426,296,52,21,Mint,TextAlignmentOptions.Center,true);
            ui.Button(final?"返回大厅":"离开房间",x,y+500,296,54,final?()=>NetSend("leave"):NetLeave,Deck,Text,Mark.Back,17);
            x+=322;
            bool canChange=!r.quick&&!final&&r.phase=="waiting";
            if(!canChange)NetName(r.name,x,y,452,45,22,Text,true);
            else
            {
                NetName(r.name,x,y,r.freeAlliance?154:266,45,18,Text,true);
                if(MySlot!=null)CountryButton(MySlot.faction,x+(r.freeAlliance?162:278),y,201,45,NetMyNation);
                if(r.freeAlliance)
                {
                    int pending=Array.FindAll(link.Alliances,a=>a!=null&&a.to==link.Player.id).Length;
                    ui.Button(pending>0?"结盟  "+pending:"结盟",x+370,y,124,45,()=>NetShow(HubTab.Treaty),
                        pending>0?Amber:Steel,pending>0?Ink:Text,Mark.Group,17,true).name="Btn·结盟";
                }
            }
            if (canEdit) ui.Button("修改房规",x+502,y,178,45,()=>NetBeginSettings(true),Deck,Mint,Mark.Settings,16);
            else ui.Label(final?"本局已结束":host?"房主":"等待房主开局",x+500,y,180,45,16,Muted,TextAlignmentOptions.MidlineRight);
            bool allReady=true;
            for (int i=0;i<r.slots.Length && i<8;i++)
            {
                var s=r.slots[i];
                bool human=!string.IsNullOrEmpty(s.id)&&s.ai==0;
                bool mine=human && s.id==link.Player.id;
                bool has=Taken(s);
                if (human && !s.ready) allReady=false;
                float top=y+56+i*49;
                ui.Fill(x,top,681,45,mine?Steel:Fade(Deck,.85f));
                ui.Fill(x,top,4,45,has ? NetTeam(s.team) : Line);
                ui.Mid((i+1).ToString("00"),x+5,top,36,45,15,Muted);
                if (human) NetBadge(s.id,x+43,top+8,29);
                else if (s.ai>0) CommandArt.Icon(ui.Pane,22,x+42,top+6,33);
                else if (s.closed) CommandArt.Icon(ui.Pane,45,x+42,top+6,33,true);
                string who=s.closed?"已关闭":!has?"空位":human ? s.name : LevelNames[s.ai]+"电脑";
                NetName(who,x+80,top,177,45,17,mine?Mint:has?Text:Muted);
                string role=human && s.id==r.host ? mine?"房主 · 我":"房主" : mine?"我":s.ai!=0?StyleNames[s.style]:"";
                ui.Label(role,x+263,top,69,45,15,Amber);
                ui.Label((s.team+1)+(r.freeAlliance?" 盟":" 队"),x+338,top,53,45,16,has?Text:Muted);
                bool country=(uint)s.faction<Nations.Count&&has;
                if(country)Flag(s.faction,x+389,top+9,31,27);
                ui.Label(country?Catalog.Factions[s.faction]:"—",x+426,top,68,45,15,Muted);
                string state=final && has ? (r.phase=="void"?"作废":r.winner<0?"平局":s.team==r.winner?"胜利":"失守")
                    : !has ? "" : !s.online ? mine?"同步中":"离线" : s.ready?"准备":"待命";
                bool positive=has && (final ? r.phase!="void" && s.team==r.winner : s.online && s.ready);
                if(positive)ui.Icon(Mark.Check,x+493,top+13,19,Mint);
                ui.Label(state,x+(positive?516:495),top,positive?55:76,45,15,positive?Mint:Muted);
                if (!r.quick && !final && (host || mine))
                    ui.Button(has?"调整":s.closed?"开放":"设置",x+579,top+1,99,43,()=>NetPickSlot(s),Navy,Mint,has?Mark.Settings:s.closed?Mark.Plus:Mark.AddSquad,16);
            }
            if (r.slots.Length<7)
            {
                string hint=final ? r.phase=="void" ? r.reason : "结果已保存。房主可以按原阵容发起再战。" :
                    r.quick ? Array.FindAll(r.slots,Taken).Length<2
                        ? "匹配成功后将自动开局，你可以随时离开等待房间。"
                        : "双方重新准备后由房主开局。也可离开房间，重新匹配。" :
                    r.freeAlliance ? "点国名可选国家，点「结盟」邀请盟友。更换国家或盟友后，所有人需要重新准备。" :
                    !host ? "点国名切换国家。自己的「调整」可换队，修改后请重新准备。" :
                    NetAiLimit(r)>0 && Array.Exists(r.slots,s=>!s.closed && !Taken(s))
                        ? "空位的「设置」可加入电脑。所有玩家准备后，由房主开始对局。" :
                    "所有玩家准备后由房主开始。调整席位或房规会取消准备。";
                ui.Wrap(hint,x+8,y+78+r.slots.Length*49,658,66,16,Muted);
                if(canChange&&MySlot!=null&&r.slots.Length<=4)
                    AbilityStrip(MySlot.faction,x,y+352,680,false);
            }
            NetStatusLine(x,y+450,681);
            if (final)
            {
                if(r.phase=="finished")ui.Button("离房并回放",x,y+500,299,54,
                    ()=>NetSend("replay",new LobbyRequest{matchId=r.matchId}),Deck,Mint,Mark.Replay);
                if (host) ui.Primary("原班再战",x+351,y+500,329,54,()=>NetSend("rematch"),Mark.Play);
                else ui.Mid("等待房主发起再战",x+334,y+500,346,54,17,Muted);
            }
            else
            {
                bool ready=MySlot?.ready==true;
                if (!r.quick || !ready) ui.Button(ready?"取消准备":"准备",x,y+500,host?288:680,54,
                    ()=>NetSend("ready",new LobbyRequest{ready=!ready}),ready?Deck:Mint,ready?Text:Ink,ready?Mark.Cross:Mark.Check,18,true);
                if (host)
                {
                    int occupied=Array.FindAll(r.slots,Taken).Length;
                    ui.Primary(r.quick && occupied==1?"等待匹配":"开始对局",x+306,y+500,374,54,
                        allReady && occupied>=2 && teamsReady ? ()=>NetSend("start") : null,r.quick && occupied==1?Mark.Clock:Mark.Play);
                }
            }
        }

        static Color NetTeam(int team)
        {
            return (team&7) switch{0=>Mint,1=>Orange,2=>Amber,3=>C(0x9CABFF),4=>C(0x92CE71),5=>C(0xEC8AA6),6=>C(0x63B7EB),_=>C(0xDCA9FF)};
        }

        void NetPickSlot(Slot s)
        {
            netSlotId=s.id??"";
            netPosition=new LobbyRequest {slot=s.slot,team=s.team,faction=s.faction,closed=s.closed,
                ai=s.ai,style=s.style,room=link.Room.id,revision=link.Room.revision};
            if (s.closed) netPosition.closed=false;
            NetShow(HubTab.Slot);
        }

        void NetSeatPage()
        {
            var q=netPosition;
            var r=link.Room;
            if (r==null || q.slot>=r.slots.Length || q.slot<0 || r.slots[q.slot].id!=netSlotId ||
                r.id!=q.room || r.revision!=q.revision || r.phase!="waiting" || !link.Host && netSlotId!=link.Player.id)
            {
                var back=Sheet("席位已变化","请重新选择",590,289,NetHome);
                ui.Primary("返回房间",back.x+48,back.y+157,494,55,NetHome,Mark.Back);
                return;
            }
            var s=r.slots[q.slot];
            bool human=!string.IsNullOrEmpty(s.id) && s.ai==0;
            var o=Sheet("席位 "+(q.slot+1),human?s.name:"调整阵容",700,570,NetworkBack);
            float x=o.x+32,y=o.y+108;
            void Draw() {Open(Page.Room);}
            bool own=human&&s.id==link.Player.id;
            if(!r.freeAlliance||!human)
                Row("队伍",(q.team+1)+" 队",x,y,634,()=>{q.team=(q.team+1)%8;Draw();});
            else ui.Label("第 "+(s.team+1)+" 盟    ·    以结盟邀请确定盟友",x,y,634,49,17,Mint);
            BriefingLabel("出战国家",x,y+61,203);
            CountryButton(q.faction,x+209,y+61,425,49,!human||own?()=>PickCountry(q.faction,own?"选择出战国家":"选择电脑国家",id=>{
                q.faction=id;Draw();
            }):null);
            ui.Label(human&&!own?"由本人选择":Nations.Ability(q.faction),x+412,y+61,167,49,16,Muted,TextAlignmentOptions.MidlineRight);
            if (!human)
            {
                Row("席位类型",q.closed?"关闭":q.ai==0?"空位":"电脑 · "+LevelNames[q.ai],x,y+122,634,()=>{
                    if (q.closed) {q.closed=false;q.ai=0;}
                    else if (q.ai < NetAiLimit(r)) q.ai++;
                    else {q.ai=0;q.closed=true;}
                    Draw();
                });
                if (q.ai>0)
                    Row("电脑风格",StyleNames[q.style],x,y+183,634,()=>{q.style=(q.style+1)%4;Draw();});
                if (s.ai!=0)
                    ui.Button("移除电脑",x,y+250,199,48,()=>{q.closed=false;q.ai=0;NetSend("slot",q);},Deck,Danger,Mark.Bin,17);
                else if (q.ai==0 && !q.closed && NetAiLimit(r)>0)
                    ui.Button("加入电脑",x,y+250,199,48,()=>{q.ai=Math.Min(2,NetAiLimit(r));Draw();},Deck,Mint,Mark.Plus,17);
            }
            else if (link.Host && s.id!=link.Player.id)
                ui.Button("移出房间",x,y+172,231,48,()=>NetAsk("将 "+s.name+" 移出当前房间？",()=>{
                    if (link.Room!=null && link.Room.id==q.room && q.slot<link.Room.slots.Length &&
                        link.Room.slots[q.slot].id==netSlotId) NetSend("kick",new LobbyRequest{slot=q.slot,revision=q.revision,room=q.room});
                    else NetHome();
                }),Deck,Danger,Mark.Exit);
            if (r.victory==TideLine.Mode)
                ui.Wrap("潮线争夺只允许两支等员队伍，电脑也计入队伍人数。",x+244,y+242,386,69,16,Muted);
            NetStatusLine(x,y+321,632);
            ui.Button("返回",x,y+378,224,52,NetworkBack,Deck,Text,Mark.Back);
            if(human&&r.freeAlliance&&!own)
                ui.Label("同盟和国家仅由玩家本人决定",x+241,y+378,392,52,17,Muted,TextAlignmentOptions.MidlineRight);
            else ui.Primary("保存席位",x+241,y+378,392,52,()=>{
                if(own&&(r.freeAlliance||q.team==s.team&&q.faction!=s.faction))
                {
                    if(q.faction==s.faction){NetHome();return;}
                    NetSend("nation",new LobbyRequest{room=q.room,revision=q.revision,faction=q.faction});
                }
                else NetSend("slot",q);
            },Mark.Check);
        }

        // The map, roster and actions do not change between the queue and countdown.
        // Moving the stage indicator must not rebuild the entire page or reload its map.
        (string,string,int,string,bool,int) NetLoadIdentity(Room room) => room == null ? default :
            (room.id,room.matchId,room.map,room.rules,link.RulesBlocked,
                room.phase=="running"?1:room.phase=="settling"?2:0);

        static string NetMatchMode(Room room)
        {
            int first=-1, teams=0, players=0, a=0;
            foreach (var s in room.slots)
            {
                if (!Taken(s)) continue;
                players++;
                if (first<0) first=s.team;
                if (s.team==first) a++;
                teams|=1<<(s.team&7);
            }
            int total=0;
            for (;teams>0;teams&=teams-1) total++;
            if (total==2) return a+" 对 "+(players-a);
            return total==players && total>2 ? players+" 方混战" : total>2 ? total+" 队混战" : players+" 席";
        }

        static string NetObjective(Room r) => VictoryName(r.victory) +
            (r.victory==TideLine.Mode ? "  ·  目标 "+TideLine.Goal+" 分" : "");

        void NetMapBrief(Room r,float x,float y,float side,bool vertical)
        {
            // A mutable lobby does not fix spawn order. Survey's neutral start
            // marks deliberately convey no identities or hidden enemy positions.
            bool known=r!=null && (uint)r.map<(uint)MapData.Names.Length && !link.RulesBlocked;
            MapData map=known?NetBriefing(r.map):null;
            if (map!=null) Survey(map,x+3,y+3,side-6);
            else
            {
                ui.Fill(x,y,side,side,Deck);
                CommandArt.Icon(ui.Pane,19,x+side*.5f-45,y+side*.5f-45,90,true);
            }
            if (vertical) x+=side+32;
            else y+=side+7;
            float width=vertical?1004-side-32:side;
            ui.Label(map?.name??"战场地图",x,y,width-128,36,vertical?27:23,Text,TextAlignmentOptions.MidlineLeft,true);
            if (r==null) return;
            ui.Label(NetMatchMode(r),x+width-128,y,128,36,19,Mint,TextAlignmentOptions.MidlineRight,true);
            float objective=vertical?Mathf.Max(47,side*.22f):40;
            float economy=vertical?Mathf.Max(objective+39,side*.43f):76;
            float rule=vertical?side*.62f:113;
            CommandArt.Icon(ui.Pane,44,x,y+objective+2,26);
            ui.Label(NetObjective(r),x+28,y+objective,width-28,31,vertical?21:18,Text);
            CommandArt.Icon(ui.Pane,24,x,y+economy+2,26);
            ui.Label("初始 "+r.credits+" 潮晶",x+28,y+economy,vertical?197:159,31,vertical?20:17,Text);
            float clock=x+(vertical?width*.5f:192);
            CommandArt.Icon(ui.Pane,34,clock,y+economy+2,26);
            string limit=r.timeLimit%60==0 ? r.timeLimit/60+" 分钟" : r.timeLimit/60+" 分 "+r.timeLimit%60+" 秒";
            ui.Label(limit,clock+29,y+economy,x+width-clock-29,31,vertical?20:17,Text);
            ui.Fill(x,y+rule,width,1,Steel);
            var tip=ui.Wrap(map==null?"请用开局时的版本查看本局地图。":Passage(map.id),
                x,y+rule+(vertical?16:10),width,vertical?side-rule-17:43,vertical?20:17,Muted);
            NetFit(tip,14);
        }

        int netLoadSeats;
        void NetLoadRows(Room room,float x,float y,float width,float height)
        {
            Array.Clear(netBars,0,netBars.Length);
            Array.Clear(netProgress,0,netProgress.Length);
            netLoadSeats=0;
            if (room==null) return;
            foreach(var s in room.slots) if (Taken(s) && netLoadSeats<8) netLoadSeats++;
            float pitch=height/Math.Max(2,netLoadSeats);
            bool large=netLoadSeats<=2, compact=netLoadSeats>4, wide=width>800;
            int i=0;
            foreach (var s in room.slots)
            {
                if (!Taken(s) || i>=8) continue;
                bool mine=s.ai==0 && s.id==link.Player?.id;
                bool host=s.ai==0 && s.id==room.host;
                string name=s.ai>0?s.ai<LevelNames.Length?LevelNames[s.ai]+"电脑":"电脑":s.name;
                string role=mine?host?"我 · 房主":"我":host?"房主":"";
                float top=y+i*pitch,h=pitch-(compact?3:7);
                ui.Fill(x,top,width,h,mine?Steel:Fade(Deck,.83f),false,"LoadSeat");
                ui.Fill(x,top,4,h,NetTeam(s.team));
                float barX=x+18,barY=top+h-17,barWidth=width-36,thickness=6;
                if (compact)
                {
                    ui.Mid((s.team+1)+" 队",x+8,top,wide?66:50,h,wide?19:16,Text);
                    // Keep a full 16-character name and both role labels on one
                    // line even with eight occupied seats. The bar uses the rest.
                    var compactName=ui.Label(name,x+(wide?80:63),top,wide?298:235,h,wide?20:17,
                        mine?Mint:Text,TextAlignmentOptions.MidlineLeft,mine);
                    NetFit(compactName,13);
                    var roleLabel=ui.Mid(role,x+(wide?386:304),top,wide?90:78,h,wide?18:15,Amber,true);
                    NetFit(roleLabel,13);
                    barX=x+(wide?487:391);barY=top+h*.5f-3;barWidth=width-(wide?621:501);
                    netProgress[i]=ui.Label("",x+width-(wide?124:104),top,wide?111:91,h,wide?20:16,
                        Text,TextAlignmentOptions.MidlineRight,true);
                }
                else
                {
                    float badge=large?48:29;
                    float line=top+(h-(large?96:51))*.5f;
                    if (s.ai==0) NetBadge(s.id,x+17,line+(large?6:2),badge);
                    else CommandArt.Icon(ui.Pane,22,x+17,line+(large?6:2),badge);
                    float detailWidth=wide?257:204;
                    var who=ui.Label(name,x+badge+29,line,large?width-242:width-detailWidth-211,34,
                        large?22:wide?20:18,mine?Mint:Text,TextAlignmentOptions.MidlineLeft,true);
                    NetFit(who,13);
                    string faction=(uint)s.faction<(uint)Catalog.Factions.Length ? " · "+Catalog.Factions[s.faction] : "";
                    string sub=(s.team+1)+" 队"+faction+(role==""?"":"  "+role);
                    var detail=ui.Label(sub,large?x+badge+29:x+width-detailWidth-139,large?line+38:line,
                        large?width-245:detailWidth,34,wide?19:large?17:15,mine?Text:Muted);
                    NetFit(detail,13);
                    netProgress[i]=ui.Label("",x+width-126,large?line+10:line,108,large?47:34,
                        large?28:19,Text,TextAlignmentOptions.MidlineRight,true);
                    if(large) {barY=top+h-31;thickness=9;}
                }
                netTrackWidth[i]=barWidth;
                ui.Fill(barX,barY,barWidth,thickness,Ink);
                netBars[i]=ui.Fill(barX,barY,0,thickness,Mint).rectTransform;
                i++;
            }
        }

        void NetLoadPage()
        {
            var r=link.Room;
            bool rejoining = r?.phase == "running";
            bool settling = r?.phase == "settling";
            // Sheet coordinates are local to BridgeUI's safe rectangle. Outside
            // combat the wider side of a folding display is already selected.
            bool vertical=H>=980 && H*1.45f>=W;
            float height=vertical?Mathf.Min(H-48,1168):694;
            float actionHeight=vertical?68:54;
            var o=Sheet(link.RulesBlocked ? "需要原版本" : settling ? "确认结算" : rejoining ? "接回对局" : "准备开局",
                r==null ? "连接大厅" : (r.quick?"快速匹配    /    ":"")+"房号 "+r.id,1060,height,NetworkBack);
            float left=o.x+28,top=o.y+103,buttons=o.y+height-actionHeight-28;
            float side=vertical?Mathf.Min(buttons-top-532,340):330;
            NetMapBrief(r,left,top,side,vertical);
            float x=vertical?left:left+358,y=vertical?top+side+22:top;
            float width=vertical?1004:646;
            netLoadMessage=ui.Label("",x,y,width-151,44,25,Amber,TextAlignmentOptions.MidlineLeft,true);
            NetFit(netLoadMessage,17);
            netLoadCount=ui.Label("",x+width-146,y,146,44,vertical?20:18,Mint,TextAlignmentOptions.MidlineRight,true);
            netLoadShape=NetLoadIdentity(r);
            if (netLoadMatch != r?.matchId)
            {
                netLoadMatch=r?.matchId;
                netLoadSince=Time.realtimeSinceStartupAsDouble;
            }
            netLoadUpdate=0;
            var steps = rejoining ? ReturnStages : OpeningStages;
            float step=(width+6)/4;
            if (settling || link.RulesBlocked)
            {
                ui.Fill(x,y+82,width,2,Steel);
                ui.Label(settling?"本局已结束，离开此页不影响结算。":"请保留房号，以便重新登录后核对。",
                    x,y+45,width,32,17,Muted);
            }
            else for (int i=0;i<4;i++)
            {
                netStages[i]=ui.Mid(steps[i],x+i*step,y+48,step-6,30,vertical?19:16,Muted);
                netStageBars[i]=ui.Fill(x+i*step,y+82,step-6,4,Steel);
            }
            NetLoadRows(r,x,y+104,width,buttons-y-206);
            netLoadHint=ui.Mid("",x,buttons-98,width,48,vertical?20:17,Text);
            netLoadHint.textWrappingMode=TextWrappingModes.Normal;
            NetFit(netLoadHint,14);
            NetStatusLine(x,buttons-48,width);
            netStatusText.alignment=TextAlignmentOptions.Midline;
            netStatusText.textWrappingMode=TextWrappingModes.Normal;
            netLoadRetry=null;
            netRetryLabel=null;
            if (link.RulesBlocked && r!=null)
                ui.Button("复制房号",left,buttons,256,actionHeight,()=>{
                    GUIUtility.systemCopyBuffer=r.id;
                    NetNotice("已复制房号，可在原版客户端核对");
                },Deck,Text,Mark.Book,vertical?21:18);
            else
            {
                netLoadRetry=ui.Button("刷新状态",left,buttons,256,actionHeight,NetRefreshNow,Deck,Text,Mark.Loop,vertical?21:18);
                netRetryLabel=netLoadRetry.GetComponentInChildren<TextMeshProUGUI>();
            }
            if (r!=null)
                ui.Mid(settling?"请在个人战绩查看最终结果":link.RulesBlocked?"可复制房号后切换版本":
                    "掉线 120 秒后"+(r.takeover?"由电脑托管":"自动投降"),left+267,buttons,470,actionHeight,vertical?19:16,Muted);
            bool cancel=!link.RulesBlocked && r!=null && (r.phase=="queued" || r.phase=="reserved" || r.phase=="loading" || r.phase=="countdown");
            ui.Button(cancel?"取消开局":"暂回主菜单",left+748,buttons,256,actionHeight,NetCancel,Deck,Text,Mark.Back,vertical?21:18);
            NetUpdateLoad();
        }

        void NetUpdateLoad()
        {
            if (!netLoadMessage) return;
            var r=link.Room;
            if (r==null) {netLoadMessage.text="正在核对房间…";return;}
            // Read the exact same value the transport reports. Never advance
            // local progress from a timer or from the remote players' values.
            int local=!link.Presented && link.MatchId==r.matchId && !string.IsNullOrEmpty(r.matchId)
                ? Fleet.LoadingProgress(r.matchId,r.map) : -1;
            if (Time.unscaledTime<netLoadUpdate && netLoadLocal==local) return;
            netLoadLocal=local;
            netLoadUpdate=Time.unscaledTime+.1f;
            if (netLoadShape!=NetLoadIdentity(r)) {Open(Page.Load);return;}
            int elapsed=(int)Math.Max(0,Time.realtimeSinceStartupAsDouble-netLoadSince);
            int seconds=link.Seconds;
            int stage=r.phase=="settling" ? 4 : r.phase=="queued" ? 0 :
                r.phase=="reserved" ? 1 : r.phase=="running" ? link.MatchId==r.matchId ? 2 : 1 :
                link.Stage=="countdown" ? 3 : link.Stage=="loading" ? 2 : 1;
            if (link.RulesBlocked) stage=-1;
            if (stage>=0 && stage<4) for(int step=0;step<4;step++)
            {
                var tint=step==stage?Amber:step<stage?Mint:Muted;
                netStages[step].color=tint;
                netStages[step].fontStyle=step==stage?FontStyles.Bold:FontStyles.Normal;
                netStageBars[step].color=step>stage?Steel:tint;
            }
            if (netRetryLabel) netRetryLabel.text=NetCanRetry?"重新连接":"刷新状态";
            NetRetryButton(netLoadRetry);
            netLoadMessage.text=link.RulesBlocked ? "请用原版本继续这场对局" :
                link.AddressBlocked ? "无法安全连接对局" :
                Fleet.LoadingFailed ? "地图加载失败" :
                r.phase=="settling" ? "正在保存本局结果" :
                link.FirstViewPaused ? "网络延迟过高，请点重新连接" :
                link.LobbyDelayed ? "正在恢复大厅连接" :
                r.phase=="queued" ? (r.queue>0?"队列第 "+r.queue+" 位":"等待空位")+"    ·    已等 "+elapsed+" 秒" :
                r.phase=="reserved" ? "已为大家留好席位" :
                link.Recovering ? "正在重新连接对局" :
                r.phase=="running" ? "正在恢复原对局…" :
                link.Stage=="countdown" ? seconds>0?"即将开局    "+seconds+" 秒":"即将开局…" :
                local==100?"地图已就绪":"正在加载战场";
            netLoadHint.text=link.RulesBlocked ? link.VersionRefused ? link.VersionNotice :
                "原对局规则 "+r.rules+"   /   本机规则 "+World.RulesVersion+"    ·    请使用开局时的版本登录" :
                link.AddressBlocked ? "对局连接未通过安全检查，请联系管理员" :
                Fleet.LoadingFailed ? r.phase=="running" ? "请暂回主菜单，重新登录后再试" :
                    "请取消开局并重试。加载超时后全员将返回房间" :
                r.phase=="settling" ? "服务器将自动保存结果，可稍后在个人战绩查看" :
                r.phase=="queued" ? string.IsNullOrWhiteSpace(r.reason) ? "有空位后自动开局，排队时可取消" : r.reason :
                r.phase=="reserved" ? "即将开始加载，请保持连接" :
                link.FirstViewPaused ? "自动重试已暂停，对局仍在进行" :
                link.Recovering && !string.IsNullOrEmpty(link.ConnectionIssue) ? link.ConnectionIssue :
                r.phase=="running" ? "请等待服务器核对席位和最新战场，原对局仍在进行" :
                link.Stage=="countdown" ? "进入战场后即可下令" :
                elapsed>=12 ? "正在等待全员就绪。加载超时后全员将返回房间" : "所有成员加载完成后开始倒计时";
            int i=0,ready=0;
            foreach(var s in r.slots)
            {
                if (!Taken(s) || i>=8) continue;
                if (!netBars[i]) {Open(Page.Load);return;}
                int progress=s.seat>=0 && s.seat<link.Progress.Length ? link.Progress[s.seat] : s.progress;
                bool mine=s.ai==0 && s.id==link.Player?.id;
                if(mine && local>=0) progress=local;
                progress=Mathf.Clamp(progress,0,100);
                bool returning=r.phase=="running" && mine && (local<=0 || local==100);
                bool waiting=link.RulesBlocked || r.phase=="queued" || r.phase=="reserved" || r.phase=="settling";
                bool failed=mine && (Fleet.LoadingFailed || link.AddressBlocked);
                if (!waiting && !failed && progress==100) ready++;
                var bar=netBars[i];
                bar.sizeDelta=new Vector2(waiting || failed?0:netTrackWidth[i]*progress/100f,bar.sizeDelta.y);
                netProgress[i].text=link.RulesBlocked ? "待原版登录" : failed ? link.AddressBlocked?"连接失败":"加载失败" :
                    r.phase=="queued" ? "排队中":r.phase=="reserved" ? "已预留":
                    r.phase=="settling" ? "待结算" : returning ? "正在同步" :
                    progress==100 ? "已就绪" : progress+" %";
                netProgress[i].color=failed?Danger:waiting?Muted:progress==100?Mint:mine?Amber:Text;
                i++;
            }
            if (i!=netLoadSeats) {Open(Page.Load);return;}
            netLoadCount.text=link.RulesBlocked || link.AddressBlocked || r.phase=="running" || r.phase=="settling" ? "" :
                r.phase=="queued" || r.phase=="reserved" ? i+" 席" : "已就绪  "+ready+" / "+i;
        }
    }
}
