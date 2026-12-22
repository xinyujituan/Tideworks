#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Tide.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        IEnumerator PairSync(string label)
        {
            PairSignal(label+(pairHost?"-host":"-guest"));
            yield return PairUntil(label,()=>File.Exists(PairFile(label+(pairHost?"-guest":"-host"))),55);
        }

        IEnumerator PairLobbyChecks()
        {
            yield return PairSync("both-in-lobby");
            PairRequire(link.Room==null && link.Player.games==0 && link.Friends.Length==0,"empty-test-profile");
            yield return PairContacts();
            yield return PairLockedRoom();
            yield return PairPublicRoom();
            if(PairSnow) yield return PairChooseSnow();
            yield return PairQuickCancel();
            PairRequire(link.Player.games==0 && link.History.Length==0 && Game==null && link.Room==null,
                "no-score-before-first-game");
            yield return PairLogoutPrompts();
        }

        IEnumerator PairLogoutPrompts()
        {
            PairRequire(link.IsCheck && !link.Stored && !netRemember && link.SignedIn &&
                ScreenPage==Page.Lobby && netTab==HubTab.Browse,"logout-isolated-profile");
            string id=link.Player.id;
            // The ordinary button is real. The other two cases exercise only
            // the confirmation view. No saved session is read, written or erased.
            string[] labels={"normal","saved","temporary"};
            string[] messages={"确认退出当前账号？","退出当前账号，并清除本次保存在这台设备上的登录记录？",
                "退出本次临时登录？此前保留的登录记录不会删除。"};
            for(int i=0;i<labels.Length;i++)
            {
                if(i==0) yield return PairPress("退出登录");
                else NetConfirmLogout(i==1,i==2);
                yield return PairPicture("02j-logout-"+labels[i]);
                PairRequire(netConfirmed && ScreenPage==Page.Confirm &&
                    ui.Base.GetComponentsInChildren<TMPro.TextMeshProUGUI>()
                        .Any(t=>t.text==messages[i] && !t.isTextTruncated),"logout-message-"+labels[i]);
                yield return PairPress("取消");
                PairRequire(ScreenPage==Page.Lobby && netTab==HubTab.Browse && !netConfirmed &&
                    !link.Busy && link.SignedIn && link.Player.id==id && !link.Stored && !netRemember,
                    "logout-cancelled-"+labels[i]);
            }
        }

        IEnumerator PairContacts()
        {
            yield return PairPress("好友  0");
            if(pairHost)
            {
                yield return PairType("friend","qa_pair_"+pairRun.Substring(0,13)+"b");
                yield return PairPress("添加好友");
                yield return PairUntil("friend-requested",()=>!link.Busy && link.Friends.Any(f=>f.status=="sent" || f.status=="friend"));
            }
            else
            {
                yield return PairUntil("friend-received",()=>link.Friends.Any(f=>f.status=="received"));
                yield return PairPicture("02a-friend-request");
                yield return PairPress("同意");
            }
            yield return PairUntil("mutual-friend",()=>!link.Busy && link.Friends.Length==1 && link.Friends[0].status=="friend" &&
                link.Friends[0].name==(pairHost?"验收乙队":"验收甲队"));
            yield return PairPicture("02b-friends");
            pair.friendAccepted=true;
            yield return PairPress("返回大厅");
            yield return PairSync("friend-confirmed");
        }

        IEnumerator PairExitRoom()
        {
            yield return PairPress("离开房间");
            PairClick("确认");
            yield return PairUntil("left-waiting-room",()=>link.Room==null && ScreenPage==Page.Lobby && !link.Busy);
        }

        IEnumerator PairRoomSeat(int index)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            var choices=ui.Base.GetComponentsInChildren<Button>().Where(b=>b.name=="Btn·设置" ||
                b.name=="Btn·调整" || b.name=="Btn·开放").ToArray();
            PairRequire(link.Host && choices.Length==link.Room.slots.Length && index<choices.Length,"seat-button-"+index);
            PairPointer(choices[index].gameObject,"seat-"+index);
            PairRequire(netTab==HubTab.Slot && netPosition.slot==index,"seat-dialog-"+index);
        }

        IEnumerator PairSearchRoom(string id,bool visible)
        {
            PairSet("search",id);
            yield return PairPress("查询");
            yield return PairUntil(visible?"found-by-code":"private-list-hidden",()=>link.Search==id && !link.Busy &&
                (visible ? link.Available.Length==1 && link.Available[0].id==id : link.Available.Length==0));
        }

        IEnumerator PairLockedRoom()
        {
            const string variable="TIDE_QA_ROOM_PASS";
            string password=Environment.GetEnvironmentVariable(variable);
            Environment.SetEnvironmentVariable(variable,null);
            PairRequire(password!=null && password.Length==24 && password.All(Uri.IsHexDigit),"isolated-room-key");
            if(pairHost)
            {
                PairClick("创建房间");
                PairClick("公开房");
                PairSet("key",password);
                yield return PairPress("开设房间");
                yield return PairUntil("locked-room",()=>!link.Busy && link.Host && link.Room.hidden && link.Room.locked);
                PairSignal("invite-code",link.Room.id);
                yield return PairPress("邀请好友");
                yield return PairPress("邀请入房");
                yield return PairUntil("invite-sent",()=>!link.Busy && netStatus.Contains("邀请已发送"));
                yield return PairPress("返回房间");
            }
            else
            {
                yield return PairUntil("hidden-room-created",()=>File.Exists(PairFile("invite-code")));
                string id=File.ReadAllText(PairFile("invite-code"));
                yield return PairSearchRoom(id,false);
                yield return PairUntil("invitation-notice",()=>link.Notices.Any(n=>n.room==id));
                yield return PairPress("消息  "+link.Notices.Length);
                int pos=Array.FindIndex(link.Notices,n=>n.room==id);
                PairRequire(pos>=0 && pos<6,"invitation-index");
                ui.Base.GetComponentsInChildren<Button>().Where(b=>b.name=="Btn·查看").ElementAt(pos).onClick.Invoke();
                PairRequire(netNotice?.room==id,"invitation-details");
                yield return PairPicture("02c-invitation");
                yield return PairPress("接受邀请");
                PairRequire(netRoomCode==id && netRoomKey=="","invite-prefills-only-code");
                PairSet("roomkey","invalid");
                yield return PairPress("加入房间");
                yield return PairUntil("wrong-room-key-refused",()=>!link.Busy && link.Room==null && netDanger &&
                    netStatus.Contains("密码") && netRoomKey=="");
                yield return PairPicture("02d-password-required");
                PairSet("roomkey",password);
                yield return PairPress("加入房间");
            }
            password=null;
            yield return PairUntil("friends-joined-locked-room",()=>!link.Busy && link.Room!=null && link.Room.locked &&
                link.Room.hidden && link.Room.slots.Count(Taken)==2 && link.Room.slots.Any(s=>s.id==link.Friends[0].id));
            pair.invitationJoined=true;
            string room=link.Room.id;
            if(!pairHost)
            {
                yield return PairPress("准备");
                yield return PairUntil("guest-ready",()=>!link.Busy && MySlot?.ready==true);
                yield return PairPress("取消准备");
                yield return PairUntil("guest-unready",()=>!link.Busy && MySlot?.ready==false);
            }
            yield return PairSync("ready-cancelled");
            if(pairHost) yield return PairModifyRules();
            yield return PairUntil("rules-and-ai",()=>link.Room!=null && link.Room.id==room && link.Room.map==2 &&
                link.Room.limit==4 && link.Room.credits==1500 && link.Room.victory==1 && !link.Room.takeover &&
                link.Room.timeLimit==2700 && link.Room.slots[2].ai==2 && link.Room.slots[2].style==1 &&
                link.Room.slots[2].faction==1 && link.Room.slots[2].team==2 && !link.Room.slots[3].closed);
            pair.roomAdjusted=true;
            yield return PairPicture("02e-private-lineup");
            yield return PairSync("lineup-verified");
            if(pairHost) yield return PairExitRoom();
            else
            {
                yield return PairUntil("ownership-transferred",()=>link.Host && link.Room.id==room &&
                    link.Room.slots.Count(Taken)==2 && link.Room.slots[2].ai==2);
                yield return PairPicture("02f-transferred");
                yield return PairRoomSeat(2);
                yield return PairPress("移除电脑");
                yield return PairUntil("removed-ai",()=>!link.Busy && !Taken(link.Room.slots[2]));
                yield return PairExitRoom();
            }
            yield return PairSync("host-transfer-verified");
            pair.hostTransferred=true;
        }

        IEnumerator PairModifyRules()
        {
            yield return PairPress("修改房规");
            PairClick("选择地图");
            PairClick(MapData.Names[2]);
            PairRequire(netSettings.map==2&&!picker,"direct-map-edit");
            for(int i=0;i<8 && netSettings.credits!=1500;i++)
                PairClick(NetCreditsCaption);
            for(int i=0;i<3;i++)
            {
                PairClick(VictoryName(netSettings.victory));
                if(netSettings.victory==1)break;
            }
            PairClick("30 分钟");
            PairClick("电脑托管");
            yield return PairPicture("02d-rules");
            yield return PairPress("保存房规");
            yield return PairUntil("four-seats",()=>!link.Busy && link.Room.limit==4 && link.Room.credits==1500);
            yield return PairRoomSeat(3);
            for(int i=0;i<5 && !netPosition.closed;i++)
                PairClick(netPosition.ai==0?"空位":"电脑 · "+LevelNames[netPosition.ai]);
            yield return PairPress("保存席位");
            yield return PairUntil("closed-seat",()=>!link.Busy && link.Room.slots[3].closed);
            yield return PairRoomSeat(3);
            yield return PairPress("保存席位");
            yield return PairUntil("reopened-seat",()=>!link.Busy && !link.Room.slots[3].closed);
            yield return PairRoomSeat(2);
            PairClick("加入电脑");
            PairClick(StyleNames[netPosition.style]);
            PairClick((netPosition.team+1)+" 队");
            yield return PairPress(Catalog.Factions[netPosition.faction]);
            yield return PairPress(Catalog.Factions[1]);
            yield return PairPress("确认选择");
            yield return PairPicture("02d-ai");
            yield return PairPress("保存席位");
        }

        IEnumerator PairPublicRoom()
        {
            int expected=link.Policy.defaultCredits;
            PairRequire(expected>=300 && expected<=10000,"lobby-default-credits-received");
            if(pairHost)
            {
                PairClick("创建房间");
                yield return PairPress("自由结盟");
                PairRequire(netSettings.freeAlliance,"choose-free-alliances");
                int changed=expected==10000?5000:10000;
                for(int i=0;i<8 && netSettings.credits!=changed;i++) PairClick(NetCreditsCaption);
                PairRequire(netSettings.credits==changed,"public-nondefault-credits");
                yield return PairPress("开设房间");
                yield return PairUntil("public-room",()=>link.Host && !link.Room.hidden && !link.Room.locked &&
                    !link.Busy && link.Room.credits==changed);
                string id=link.Room.id;
                yield return PairPress("修改房规");
                PairClick(NetCreditsCaption);
                PairRequire(netSettings.credits==expected && NetCreditsCaption=="大厅默认 · "+expected,
                    "public-default-exact-value");
                yield return PairPicture("02g-default-credits");
                yield return PairPress("保存房规");
                yield return PairUntil("public-default-saved",()=>!link.Busy && link.Room?.id==id &&
                    link.Room.credits==expected && netTab==HubTab.Room);
                PairSignal("public-code",link.Room.id);
            }
            else
            {
                yield return PairUntil("public-code",()=>File.Exists(PairFile("public-code")));
                string id=File.ReadAllText(PairFile("public-code"));
                yield return PairSearchRoom(id,true);
                yield return PairPress("全部地图");
                yield return PairPress(MapData.Names[0]);
                yield return PairUntil("filtered-map",()=>!link.Busy && link.MapFilter==0 && link.Available.Length==1 && link.Available[0].id==id);
                yield return PairPicture("02g-public-search");
                yield return PairPress("加入");
                yield return PairPress("加入房间");
            }
            yield return PairUntil("joined-public",()=>!link.Busy && link.Room!=null && link.Room.slots.Count(Taken)==2);
            PairRequire(link.Room.credits==expected,"public-default-both-clients");
            yield return PairSync("public-lineup");
            yield return PairTreaty("02-treaty",true);
            if(pairHost)
            {
                yield return PairRoomSeat(1);
                yield return PairPress("移出房间");
                PairClick("确认");
                yield return PairUntil("peer-removed",()=>!link.Busy && link.Room.slots.Count(Taken)==1);
                yield return PairExitRoom();
            }
            else
            {
                yield return PairUntil("kicked-to-lobby",()=>ScreenPage==Page.Lobby && link.Room==null &&
                    link.Notices.Any(n=>n.text.Contains("移出房间")));
                PairSet("search","");
                yield return PairPress("查询");
                yield return PairUntil("search-cleared",()=>!link.Busy && link.Search=="");
            }
            yield return PairSync("public-room-complete");
            pair.publicRoom=true;
        }

        IEnumerator PairQuickCancel()
        {
            if(pairHost)
            {
                yield return PairPress("快速匹配");
                yield return PairUntil("waiting-for-opponent",()=>link.Host && link.Room.quick && link.Room.phase=="waiting");
                yield return PairPicture("02h-quick");
                PairSignal("quick-code",link.Room.id);
            }
            else
            {
                yield return PairUntil("quick-code",()=>File.Exists(PairFile("quick-code")));
                yield return PairPress("快速匹配");
            }
            string id=File.ReadAllText(PairFile("quick-code"));
            yield return PairUntil("quick-auto-ready",()=>ScreenPage==Page.Load && link.Room?.id==id && link.Room.quick &&
                link.Room.slots.Count(Taken)==2 && link.Room.slots.All(s=>s.ready) &&
                link.Room.slots.Any(s=>s.id==link.Friends[0].id));
            if(PairSnow) PairSnowRoom(true);
            yield return PairSync("quick-match-allocated");
            if(!pairHost)
            {
                PairClick("取消开局");
                PairClick("确认");
            }
            yield return PairUntil("cancelled-without-scoring",()=>ScreenPage==Page.Room && link.Room?.id==id && !link.Busy &&
                link.Room.phase=="waiting" && link.Room.matchId=="" && link.Room.slots.All(s=>!s.ready));
            if(PairSnow) PairSnowClean("quick-cancelled");
            yield return PairPicture("02i-cancelled");
            yield return PairSync("both-out-of-loading");
            yield return PairExitRoom();
            yield return PairSync("returned-after-matchmaking");
            pair.quickCancelled=true;
        }
    }
}
#endif
