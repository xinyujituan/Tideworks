using System;
using Tide.Net;
using Tide.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        enum HubTab { Browse, Create, Join, Crew, Messages, Record, Edit, Slot, Room, Notice, Bulletin, Treaty }
        SessionLink link;
        HubTab netTab;
        string netUrl, netAccount="", netSecret="", netNickname="", netAppeal="";
        string netRoomCode="", netRoomKey="", netFilter="", netFriend="", netAlias="", netMatch="";
        string netStatus="", netSignature="";
        bool netDanger, netRemember=SessionVault.Supported, netShowSaved, netRepaint, netConfirmed, netLastRecovery;
        int netAuth, netFaction, netIndex, netPanelIndex, netMapFilter=-1;
        float netHudUpdate;
        string netPrefetch;
        TextMeshProUGUI netStatusText, netSignal, netLoadMessage;
        RectTransform netHudRoot, netMeter;
        UnityEngine.UI.Image netMeterPlate;
        readonly UnityEngine.UI.Image[] netMeterBars = new UnityEngine.UI.Image[3];
        ReplayData netReplay;
        LobbyRequest netSettings = new LobbyRequest();
        LobbyRequest netPosition = new LobbyRequest();
        Notice netNotice;
        string netSlotId="";
        bool NetScreen => NetChoosing || ScreenPage == Page.Login || ScreenPage == Page.Lobby ||
            ScreenPage == Page.Load || ScreenPage == Page.Room || ScreenPage == Page.Profile;
        bool NetActive => NetScreen || Game != null && Game.Network || ScreenPage == Page.Confirm && netConfirmed;
        static bool Taken(Slot s) => !string.IsNullOrEmpty(s.id) || s.ai > 0;
        Slot MySlot => link.Room == null || link.Player == null ? null :
            Array.Find(link.Room.slots, s=>s.ai == 0 && s.id == link.Player.id);

        partial void NetworkStart()
        {
#if TIDE_PUBLIC
            bool pair=false;
#else
            bool pair = Array.IndexOf(Environment.GetCommandLineArgs(), "-tidePair") >= 0;
#endif
            link = platformPass?.Link??new SessionLink(pair);
            netUrl = pair || string.IsNullOrEmpty(Options.lobby) ? ClientOptions.DefaultLobby : Options.lobby;
            if(platformPass!=null)netUrl=platformPass.Origin;
            netRemember = !pair && SessionVault.Supported;
            link.Reply += NetReply;
            link.Displayed = () => Game != null && Game.Network ? Game.View : null;
            link.LocalProgress=(id,index)=>Fleet.LoadingProgress(id,index);
            link.Received += NetReceive;
            link.Message += Note;
            link.OrderRefused += seq=>{if(Game?.Network==true)Fleet.Refused(seq);};
        }
        partial void NetworkClose() { if(!returningToPlatform)link?.Dispose(); }

        partial void NetworkPort(float x,float y,float size)
        {
            if(platformPass?.Local==true)
                ui.Button("重新登录",x,y,size,56,()=>BackToPlatform(),Fade(Deck,.97f),Mint,Mark.Network,18,true);
            else ui.Button("联机大厅",x,y,size,56,NetLogin,Fade(Deck,.97f),Mint,Mark.Network,18,true);
        }

        void NetLogin()
        {
            if (Game != null) Port();
            netConfirmed = false;
            netAuth = 0;
            netAccount = netSecret = netNickname = netAppeal = netRoomKey = netFilter = netAlias = netFriend = "";
            netStatus = netSignature = netMatch = "";
            netDanger = false;
            netTab = HubTab.Browse;
            netIndex = netPanelIndex = 0;
            netReplay = null;
            if(platformPass!=null)
            {
                if(!link.SignedIn){BackToPlatform();return;}
                if(link.Joinable||link.Room!=null&&(link.Room.phase=="reserved"||link.Room.phase=="queued"))Open(Page.Load);
                else NetHome();
                return;
            }
            netShowSaved = link.Contact(netUrl,true,netRemember) && netRemember && link.Stored;
            Open(Page.Login);
        }

        void NetCloseToPort()
        {
            NetBeginFields();
            netConfirmed = false;
            netSecret = netRoomKey = netSettings.password = "";
            netAccount = netNickname = netAppeal = netFriend = netFilter = netAlias = "";
            netReplay = null;
            netMatch = "";
            if(platformPass!=null)link.SuspendTitle();else link.Forget(false);
            Port();
        }

        void NetAsk(string title, Action action)
        {
            var previous = ScreenPage;
            string room = link.Room?.id;
            string match = link.Room?.matchId;
            void Return(bool accept)
            {
                netConfirmed=false;
                // A lobby poll can close or replace this room while a user reads
                // the confirmation. A stale click must not affect its successor.
                if (link.Room?.id != room || link.Room?.matchId != match)
                {
                    if (Game != null && Game.Network) Open(Game.Over ? Page.Result : Page.Board);
                    else if (link.Room != null && link.Room.phase != "waiting" && !link.Final) Open(Page.Load);
                    else NetHome();
                    NetNotice("房间状态已变化，请确认最新状态",true);
                    return;
                }
                Open(previous);
                if (accept) action();
            }
            netConfirmed = true;
            question = title;
            confirmYes = () => Return(true);
            confirmNo = () => Return(false);
            Open(Page.Confirm);
        }

        void NetworkBack()
        {
            if (NetFinishTyping()) return;
            if (ScreenPage == Page.Login) { NetCloseToPort(); return; }
            if (ScreenPage == Page.Profile || netTab == HubTab.Edit || netTab == HubTab.Slot || netTab == HubTab.Treaty ||
                netTab == HubTab.Notice || netTab == HubTab.Crew || netTab == HubTab.Messages ||
                netTab == HubTab.Join || netTab == HubTab.Create || netTab == HubTab.Bulletin)
            {
                if (netTab == HubTab.Notice) NetShow(HubTab.Messages);
                else NetHome();
                return;
            }
            if (link.LobbyDelayed || link.AddressBlocked)
            {
                NetAsk("返回主菜单？当前房间保留在服务器，可稍后重新连接。",NetCloseToPort);
                return;
            }
            if (ScreenPage == Page.Load) { NetCancel(); return; }
            if (link.Room != null) { NetLeave(); return; }
            NetCloseToPort();
        }

        void NetLeave()
        {
            NetAsk("离开当前房间？如你是房主，房主身份将交给下一位玩家。",()=>NetSend("leave"));
        }

        void NetCancel()
        {
            if (link.Room == null) { NetHome(); return; }
            if (link.RulesBlocked)
            {
                NetAsk("返回主菜单？请用原版本登录，继续未完成的对局。",NetCloseToPort);
                return;
            }
            if (link.Room.phase=="settling")
                NetAsk("结算将在服务器完成，稍后可从个人战绩查询。暂回主菜单？",NetCloseToPort);
            else if (link.Room.phase=="queued" || link.Room.phase=="reserved" || link.Room.phase=="loading" || link.Room.phase=="countdown")
                NetAsk("取消本次开局？同房玩家将回到等待状态。",()=>NetSend("cancel"));
            else NetAsk("暂时离开联机？对局仍会继续，断线超过 120 秒将按房规处理。",NetCloseToPort);
        }

        void NetShow(HubTab tab)
        {
            netTab = tab;
            netIndex = netPanelIndex = 0;
            netRepaint = false;
            netStatus = "";
            netDanger = netTransient = false;
            if (tab != HubTab.Join) netRoomKey = "";
            if (tab != HubTab.Create) netSettings.password = "";
            if (tab == HubTab.Browse) link.RefreshList();
            if (tab == HubTab.Record) netAlias = link.Player?.name ?? "";
            // Login with a live seat would create Room here and immediately
            // destroy it for Load in NetReply, in the same Update.
            bool resume=ScreenPage==Page.Login&&tab==HubTab.Room&&Game==null&&link.Joinable;
            Open(resume ? Page.Load : tab == HubTab.Record ? Page.Profile : link.Room != null ? Page.Room : Page.Lobby);
        }

        void NetHome()
        {
            NetShow(link.Room == null ? HubTab.Browse : HubTab.Room);
        }

        void NetNotice(string text, bool danger = false)
        {
            netStatus = text;
            netDanger = danger;
            netTransient = false;
            netFreshUntil = Time.realtimeSinceStartupAsDouble + 5;
            if (!NetScreen) Note(text,danger);
        }

        bool NetSend(string op, LobbyRequest data = null)
        {
            if (data == null) data = new LobbyRequest();
            // Room and slot forms remain editable during a lobby read. Freeze
            // the values that the player confirmed, including a private key.
            else if (data == netSettings || data == netPosition)
                data = JsonUtility.FromJson<LobbyRequest>(JsonUtility.ToJson(data));
            if (link.Room != null && op != "join" && op != "create")
            {
                if(string.IsNullOrEmpty(data.room))data.room=link.Room.id;
                if(string.IsNullOrEmpty(data.revision))data.revision=link.Room.revision;
            }
            if (!link.Submit(op,data))
            {
                if (!link.Busy) NetNotice("请先连接大厅",true);
                return false;
            }
            netStatus = "";
            netDanger = netTransient = false;
            return true;
        }

        static string LocalDate(string value)
        {
            return DateTimeOffset.TryParse(value,out var t) ? t.LocalDateTime.ToString("MM.dd  HH:mm") : "";
        }

        void NetReply(string op,LobbyReply r,bool background)
        {
            if(platformPass!=null&&(op=="logout"&&r.ok||!r.ok&&(r.code=="SESSION"||r.code=="BANNED")))
            {
                if(Game!=null)Port();
                link.Forget(true);
                BackToPlatform(r.ok?"已退出账号":r.error);
                return;
            }
            if (link.RulesBlocked && Game != null && Game.Network)
            {
                Port();
                netMatch = "";
                netTab = HubTab.Room;
                Open(Page.Load);
            }
            if (!r.ok)
            {
                if (op=="receipt")
                {
                    if(link.Room?.phase=="finished"&&link.Room.matchId==netMatch&&
                       Game!=null&&Game.Network&&!Game.Over)
                    {
                        Port();
                        netMatch="";
                        NetShow(HubTab.Room);
                        NetNotice("本局已结算，战报暂时无法载入。可在个人战绩中查看。",true);
                    }
                    return;
                }
                if (r.code == "SESSION")
                {
                    NetLogin();
                    netShowSaved = false;
                }
                if (r.code == "BANNED")
                {
                    netAuth = 2;
                    netSecret = "";
                    Open(Page.Login);
                }
                if (r.code == "ROOM_PASSWORD" && link.Room == null)
                {
                    netRoomKey = "";
                    NetShow(HubTab.Join);
                }
                if (r.code == "NO_REPLAY") NetSend("history");
                if (op == "leave") netReplay = null;
                if (!background || r.code == "SESSION" || r.code == "VERSION" || link.AddressBlocked)
                {
                    NetNotice(string.IsNullOrEmpty(r.error) ? "操作没有完成，请刷新重试" : r.error,true);
                    netTransient = ScreenPage != Page.Login && link.LobbyDelayed &&
                        (op == "list" || op == "me" || op == "room" || op == "enter");
                }
                return;
            }

            if (op == "logout") { NetLogin(); NetNotice("已退出登录"); return; }
            if (op == "appeal")
            {
                netAuth = 0;
                netSecret = netAppeal = "";
                Open(Page.Login);
                NetNotice("申诉已提交，可在恢复登录后查阅回复");
                return;
            }
            if (op == "register" || op == "login" || op == "me" && ScreenPage == Page.Login)
            {
                netSecret = netAppeal = netAccount = netNickname = "";
                if (!link.IsCheck && Options.lobby != link.Origin)
                {
                    Options.lobby = link.Origin;
                    Options.Save();
                }
                netUrl = link.Origin;
                NetHome();
                if (link.RulesBlocked) NetNotice("当前版本不能接管这一席位",true);
                else if (link.Room != null) NetNotice("已恢复原房间 " + link.Room.id);
                else if (netRemember && !link.Stored) NetNotice("已登录。本机无法保存会话，关闭后请重新登录",true);
            }
            if (op == "rename")
            {
                netAlias = link.Player.name;
                NetNotice("昵称已更新");
            }
            if (op == "replay")
            {
                try
                {
                    netReplay = JsonUtility.FromJson<ReplayData>(r.replay);
                    if (netReplay == null || netReplay.config == null || netReplay.config.Validate() != "" ||
                        netReplay.actions == null || netReplay.tick < 0 || netReplay.tick > 7200*World.Hz)
                        throw new FormatException();
                }
                catch (Exception) { netReplay = null; NetNotice("回放数据不完整，无法播放",true); return; }
                if (link.Room != null) NetSend("leave");
                else NetPlayReplay();
                return;
            }
            if (op == "leave" && netReplay != null) { NetPlayReplay(); return; }
            if (op == "friend" || op == "unfriend" || op == "invite")
            {
                netFriend = "";
                NetNotice(op == "invite" ? "邀请已发送" : op == "unfriend" ? "已更新联系人" : "好友关系已更新");
                netRepaint = true;
            }
            if (op == "read")
            {
                netNotice = null;
                if (netTab == HubTab.Notice) NetShow(HubTab.Messages);
            }

            if(op=="nation"&&MySlot!=null)
            {
                netFaction=MySlot.faction;
                NetShow(HubTab.Room);
                NetNotice("出战国家已更新，请重新准备");
            }
            if(op=="ally"||op=="allyAccept"||op=="allyDecline"||op=="allyWithdraw"||op=="allyLeave")
            {
                string msg=op=="ally"?"结盟邀请已发送":op=="allyAccept"?"已结盟，请重新准备":
                    op=="allyDecline"?"已婉拒邀请":op=="allyWithdraw"?"已撤回邀请":"已退出同盟，请重新准备";
                NetNotice(msg);
            }
            var room = link.Room;
            if(NetChoosing&&!SelectionValid())
            {
                if(room==null||room.phase=="waiting")
                {
                    NetHome();NetNotice("席位有变动，请重新选择国家",true);
                }
            }
            if (room == null)
            {
                if (ScreenPage == Page.Room || ScreenPage == Page.Load || op == "leave" || Game != null && Game.Network)
                {
                    if (Game != null) Port();
                    netMatch = "";
                    NetHome();
                    if (op != "leave") NetNotice("房间已关闭或你已被移出，请查看消息",true);
                }
            }
            else if (room.phase == "waiting" || room.phase == "void" || room.phase == "finished")
            {
                bool result = Game != null && Game.Network && room.phase == "finished" && netMatch == room.matchId;
                if (!result && (ScreenPage == Page.Load || ScreenPage == Page.Lobby || ScreenPage == Page.Profile ||
                    Game != null && Game.Network || op == "slot" || op == "kick" || op == "config" || op == "cancel" || op == "rematch"))
                {
                    if (Game != null) Port();
                    netMatch = "";
                    NetShow(HubTab.Room);
                    if (!string.IsNullOrEmpty(room.reason))
                        NetNotice(room.reason,room.phase == "void" || room.reason.Contains("超时") || room.reason.Contains("失败"));
                }
                if (result && !Game.Over && !link.AwaitResult(netMatch,Game.Self,Game.View))
                {
                    Port();
                    netMatch = "";
                    NetShow(HubTab.Room);
                    NetNotice("已返回房间，请在个人战绩中确认结算。",true);
                }
            }
            else if (Game == null && ScreenPage != Page.Load && ScreenPage != Page.Confirm)
            {
                netTab = HubTab.Room;
                Open(Page.Load);
            }

            string sig = JsonUtility.ToJson(room ?? new Room());
            if (NetScreen && link.Player != null)
            {
                sig += JsonUtility.ToJson(link.Player) + JsonUtility.ToJson(link.Policy);
                foreach(var offer in link.Alliances)if(offer!=null)sig+=JsonUtility.ToJson(offer);
                if (netTab == HubTab.Crew || netTab == HubTab.Messages || netTab == HubTab.Browse || netTab == HubTab.Record)
                {
                    foreach (var f in link.Friends) sig += JsonUtility.ToJson(f);
                    foreach (var n in link.Notices) sig += n.id;
                    if (netTab == HubTab.Browse) foreach (var item in link.Available) sig += JsonUtility.ToJson(item);
                    if (netTab == HubTab.Record) foreach (var h in link.History) sig += h.matchId;
                }
            }
            if (sig != netSignature || !background)
            {
                netSignature = sig;
                if (ScreenPage != Page.Load) netRepaint = true;
            }
        }

        void NetPlayReplay()
        {
            var data = netReplay;
            netReplay = null;
            try
            {
                var replay = new Battle(data);
                netMatch = "";
                Begin(replay);
                fromHub=true;dirty=true;
            }
            catch (Exception)
            {
                if (Game != null) Port();
                NetHome();
                NetNotice("无法播放该版本的回放，请更新客户端",true);
            }
        }

        void NetReceive(Snapshot state)
        {
            if (!NetActive) return;
            bool watching=Game!=null && Game.WatchingTeam && netMatch==link.MatchId && Game.Self==state.seat;
            if (Game == null || !Game.Network || netMatch != link.MatchId || Game.Self != state.seat)
            {
                netConfirmed = false;
                netMatch = link.MatchId;
                netLastRecovery = false;
                link.Trace?.StartFirstFrame(link.Room.map);
                var profile=link.Trace?.StartLoad(link.Room.map,"enter");
                var game=new Battle(state,link.Dispatch);
                profile?.Mark("snapshot");
                if(profile!=null)link.Trace.Activation=profile;
                try { Begin(game);profile?.Mark("entered");link.Trace?.Phase("begin-return"); }
                finally { if(profile!=null)link.Trace.Activation=null; }
            }
            else Game.Receive(state);
            if (!watching && Game.WatchingTeam) NetBeganWatching();
            if (Game.WatchingTeam) NetWatchPings(state);
        }

        partial void NetworkFrame()
        {
            if (link == null) return;
            bool active = NetActive;
            link.Browse = ScreenPage == Page.Lobby && netTab == HubTab.Browse;
            link.PumpFrame(active && ScreenPage != Page.Login,true);
            if(returningToPlatform)return;
            var warming=NetActive&&link.SignedIn&&Game==null&&link.Joinable&&!link.AddressBlocked&&
                !link.Presented&&string.IsNullOrEmpty(link.MatchId)?link.Room.matchId:null;
            if(!string.IsNullOrEmpty(warming)&&netPrefetch!=warming)Island.PrefetchCoast(link.Room.map);
            netPrefetch=warming;
            if(NetActive&&link.Joinable&&!link.AddressBlocked&&!link.Presented&&Game==null&&
               !string.IsNullOrEmpty(link.MatchId)&&link.MatchId==link.Room.matchId)
                Fleet.Prepare(link.MatchId,link.Room.map,link.Trace);
            else Fleet.CancelPreparation();
            if (!NetActive) return;
            if (ScreenPage != Page.Confirm && netConfirmed) netConfirmed = false;
            if (netRepaint && !picker && (NetScreen || ScreenPage == Page.Result) && ScreenPage != Page.Load &&
                ScreenPage != Page.Login && !NetChoosing && !netConfirmed)
            {
                var selection = EventSystem.current?.currentSelectedGameObject;
                var field = selection ? selection.GetComponentInParent<TMP_InputField>() : null;
                if (!field || !field.isFocused)
                {
                    netRepaint = false;
                    Open(ScreenPage);
                }
            }
            if (NetScreen&&!NetChoosing&&!picker) NetFieldFrame();
            if (ScreenPage == Page.Load) NetUpdateLoad();
            if (NetScreen && netStatusText) NetUpdateNotice();
            if (Game != null && Game.Network)
            {
                if (ScreenPage == Page.Pause) NetPauseControl();
                if (ScreenPage == Page.Result) NetSettleStatus();
            }
            if (ScreenPage == Page.Board && Game != null && Game.Network)
            {
                if (netHudRoot != ui.Base || !netSignal)
                {
                    netHudRoot = ui.Base;
                    netMeter = ui.Area("Network status",0,0,0,28);
                    var previous = ui.In(netMeter);
                    netMeterPlate = ui.Fill(0,0,0,28,Fade(Ink,.92f));
                    for (int i=0;i<3;i++) netMeterBars[i]=ui.Fill(9+i*6,16-4*i,3,4+4*i,Mint);
                    netSignal = ui.Mid("",29,0,220,28,14,Mint);
                    netSignal.enableAutoSizing = true;
                    netSignal.fontSizeMax = 14 * ui.TextSize;
                    netSignal.fontSizeMin = 12;
                    ui.In(previous);
                    netHudUpdate = 0;
                }
                if (Time.unscaledTime >= netHudUpdate || netLastRecovery != link.WaitingForControl)
                {
                    netHudUpdate = Time.unscaledTime + .24f;
                    bool fault = link.WaitingForControl;
                    NetRecoveryView(fault);
                    bool slow = link.Recovering || link.Milliseconds > 300;
                    int bars = fault ? 0 : slow ? 1 : link.Milliseconds > 135 ? 2 : 3;
                    netSignal.color = fault ? Danger : slow ? Amber : Mint;
                    for (int i=0;i<3;i++) netMeterBars[i].color = i<bars || fault ? netSignal.color : Steel;
                    netSignal.text = link.ReadingResult ? "已结束  ·  正在同步战报" :
                        fault ? "正在恢复连接  ·  已等 " + link.QuietSeconds + " 秒" :
                        "节点 " + link.Room?.nodeId + "   ·   " + link.Milliseconds + " ms" +
                        (link.Pending > 0 ? "   ·   待确认 " + link.Pending : "");
                    // Keep the center clear for order feedback and alerts. Neither
                    // the status plate nor its labels intercept battlefield input.
                    float width = Mathf.Clamp(Mathf.Ceil(netSignal.preferredWidth)+41,149,258);
                    BridgeUI.Layout(netMeter,W-width-(Desktop?14:18),Desktop?60:74,width,28);
                    netMeterPlate.rectTransform.sizeDelta = new Vector2(width,28);
                    netSignal.rectTransform.sizeDelta = new Vector2(width-35,28);
                }
            }
        }

        partial void NetworkPage()
        {
            NetBeginFields();
            netRepaint = false;
            netStatusText = null;
            if (ScreenPage == Page.Login) { NetAccountPage(); return; }
            if (ScreenPage == Page.Load) { NetLoadPage(); return; }
            if (link.Player == null) { NetAccountPage(); return; }
            if (netTab == HubTab.Edit || netTab == HubTab.Create) NetConfigure();
            else if (netTab == HubTab.Slot) NetSeatPage();
            else if (netTab == HubTab.Treaty && link.Room?.phase=="waiting" && link.Room.freeAlliance) NetTreaty();
            else if (netTab == HubTab.Join) NetJoinPage();
            else if (netTab == HubTab.Bulletin) NetBulletin();
            else if (netTab == HubTab.Record) NetRecords();
            else if (netTab == HubTab.Crew || netTab == HubTab.Messages || netTab == HubTab.Notice) NetContacts();
            else if (link.Room != null) NetRoomPage();
            else NetBrowse();
        }

        partial void NetworkResult()
        {
            netRepaint = false;
            float x = (W-1000)/2+38, y = (H-622)/2+533;
            if (!link.Final)
            {
                NetSettlePanel(x,y);
                return;
            }
            ui.Button("返回大厅",x,y,235,58,()=>NetSend("leave"),Deck,Text,Mark.Home);
            if (link.Room.phase == "finished")
                ui.Button("离房并回放",x+249,y,250,58,()=>NetSend("replay",new LobbyRequest {matchId=link.Room.matchId}),Deck,Text,Mark.Replay);
            if (link.Host) ui.Primary("原班再战",x+658,y,266,58,()=>NetSend("rematch"),Mark.Play);
            else ui.Mid("等待房主发起再战",x+563,y,361,58,18,Muted);
        }
    }
}
