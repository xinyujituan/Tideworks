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
        void NetContacts()
        {
            bool messages=netTab!=HubTab.Crew;
            bool inRoom=link.Room!=null;
            var o=Sheet(messages?"消息中心":"好友与邀请",inRoom?"房间 "+link.Room.id:"联机大厅",962,665,NetworkBack);
            float x=o.x+29,y=o.y+103;
            if(netTab==HubTab.Notice && netNotice!=null)
            {
                var n=netNotice;
                ui.Label("收到于 "+LocalDate(n.at),x,y,900,39,16,Muted);
                int from=netPanelIndex*420;
                ui.Wrap(n.text.Substring(from,Math.Min(420,n.text.Length-from)),x,y+54,884,290,17,Text);
                if (netPanelIndex>0) ui.Button("上页",x,y+356,124,43,()=>{netPanelIndex--;Open(ScreenPage);},Deck,Text,Mark.Previous,16);
                if (from+420<n.text.Length) ui.Button("下页",x+137,y+356,124,43,()=>{netPanelIndex++;Open(ScreenPage);},Deck,Text,Mark.Next,16);
                NetStatusLine(x,y+408,886);
                ui.Button("返回消息",x,y+470,216,54,()=>NetShow(HubTab.Messages),Deck,Text,Mark.Back);
                ui.Button("标为已读",x+232,y+470,244,54,()=>NetSend("read",new LobbyRequest{target=n.id}),Deck,Mint,Mark.Check);
                if (!string.IsNullOrEmpty(n.room))
                {
                    if (!inRoom) ui.Primary("接受邀请",x+613,y+470,281,54,()=>NetJoin(n.room),Mark.Network);
                    else ui.Label(n.room==link.Room.id?"已在这间房":"离开当前房间后可接受邀请",
                        x+488,y+470,406,54,16,Muted,TextAlignmentOptions.MidlineRight);
                }
                return;
            }
            ui.Button("好友 "+link.Friends.Length,x,y,178,46,()=>NetShow(HubTab.Crew),messages?Deck:Mint,messages?Text:Ink,Mark.Group,16);
            ui.Button("未读 "+link.Notices.Length,x+187,y,178,46,()=>NetShow(HubTab.Messages),messages?Mint:Deck,messages?Ink:Text,Mark.Signal,16);
            if (!messages)
            {
                NetField("friend",netFriend,"游戏账号或玩家 ID",x+388,y,334,32,s=>netFriend=s);
                ui.Button("添加好友",x+736,y,166,48,()=>{
                    if(string.IsNullOrWhiteSpace(netFriend)){NetNotice("请填写要添加的账号",true);return;}
                    NetSend("friend",new LobbyRequest{target=netFriend.Trim()});
                },Steel,Mint,Mark.AddSquad,16);
            }
            else ui.Label("接收系统通知、申诉回复和入房邀请",x+376,y,524,46,16,Muted,TextAlignmentOptions.MidlineRight);
            int count=messages?link.Notices.Length:link.Friends.Length;
            NetPager(count,6,x+542,y+476,360,NetTurn);
            if(count==0)
            {
                CommandArt.Icon(ui.Pane,messages?38:6,x+408,y+123,88);
                ui.Mid(messages?"暂无未读消息":"还没有好友",x,y+217,904,61,24,Text);
                ui.Mid(messages?"收到的新通知会在这里显示":"填写朋友的账号，双方同意后就能互相邀请",x,y+276,904,61,17,Muted);
            }
            for(int i=0;i<6 && netIndex*6+i<count;i++)
            {
                float top=y+68+i*59;
                int index=netIndex*6+i;
                ui.Fill(x,top,902,53,i%2==0?Deck:Fade(Steel,.4f));
                if(messages)
                {
                    var n=link.Notices[index];
                    bool invitation=!string.IsNullOrEmpty(n.room);
                    CommandArt.Icon(ui.Pane,invitation?6:38,x+9,top+8,37);
                    ui.Label(invitation?"房间邀请":"系统消息",x+51,top,77,53,16,Mint);
                    ui.Label(n.text,x+131,top,451,53,17,Text);
                    ui.Label(LocalDate(n.at),x+595,top,166,53,15,Muted);
                    ui.Button("查看",x+765,top+4,130,45,()=>{netNotice=n;NetShow(HubTab.Notice);},Steel,Text,Mark.Arrow,16);
                }
                else
                {
                    var f=link.Friends[index];
                    NetBadge(f.id,x+13,top+9,35);
                    NetName(f.name,x+58,top,260,53,18,Text);
                    ui.Label(f.status=="received"?"申请加你为好友":f.status=="sent"?"等待对方确认":f.online?"在线":"离线",
                        x+332,top,201,53,16,f.status=="received"?Amber:f.online?Mint:Muted);
                    if (f.status=="received")
                        ui.Button("同意",x+544,top+4,163,45,()=>NetSend("friend",new LobbyRequest{target=f.id}),Steel,Mint,Mark.Check,16);
                    else if (f.status=="friend" && inRoom && link.Room.phase=="waiting" && !link.Room.quick)
                    {
                        if (Array.Exists(link.Room.slots,s=>s.id==f.id && s.ai==0))
                            ui.Mid("已在房间",x+544,top,163,53,16,Muted);
                        else if (!Array.Exists(link.Room.slots,s=>!s.closed && !Taken(s)))
                            ui.Mid("房间已满",x+544,top,163,53,16,Muted);
                        else ui.Button("邀请入房",x+544,top+4,163,45,()=>NetSend("invite",new LobbyRequest{target=f.id}),Steel,Mint,Mark.Network,16);
                    }
                    string action=f.status=="received"?"拒绝":f.status=="sent"?"撤回":"删除好友";
                    ui.Button(action,x+718,top+4,175,45,()=>NetAsk("确认"+action+" · "+f.name+"？",
                        ()=>NetSend("unfriend",new LobbyRequest{target=f.id})),Navy,Muted,Mark.Cross,16);
                }
            }
            NetStatusLine(x,y+424,890);
            ui.Button(inRoom?"返回房间":"返回大厅",x,y+476,214,47,NetHome,Deck,Text,Mark.Back,17);
        }

        void NetRecords()
        {
            var o=Sheet("个人战绩","联机账号    /    最近 100 局",1050,677,NetworkBack);
            float x=o.x+28,y=o.y+106;
            var p=link.Player;
            ui.Fill(x,y,296,530,Ink);
            NetBadge(p.id,x+18,y+15,44);
            NetName(p.name,x+73,y+8,208,55,23,Text,true);
            NetName(p.account,x+18,y+63,259,41,16,Muted);
            ui.Button("复制玩家 ID",x+18,y+111,259,46,()=>{
                GUIUtility.systemCopyBuffer=p.id;NetNotice("玩家 ID 已复制");
            },Deck,Mint,Mark.Book,16);
            ui.Fill(x+18,y+181,259,1,Line);
            CommandArt.Icon(ui.Pane,29,x+18,y+196,42);
            ui.Label("联机对局",x+67,y+194,94,47,16,Muted);
            ui.Label(p.games+" 局",x+161,y+194,117,47,22,Text,TextAlignmentOptions.MidlineRight,true);
            ui.Label(p.wins+" 胜    "+p.draws+" 平    "+p.losses+" 负",x+18,y+242,258,40,17,Mint);
            ui.Label("胜率    "+(p.games==0?"—":(100f*p.wins/p.games).ToString("0.0")+" %"),x+18,y+284,258,40,17,Muted);
            if(p.games>0)
            {
                float wins=259f*p.wins/p.games,draws=259f*p.draws/p.games;
                ui.Fill(x+18,y+328,259,6,Danger);
                if(wins>0)ui.Fill(x+18,y+328,wins,6,Mint);
                if(draws>0)ui.Fill(x+18+wins,y+328,draws,6,Muted);
            }
            ui.Fill(x+18,y+351,259,1,Line);
            ui.Label("昵称    /    最多 16 个字符",x+18,y+354,259,32,15,Muted);
            NetField("alias",netAlias,"新昵称",x+18,y+389,259,16,s=>netAlias=s);
            ui.Button("保存昵称",x+18,y+454,259,53,()=>NetSend("rename",new LobbyRequest{name=netAlias.Trim()}),Deck,Mint,Mark.Check,17);

            x+=321;
            ui.Label("日期与目标",x+13,y,168,40,16,Muted);
            ui.Label("地图与房号",x+202,y,204,40,16,Muted);
            ui.Label("结果 · 我方在前",x+374,y,132,40,15,Muted);
            ui.Label("局长",x+508,y,95,40,16,Muted);
            ui.Mid("回放",x+599,y,67,40,16,Muted);
            NetPager(link.History.Length,6,x+319,y+415,348,NetTurn);
            for(int i=0;i<6 && netIndex*6+i<link.History.Length;i++)
            {
                var h=link.History[netIndex*6+i];
                float top=y+47+i*59;
                ui.Fill(x,top,669,54,i%2==0?Deck:Fade(Steel,.43f));
                ui.Fill(x,top,4,54,h.result=="win"?Mint:h.result=="draw"?Muted:Danger);
                ui.Label(LocalDate(h.at),x+13,top+1,183,29,16,Text);
                ui.Label(VictoryName(h.victory),x+13,top+27,183,23,14,Muted);
                if((uint)h.faction<Nations.Count)
                {
                    Flag(h.faction,x+202,top+6,29,20);
                    ui.Label(NetMapName(h.map),x+238,top+1,124,29,16,Text);
                }
                else ui.Label(NetMapName(h.map),x+202,top+1,165,29,17,Text);
                ui.Label((h.freeAlliance?"盟战 ":"房号 ")+h.room,x+202,top+27,165,23,14,Muted);
                string score=NetRecordScore(h);
                ui.Label(h.result=="win"?"胜利":h.result=="draw"?"平局":"失守",x+374,top,128,score==""?54:29,16,
                    h.result=="win"?Mint:h.result=="draw"?Muted:Danger);
                if(score!="") ui.Label(score,x+374,top+27,128,23,15,Text);
                ui.Label(TimeLabel(h.ticks),x+508,top,83,54,15,Text);
                ui.Button("",x+604,top+4,57,46,()=>NetSend("replay",new LobbyRequest{matchId=h.matchId}),Steel,Mint,Mark.Replay,16);
            }
            if(link.History.Length==0)
            {
                CommandArt.Icon(ui.Pane,37,x+282,y+110,105);
                ui.Mid("完成联机对局后可在这里观看回放",x,y+221,669,66,18,Muted);
            }
            NetStatusLine(x,y+472,378);
            ui.Button("刷新",x,y+415,158,45,()=>NetSend("history"),Deck,Text,Mark.Loop,16);
            ui.Primary("返回大厅",x+414,y+472,256,56,NetHome,Mark.Back);
        }
    }
}
