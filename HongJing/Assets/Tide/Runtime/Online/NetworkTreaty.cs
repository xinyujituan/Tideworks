using System;
using Tide.Net;
using Tide.Sim;
using TMPro;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        void NetPickNation()
        {
            if(link.Room!=null||Game!=null)return;
            PickCountry(netFaction,"选择出战国家",id=>{netFaction=id;Open(Page.Lobby);});
        }

        void NetMyNation()
        {
            var r=link.Room;
            var mine=MySlot;
            if(mine==null||r==null||r.phase!="waiting"||r.quick||Game!=null)return;
            PickCountry(mine.faction,"选择出战国家",id=>{
                Open(Page.Room);
                if(id==mine.faction)return;
                NetSend("nation",new LobbyRequest{room=r.id,revision=r.revision,faction=id});
            });
        }

        static int AlliesIn(Room room,int team)
        {
            int count=0;
            foreach(var s in room.slots)if(Taken(s)&&s.team==team)count++;
            return count;
        }

        void NetTreaty()
        {
            var r=link.Room;
            var mine=MySlot;
            if(mine==null||r.phase!="waiting"||!r.freeAlliance||r.quick||Game!=null)
            {
                var box=Sheet("阵容已变化","请返回房间确认",650,257,NetHome);
                ui.Primary("返回房间",box.x+41,box.y+146,568,56,NetHome,Mark.Back);
                return;
            }
            var origin=Sheet("战前结盟","房号 "+r.id+"   /   开战后不可调整",1016,702,NetHome);
            float x=origin.x+29,y=origin.y+103;
            int count=AlliesIn(r,mine.team);
            void Change(string op,string other="",string invitation="")
            {
                if(link.Room?.phase!="waiting"||link.Room?.id!=r.id||link.Room?.revision!=r.revision)
                {NetHome();NetNotice("阵容已更新，请重新选择盟友",true);return;}
                NetSend(op,new LobbyRequest{room=r.id,revision=r.revision,target=other,allianceId=invitation});
            }
            CommandArt.Icon(ui.Pane,44,x,y-5,40);
            ui.Label("第 "+(mine.team+1)+" 盟   /   "+count+" 席",x+48,y,209,32,20,Mint,TextAlignmentOptions.MidlineLeft,true);
            ui.Label("盟友共享视野与胜负。结盟或退出后，全员重新准备。",x+264,y,694,32,16,Muted,TextAlignmentOptions.MidlineRight);
            int i=0;
            foreach(var s in r.slots)
            {
                if(!Taken(s))continue;
                float b=y+45+54*i++;
                bool own=s.ai==0&&s.id==mine.id;
                bool same=mine.team==s.team;
                bool isAI=s.ai!=0;
                string name=isAI?LevelNames[s.ai]+"电脑":s.name;
                ui.Fill(x,b,958,49,own?C(0x214650):Deck);
                ui.Fill(x,b,5,49,NetTeam(s.team));
                ui.Mid((s.slot+1).ToString("00"),x+10,b,52,49,15,Muted);
                Flag(s.faction,x+70,b+9,45,31);
                ui.Label(Catalog.Factions[s.faction],x+128,b,88,49,17,Text);
                if(isAI)CommandArt.Icon(ui.Pane,22,x+221,b+7,35);
                else NetBadge(s.id,x+221,b+7,35);
                NetName(name,x+264,b,194,49,17,own?Mint:Text);
                ui.Mid((s.team+1)+" 盟",x+465,b,85,49,17,NetTeam(s.team),true);
                ui.Label(own?"我方":same?"盟友":isAI?"电脑":!s.online?"离线":"对手",x+572,b,87,49,16,same?Mint:Muted);
                if(own||same||isAI)
                {
                    ui.Label(isAI?"由房主调整分队":own?"当前席位":"共同作战",x+661,b,282,49,16,Muted,TextAlignmentOptions.MidlineRight);
                    continue;
                }
                var incoming=Array.Find(link.Alliances,a=>a!=null&&a.from==s.id&&a.to==mine.id);
                var outgoing=Array.Find(link.Alliances,a=>a!=null&&a.to==s.id&&a.from==mine.id);
                if(incoming!=null)
                {
                    ui.Button("拒绝",x+663,b+2,111,45,()=>Change("allyDecline","",incoming.id),Navy,Text,Mark.Cross,16).name="Btn·拒绝"+s.slot;
                    ui.Button("接受邀请",x+783,b+2,169,45,()=>Change("allyAccept","",incoming.id),Mint,Ink,Mark.Check,17,true).name="Btn·接受"+s.slot;
                }
                else if(outgoing!=null)
                    ui.Button("撤回邀请",x+741,b+2,211,45,()=>Change("allyWithdraw","",outgoing.id),Steel,Amber,Mark.Back,17).name="Btn·撤回"+s.slot;
                else if(AlliesIn(r,s.team)>1)
                    ui.Label("已有盟友",x+680,b,263,49,16,Muted,TextAlignmentOptions.MidlineRight);
                else
                    ui.Button("邀请结盟",x+741,b+2,211,45,s.online?()=>Change("ally",s.id):null,Steel,Mint,Mark.AddSquad,17,true).name="Btn·邀请结盟"+s.slot;
            }
            if(i==1)
            {
                CommandArt.Icon(ui.Pane,8,x+431,y+163,96);
                ui.Mid("等待玩家加入。邀请结盟后，对方同意才会成为盟友。",x,y+267,958,70,18,Muted);
            }
            else if(i<=6)ui.Wrap("已结盟的玩家可继续邀请单独作战的玩家。要更换盟友，请先退出当前同盟。开局时至少保留两个对立的同盟。",x+4,y+57+54*i,947,63,16,Muted);
            NetStatusLine(x,y+483,958);
            ui.Button("退出同盟",x,y+521,218,54,count>1?()=>NetAsk("退出当前同盟并单独作战？所有玩家需要重新准备。",()=>Change("allyLeave")):null,Deck,Danger,Mark.RemoveSquad);
            ui.Primary("返回房间",x+633,y+521,325,54,NetHome,Mark.Back);
        }
    }
}
