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
        static readonly int[] NetInsignia = {44,14,24,2,25,17,42,13};

        // Only the public player ID participates. The symbol is stable after
        // renames and across processes, unlike string.GetHashCode().
        void NetBadge(string id,float x,float y,float size)
        {
            uint hash=2166136261u;
            foreach(char c in id??"") hash=unchecked((hash^c)*16777619u);
            int mark=NetInsignia[(int)((hash>>16)%NetInsignia.Length)];
            Color tint=((hash>>8)&3u) switch {
                0=>Mint, 1=>Amber, 2=>C(0x9FC5FF), _=>C(0xD7BFFF)
            };
            ui.Fill(x,y,size,size,Color.Lerp(Ink,tint,.14f),false,"PlayerBadge");
            ui.Fill(x,y+size-2,size,2,tint);
            CommandArt.Icon(ui.Pane,mark,x+1,y,size-2);
        }

        void NetName(string value,float x,float y,float width,float height,float size,Color tint,bool bold=false)
        {
            var label=ui.Label(value,x,y,width,height,size,tint,TextAlignmentOptions.MidlineLeft,bold);
            label.textWrappingMode=TextWrappingModes.Normal;
            label.fontSizeMin=Mathf.Min(13,label.fontSizeMax);
        }

        TMP_InputField NetField(string key,string value,string hint,float x,float y,float w,int limit,
            Action<string> set,bool password=false)
        {
            var field = ui.Field("Net·"+key,value,hint,x,y,w,48,password,limit);
            field.onValueChanged.AddListener(s=>set(s));
            NetRegisterField(field,key);
            return field;
        }

        void NetStatusLine(float x,float y,float width)
        {
            netStatusText = ui.Label(netStatus,x,y,width,38,16,netDanger ? Danger : Mint);
            NetFit(netStatusText,13);
        }

        void NetAccountPage()
        {
            var o = Sheet("联机大厅","客户端 "+Online.Version+"    /    独立联机账号",968,652,NetworkBack);
            float x=o.x+32, y=o.y+107;
            ui.Fill(x,y,338,504,Ink);
            CommandArt.Icon(ui.Pane,39,x+17,y+20,66);
            ui.Label("跨端指挥",x+89,y+30,235,47,26,Text,TextAlignmentOptions.MidlineLeft,true);
            ui.Wrap("在其他设备登录将替换旧会话。已有房间或对局会随账号恢复。",x+26,y+111,286,91,18,Text);
            ui.Fill(x+26,y+207,282,1,Line);
            ui.Wrap("本机测试默认连接 127.0.0.1。其他设备需使用受信任的 HTTPS 大厅地址。",x+26,y+233,288,100,16,Muted);
            ui.Wrap("断线后保留席位 120 秒。离线遭遇战不影响联机战绩。",x+26,y+340,288,85,16,Muted);
            ui.Button("返回主菜单",x+24,y+433,290,49,NetworkBack,Deck,Text,Mark.Back,17);
            x+=372;
            string[] tabs = {"账号登录","新建账号","提交申诉"};
            for (int i=0;i<3;i++)
            {
                int j=i;
                ui.Button(tabs[j],x+j*179,y,171,46,()=>{
                    if (link.Busy) return;
                    netAuth=j;netStatus="";netSecret="";Open(Page.Login);
                },j==netAuth?Mint:Deck,j==netAuth?Ink:Text,j==0?Mark.Lock:j==1?Mark.AddSquad:Mark.Signal,17,j==netAuth);
            }
            ui.Label("大厅地址",x,y+65,120,48,17,Muted);
            var endpoint = NetField("url",netUrl,"https://…",x+111,y+65,418,240,s=>netUrl=s.Trim());
            endpoint.keyboardType=TouchScreenKeyboardType.URL;
            ui.Label("游戏账号",x,y+126,120,48,17,Muted);
            NetField("account",netAccount,"3–32 位英文、数字或下划线",x+111,y+126,418,32,s=>netAccount=s.Trim());
            ui.Label("密码",x,y+187,120,48,17,Muted);
            NetField("password",netSecret,"8–128 个字符",x+111,y+187,418,128,s=>netSecret=s,true);
            if (netAuth == 1)
            {
                ui.Label("昵称",x,y+248,120,48,17,Muted);
                NetField("nickname",netNickname,"1–16 个字符",x+111,y+248,418,16,s=>netNickname=s);
            }
            else if (netAuth == 2)
            {
                ui.Label("申诉内容",x,y+248,120,48,17,Muted);
                NetField("appeal",netAppeal,"请简述需要核查的问题",x+111,y+248,418,350,s=>netAppeal=s);
            }
            else if (netRemember && netShowSaved)
            {
                ui.Button("恢复上次登录会话",x,y+248,529,48,NetResumeSaved,Steel,Mint,Mark.Loop,17);
            }
            else ui.Wrap(Desktop ? "首次使用请选择「新建账号」。Tab 切换输入框，密码栏按 Enter 登录。" :
                "首次使用请选择「新建账号」。登录后可创建房间、添加好友或快速匹配。",x,y+255,526,58,16,Muted);

            if (netAuth != 2 && SessionVault.Supported && !link.IsCheck)
            {
                ui.Button(netRemember ? "在此设备上保留登录" : "仅这次登录",x,y+315,267,47,
                    NetRememberChoice,Deck,netRemember?Mint:Muted,
                    netRemember?Mark.Check:Mark.Cross,16);
                ui.Label(netRemember?"仅在本机加密保存会话":"本次不保存，保留原记录",x+286,y+315,244,47,15,Muted);
            }
            else ui.Label(netAuth==2 ? "申诉须核实账号和密码" : "会话将在关闭游戏后清除",x,y+315,529,47,16,Muted);
            NetStatusLine(x,y+374,529);
            ui.Primary(netAuth==1 ? "创建并登录" : netAuth==2 ? "发送申诉" : "进入大厅",
                x,y+432,529,55,NetAuthenticate,Mark.Arrow);
        }

        void NetAuthenticate()
        {
            if (link.Busy) return;
            if (netAccount.Length < 3 || netSecret.Length < 8) { NetNotice("请检查游戏账号与密码长度",true); return; }
            if (netAuth == 1 && string.IsNullOrWhiteSpace(netNickname)) { NetNotice("请填写玩家昵称",true); return; }
            if (netAuth == 2 && string.IsNullOrWhiteSpace(netAppeal)) { NetNotice("请填写申诉内容",true); return; }
            if (!link.Contact(netUrl,false,netRemember)) { NetNotice("请输入 HTTPS 根地址，本机可用回环 HTTP",true); return; }
            string op = netAuth==1 ? "register" : netAuth==2 ? "appeal" : "login";
            var data = new LobbyRequest { account=netAccount,password=netSecret,name=netNickname.Trim(),
                text=netAuth==2 ? netAppeal.Trim() : Application.platform.ToString() };
            NetSend(op,data);
        }

        void NetPager(int count,int pageSize,float x,float y,float width,Action<int> redraw)
        {
            int pages=Math.Max(1,(count+pageSize-1)/pageSize);
            netIndex=Mathf.Clamp(netIndex,0,pages-1);
            if (pages == 1) return;
            ui.Button("上一页",x,y,114,45,netIndex>0 ? ()=>redraw(netIndex-1) : null,Deck,Text,Mark.Previous,16);
            ui.Mid((netIndex+1)+" / "+pages,x+115,y,width-230,45,16,Muted);
            ui.Button("下一页",x+width-114,y,114,45,netIndex+1<pages ? ()=>redraw(netIndex+1) : null,Deck,Text,Mark.Next,16);
        }
        void NetTurn(int i) { netIndex=i;Open(ScreenPage); }

        void NetConfirmLogout(bool stored,bool temporary)
        {
            if (link.Busy || !link.SignedIn || link.Room!=null) return;
            string prompt=stored ? "退出当前账号，并清除本次保存在这台设备上的登录记录？" :
                temporary ? "退出本次临时登录？此前保留的登录记录不会删除。" : "确认退出当前账号？";
            NetAsk(prompt,()=>NetSend("logout"));
        }

        void NetBrowse()
        {
            var o=Sheet("联机大厅","线上对局    /    版本 "+link.Policy.serverVersion,1060,694,NetworkBack);
            float x=o.x+28, y=o.y+106;
            var profile = link.Player;
            ui.Fill(x,y,266,541,Ink);
            NetBadge(profile.id,x+16,y+16,39);
            NetName(profile.name,x+65,y+8,190,52,21,Text,true);
            ui.Label("已战 "+profile.games+" 局    ·    胜 "+profile.wins+" 局",x+19,y+59,234,34,16,Muted);
            ui.Button("个人战绩",x+16,y+107,234,48,()=>{NetShow(HubTab.Record);NetSend("history");},Deck,Text,Mark.Book,17);
            ui.Button("好友  "+link.Friends.Length,x+16,y+166,234,48,()=>NetShow(HubTab.Crew),Deck,Text,Mark.Group,17);
            ui.Button("消息  "+link.Notices.Length,x+16,y+225,234,48,()=>NetShow(HubTab.Messages),
                Deck,link.Notices.Length>0?Amber:Text,Mark.Signal,17);
            ui.Fill(x+16,y+293,234,1,Line);
            CommandArt.Icon(ui.Pane,38,x+16,y+301,38);
            ui.Label("大厅公告",x+61,y+303,91,34,17,Mint);
            string notice=link.Policy.announcement;
            if (!string.IsNullOrEmpty(notice) || !string.IsNullOrEmpty(link.Policy.message))
                ui.Button("查看",x+155,y+297,95,44,()=>NetShow(HubTab.Bulletin),Deck,Mint,Mark.Arrow,15);
            if (string.IsNullOrEmpty(notice)) notice="当前暂无公告";
            if (!string.IsNullOrEmpty(link.Policy.message)) notice=link.Policy.message+"\n"+notice;
            ui.Wrap(notice,x+17,y+349,233,108,16,Text);
            ui.Button("退出登录",x+16,y+476,234,46,()=>
                NetConfirmLogout(link.Stored,SessionVault.Supported && !link.IsCheck && !netRemember),Deck,Muted,Mark.Exit,16);

            x+=291;
            ui.Primary("快速匹配",x,y,222,54,NetQuick,Mark.Play);
            ui.Button("创建房间",x+232,y,222,54,()=>NetBeginSettings(false),Steel,Text,Mark.Plus,18,true);
            ui.Button("凭码加入",x+464,y,246,54,()=>NetJoin(""),Steel,Text,Mark.Network,18,true);
            NetField("search",netFilter,Desktop?"房名或房号，按 Enter 查询":"查找公开房间或房号",x,y+71,310,32,s=>netFilter=s);
            ui.Button(netMapFilter<0 ? "全部地图" : NetMapName(netMapFilter),x+319,y+71,150,48,()=>{
                ChooseMap(netMapFilter,id=>{netMapFilter=id;NetFind();},true,true);
            },Deck,Text,Mark.Map,16);
            ui.Button("查询",x+478,y+71,98,48,NetFind,Deck,Mint,Mark.Eye,17);
            ui.Button("刷新",x+585,y+71,125,48,NetFind,Deck,Text,Mark.Loop,16);
            ui.Label("公开房间    /    "+link.Available.Length,x,y+127,207,40,16,Muted);
            ui.Button(NetRuleCaption,x+221,y+127,268,40,()=>{
                netNewVictory=(netNewVictory+1)%3;Open(ScreenPage);
            },Navy,Mint,Mark.Core,16);
            CountryButton(netFaction,x+498,y+125,212,44,NetPickNation);
            NetPager(link.Available.Length,5,x+367,y+493,343,NetTurn);
            if (link.Available.Length==0)
            {
                bool filtered=!string.IsNullOrEmpty(link.Search) || link.MapFilter>=0;
                CommandArt.Icon(ui.Pane,filtered?18:42,x+302,y+196,106);
                ui.Mid(filtered?"没有符合条件的公开房间":"暂无可加入的房间",x,y+307,710,51,24,Text);
                ui.Mid(filtered?"试试其他关键词和地图。私密房间请用「凭码加入」。":
                    "创建房间等候朋友，或快速匹配一位对手",x,y+364,710,41,17,Muted);
            }
            for (int i=0;i<5 && i+netIndex*5<link.Available.Length;i++)
            {
                var r=link.Available[i+netIndex*5];
                float ry=y+173+i*63;
                ui.Fill(x,ry,710,58,i%2==0?Deck:Fade(Steel,.43f));
                NetName(r.name,x+13,ry+1,238,34,17,Text);
                ui.Label("房号 "+r.id+(r.locked ? "    ·    有密码" : ""),x+13,ry+35,238,22,14,Muted);
                MapThumb(r.map,x+256,ry+6,46);
                ui.Label(NetMapName(r.map),x+312,ry+2,118,30,17,Text);
                ui.Label(VictoryName(r.victory),x+312,ry+31,118,23,14,r.victory==TideLine.Mode?Mint:Muted);
                int used=Array.FindAll(r.slots,Taken).Length;
                int capacity=Array.FindAll(r.slots,s=>!s.closed).Length;
                ui.Mid(used+" / "+capacity,x+431,ry+2,115,30,17,Text);
                ui.Mid(r.freeAlliance?"自由结盟":"预设分队",x+431,ry+31,115,23,14,r.freeAlliance?Mint:Muted);
                ui.Button(used>=capacity?"已满":"加入",x+559,ry+6,142,46,
                    used>=capacity ? null : ()=>NetJoin(r.id),Steel,Mint,r.locked?Mark.Lock:Mark.Arrow,17);
            }
            NetStatusLine(x,y+497,363);
        }

        void NetBulletin()
        {
            var o=Sheet("大厅公告","最低版本 "+link.Policy.minVersion,936,652,NetworkBack);
            float x=o.x+34,y=o.y+104;
            string body=link.Policy.announcement??"";
            if(!string.IsNullOrEmpty(link.Policy.message))body=link.Policy.message+"\n"+body;
            int pages=Math.Max(1,(body.Length+319)/320);
            netPanelIndex=Mathf.Clamp(netPanelIndex,0,pages-1);
            int start=netPanelIndex*320;
            ui.Wrap(body.Length==0?"当前暂无公告":body.Substring(start,Math.Min(320,body.Length-start)),
                x,y+12,854,387,18,Text);
            if (pages>1)
            {
                ui.Button("上页",x,y+449,123,52,netPanelIndex>0?()=>{netPanelIndex--;Open(ScreenPage);}:null,Deck,Text,Mark.Previous);
                ui.Mid((netPanelIndex+1)+" / "+pages,x+131,y+449,127,52,17,Muted);
                ui.Button("下页",x+265,y+449,123,52,netPanelIndex+1<pages?()=>{netPanelIndex++;Open(ScreenPage);}:null,Deck,Text,Mark.Next);
            }
            ui.Primary("返回大厅",x+599,y+449,266,52,NetworkBack,Mark.Back);
        }

        void NetFind()
        {
            link.Search=netFilter.Trim();
            link.MapFilter=netMapFilter;
            netIndex=0;
            NetSend("list",new LobbyRequest{query=link.Search,map=link.MapFilter});
        }

        void NetJoin(string code)
        {
            netRoomCode=code;
            netRoomKey="";
            NetShow(HubTab.Join);
        }

        void NetJoinPage()
        {
            var o=Sheet("加入房间","房间号或私密邀请码",696,494,NetworkBack);
            float x=o.x+35, y=o.y+114;
            BriefingLabel("房间号",x,y,166);
            NetField("room",netRoomCode,"粘贴房间号或邀请码",x+166,y,458,16,s=>netRoomCode=s);
            BriefingLabel("房间密码",x,y+66,166);
            NetField("roomkey",netRoomKey,Desktop?"没有密码可留空，按 Enter 加入":"没有密码可留空",x+166,y+66,458,64,s=>netRoomKey=s,true);
            BriefingLabel("出战国家",x,y+132,208);
            CountryButton(netFaction,x+208,y+132,416,49,NetPickNation);
            ui.Label(Nations.Ability(netFaction),x+433,y+132,136,49,16,Mint,TextAlignmentOptions.MidlineRight);
            NetStatusLine(x,y+207,624);
            ui.Button("返回",x,y+278,223,55,NetworkBack,Deck,Text,Mark.Back);
            ui.Primary("加入房间",x+235,y+278,389,55,NetJoinCurrent,Mark.Arrow);
        }

        void NetJoinCurrent()
        {
            if (string.IsNullOrWhiteSpace(netRoomCode)) {NetNotice("请填写房间号",true);return;}
            NetSend("join",new LobbyRequest{room=netRoomCode.Trim().ToUpperInvariant(),password=netRoomKey,faction=netFaction});
        }
    }
}
