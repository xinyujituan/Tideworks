#if !TIDE_PUBLIC
using System.Collections;
using System.Linq;
using UnityEngine.UI;
using Tide.Sim;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // These run through the two independent Windows clients and the
        // actual lobby, using only the isolated pair's ephemeral accounts.
        IEnumerator PairTreaty(string label,bool extended)
        {
            var room=link.Room;
            PairRequire(room.freeAlliance&&room.slots[0].team!=room.slots[1].team&&
                !string.IsNullOrEmpty(room.revision)&&MySlot.slot==(pairHost?0:1),"independent-"+label);
            bool Ready()=>!link.Busy&&!netRepaint&&ScreenPage==Page.Room;
            bool Joined()=>link.Room.slots[0].team==link.Room.slots[1].team;
            bool Has(string button)=>ui.Base.GetComponentsInChildren<Button>().Any(b=>b.interactable&&b.name=="Btn·"+button);
            if(extended)
            {
                if(pairHost)
                {
                    yield return PairRoomSeat(1);
                    PairRequire(!Has(Catalog.Factions[room.slots[1].faction])&&!Has("保存席位"),"no-host-override");
                    yield return PairPress("返回");
                    yield return PairPress("准备");
                    yield return PairUntil("host-ready-to-invalidate",()=>Ready()&&MySlot.ready);
                    yield return PairPress(Catalog.Factions[MySlot.faction]);
                    yield return PairPress(Catalog.Factions[3]);
                    PairSignal("held-choice");
                }
                else
                {
                    yield return PairUntil("host-choosing",()=>System.IO.File.Exists(PairFile("held-choice"))&&Ready()&&link.Room.slots[0].ready);
                    yield return PairPress(Catalog.Factions[MySlot.faction]);
                    yield return PairPress(Catalog.Factions[11]);
                    yield return PairPress("确认选择");
                }
                yield return PairUntil("nation-revision-"+label,()=>Ready()&&netTab==HubTab.Room&&
                    link.Room.revision!=room.revision&&link.Room.slots[1].faction==11&&link.Room.slots[0].faction==room.slots[0].faction&&
                    !link.Room.slots[0].ready&&previewCountry==null&&gallery==null);
                yield return PairSync("nation-changed-"+label);
                if(pairHost)
                {
                    yield return PairPress(Catalog.Factions[MySlot.faction]);
                    yield return PairPress(Catalog.Factions[4]);
                    yield return PairPicture("02-nation");
                    yield return PairPress("确认选择");
                }
                yield return PairUntil("both-chose-"+label,()=>Ready()&&link.Room.slots[0].faction==4&&link.Room.slots[1].faction==11);
                yield return PairPress("准备");
                yield return PairUntil("ready-before-invite-"+label,()=>Ready()&&link.Room.slots.Take(2).All(s=>s.ready));
            }
            yield return PairPress("结盟");
            for(int turn=extended?0:2;turn<=2;turn++)
            {
                string marker=label+"-"+turn;
                yield return PairSync("offer-open-"+marker);
                if(pairHost)yield return PairPress("邀请结盟1");
                yield return PairUntil("offer-"+marker,()=>Ready()&&netTab==HubTab.Treaty&&link.Alliances.Length==1&&
                    Has(pairHost?"撤回1":"接受0"));
                var invite=link.Alliances[0];
                PairRequire(!Joined()&&invite.from==link.Room.slots[0].id&&invite.to==link.Room.slots[1].id&&
                    !string.IsNullOrEmpty(invite.id),"two-party-consent-"+marker);
                if(turn==2)yield return PairPicture(label+"-invitation");
                yield return PairSync("offer-visible-"+marker);
                if(turn==0&&pairHost)yield return PairPress("撤回1");
                else if(turn==1&&!pairHost)yield return PairPress("拒绝0");
                else if(turn==2&&!pairHost)yield return PairPress("接受0");
                yield return PairUntil("offer-answered-"+marker,()=>Ready()&&link.Alliances.Length==0&&
                    Joined()==(turn==2)&&Has(turn==2?"退出同盟":"邀请结盟"+(pairHost?1:0)));
                if(extended)PairRequire(link.Room.slots.Take(2).All(s=>s.ready==(turn!=2)),"ready-only-clears-on-change-"+marker);
                yield return PairSync("offer-finished-"+marker);
            }
            yield return PairPicture(label+"-allied");
            if(extended)
            {
                yield return PairPress("返回房间");
                yield return PairPress("准备");
                yield return PairUntil("unopposed",()=>Ready()&&link.Room.slots.Take(2).All(s=>s.ready));
                PairRequire(!Has("开始对局"),"allied-duel-no-opponent");
                yield return PairSync("allied-duel-checked");
                yield return PairPress("结盟");
                if(!pairHost)
                {
                    yield return PairPress("退出同盟");
                    yield return PairPress("确认");
                }
                yield return PairUntil("leave-alliance",()=>Ready()&&!Joined()&&link.Room.slots.Take(2).All(s=>!s.ready));
                PairRequire(link.Room.slots[0].faction==4&&link.Room.slots[1].faction==11,"leave-keeps-countries");
            }
            yield return PairPress("返回房间");
            yield return PairSync("consent-verified-"+label);
        }
    }
}
#endif
