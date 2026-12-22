using Tide.Sim;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using static Tide.Client.Palette;
using Image=UnityEngine.UI.Image;

namespace Tide.Client
{
    internal sealed class CancelLast:MonoBehaviour,IPointerClickHandler
    {
        internal System.Action Action;
        public void OnPointerClick(PointerEventData e)
        {
            if(e.button==PointerEventData.InputButton.Right&&e.eligibleForClick)Action?.Invoke();
        }
    }

    public sealed partial class TideGame
    {
        // Update small state badges without replacing the object under the pointer.
        struct StockCard
        {
            public Def def;
            public RawImage portrait;
            public TextMeshProUGUI cost,title;
            public RectTransform undo,decoration;
            public RectTransform badge;
            public int state,amount;
            public TextMeshProUGUI queued;
            public Image tint,queueBackground;
        }
        readonly StockCard[] cards=new StockCard[12];
        int cardCount;
        Image trainBar;
        TextMeshProUGUI trainStatus;
        int trainSecond=-2;
        void ClearCards()
        {
            ClearApron();
            capacity=null;trainBar=null;trainStatus=null;trainSecond=-2;tray=null;emptyTray=null;
            System.Array.Clear(cards,0,cards.Length);
            cardCount=0;
        }
        void AttachCost(Def def,RawImage picture,TextMeshProUGUI cost)
        {
            var lockBox=ui.Area("科技前置",def.building?81:1,1,23,23);
            var root=ui.In(lockBox);
            ui.Fill(0,0,23,23,Fade(Ink,.937f));
            ui.Icon(Mark.Lock,3,3,17,Amber);
            ui.In(root);
            lockBox.gameObject.SetActive(false);
            cards[cardCount++]=new StockCard{def=def,portrait=picture,cost=cost,badge=lockBox,state=-1};
        }
        // The purchase surface stays in place. A child Button consumes the
        // right third only while a confirmed job of this exact type exists.
        // Never toggle the entire roster into a refund mode on touch screens.
        void AttachUndo(Def d,TextMeshProUGUI title,RectTransform decoration)
        {
            bool remote=category!=0;
            int plant=Command.Primary;
            float height=remote?60:58;
            var button=ui.Button("",106,0,54,height,()=>{
                if(remote)CancelProduct(d);
                else CancelLatest(plant,d.kind);
            },C(0x583638));
            button.name="Btn·撤销"+d.kind;
            ref var card=ref cards[cardCount-1];
            card.title=title;card.decoration=decoration;
            card.undo=(RectTransform)button.transform;
            var old=ui.In(card.undo);
            ui.Fill(0,2,2,height-4,Fade(Danger,.82f));
            ui.Mid("撤销",2,3,51,27,16,Palette.Text,true);
            card.queued=ui.Mid("",2,28,51,25,14,Amber,true);
            ui.In(old);
            card.undo.gameObject.SetActive(false);
        }
        void BindUndo(ref StockCard card,int jobs)
        {
            if(card.amount==jobs)return;
            bool active=jobs>0;
            card.queued.text=active?"×"+jobs:"";
            bool relayout=active!=(card.amount>0);
            card.amount=jobs;
            if(!relayout)return;
            card.undo.gameObject.SetActive(active);
            card.decoration.gameObject.SetActive(!active);
            if(active)
            {
                BridgeUI.Layout(card.portrait.rectTransform,2,1,48,36);
                BridgeUI.Layout(card.title.rectTransform,1,35,104,22);
                BridgeUI.Layout(card.cost.rectTransform,50,1,54,36);
                card.title.alignment=card.cost.alignment=TextAlignmentOptions.Midline;
            }
            else
            {
                BridgeUI.Layout(card.portrait.rectTransform,2,3,69,52);
                BridgeUI.Layout(card.title.rectTransform,76,4,82,26);
                BridgeUI.Layout(card.cost.rectTransform,76,29,82,23);
                card.title.alignment=card.cost.alignment=TextAlignmentOptions.MidlineLeft;
            }
            RefreshCardCost(ref card,SupplyBonus(card.def.producer));
        }
        void RefreshCardCost(ref StockCard card,int boost)
        {
            var d=card.def;
            card.cost.text=d.cost+(card.undo&&card.amount>0?"\n":" / ")+RecipeSeconds(d,boost).ToString("0.#")+"秒";
        }
        readonly int[] finished=new int[Catalog.KindCount];
        readonly Dictionary<int,int> reservations=new Dictionary<int,int>();
        int ReservedBays(int field)=>reservations.TryGetValue(field,out int used)?used:0;
        int SupplyBonus(Kind type)=>Game.View.UsesManeuvers&&Game.Me.Powered?
            Catalog.ProductionBonus(type,finished[(int)type]):0;

        // One pass for all producers and their airframes, including production
        // reservations. Never rescan all visible units for each runway.
        ulong CountProduction(EntityState focus,out int free)
        {
            bool flights=Game.View.UsesAirOps&&(category==3||category==0&&focus.kind==Kind.Hangar);
            ulong built=0;
            System.Array.Clear(finished,0,finished.Length);
            reservations.Clear();
            foreach(var e in Game.View.Renderable())
            {
                if(e.owner!=Game.Self)continue;
                if(flights&&e.airfield>0&&AirOps.FixedWing(e.kind))
                    reservations[e.airfield]=ReservedBays(e.airfield)+AirOps.Slots(e.kind);
                if(e.progress!=1000||e.kind==Kind.House||!Catalog.Get(e.kind).building)continue;
                built|=1UL<<(int)e.kind;finished[(int)e.kind]++;
                if(flights&&e.kind==Kind.Hangar)
                {
                    int used=ReservedBays(e.id);
                    if(e.queue!=null)foreach(var k in e.queue)used+=AirOps.Slots(k);
                    reservations[e.id]=used;
                }
            }
            free=AirOps.Bays;
            if(flights)
            {
                var pending=Outstanding;
                if(pending!=null)for(int i=0;i<pending.Count;i++)
                {
                    var c=pending[i];
                    if(c.op!=Op.Train||c.ids==null||c.ids.Length!=1||!reservations.TryGetValue(c.ids[0],out int held))continue;
                    reservations[c.ids[0]]=held+AirOps.Slots(c.kind);
                }
                if(category==0)free-=ReservedBays(focus.id);
                else
                {
                    free=0;
                    foreach(var used in reservations.Values)free=Mathf.Max(free,AirOps.Bays-used);
                }
            }
            return built;
        }
        ulong ReadyBuildings()
        {
            ulong owns=0;
            foreach(var item in Game.View.Renderable())
                if(item.owner==Game.Self&&item.kind!=Kind.House&&item.progress==1000&&Catalog.Get(item.kind).building)
                    owns|=1UL<<(int)item.kind;
            return owns;
        }
        bool HasPlan(Def d,ulong built)
        {
            return (d.tech==0||Game.Me.tech==d.tech)&&(d.requires==Kind.None||(built&(1UL<<(int)d.requires))!=0);
        }
        void ExplainRequirement(Def d)
        {
                Note(d.tech>0&&Game.Me.tech!=d.tech?
                    "需要研发"+Catalog.TechName(d.tech,Game.Me.faction):"需要先建成"+Catalog.Get(d.requires,Game.Me.faction).name,true);
        }
        void PlanCard(Def d)
        {
            if(!HasPlan(d,ReadyBuildings()))
            {
                ExplainRequirement(d);
                return;
            }
            if(d.building)Command.Plan(d.kind);
            else PurchaseCard(d,Command.Primary);
        }
        void CancelLatest(int producer,Kind kind)
        {
            if(Game==null||ScreenPage!=Page.Board||Command.Primary!=producer||ui.Changed)return;
            var list=Command.Focus.queue;
            if(list!=null)
            {
                for(int j=list.Length-1;j>=0;j--)
                {
                    if(list[j]!=kind)continue;
                    Command.Facility(Op.Cancel,kind,j);
                    return;
                }
            }
            Note("队列中没有"+Catalog.Get(kind,Game.Me.faction).name);
        }
        void RefreshCards(EntityState b)
        {
            if(cardCount>0)
            {
                ulong built=CountProduction(b,out int free);
                int available=ProductionOrders.Available(Game.View,Game.Self,Outstanding);
                for(int j=0;j<cardCount;j++)
                {
                    ref var card=ref cards[j];var d=card.def;
                    bool locked=AirOps.Slots(d.kind)>free||!HasPlan(d,built)||(category>0&&!d.building&&(built&(1UL<<(int)d.producer))==0);
                    bool poor=available<d.cost;
                    int boost=d.building?0:SupplyBonus(d.producer);
                    int state=(locked?1:0)+(poor?2:0)+(!Game.Me.Powered?4:0)+boost*8;
                    if(card.state==state)continue;
                    card.state=state;
                    card.badge.gameObject.SetActive(locked);
                    RefreshCardCost(ref card,boost);
                    card.cost.color=poor?Danger:locked?Muted:Amber;
                    card.portrait.color=locked?C(0x98a6ad,.75f):poor&&(d.building||!Game.View.UsesVeterancy)?C(0xc0bcb9):White;
                }
            }
            if(category>0)ProductionStats();
            else if(berths[0])RefreshApron(b);
            if(!trainBar||!trainStatus)return;
            BindTray(b);
            int p=Mathf.Clamp(b.train,0,1000);
            trainBar.rectTransform.sizeDelta=new Vector2(Mathf.Max(1,.321f*p),3);
            bool low=!Game.Me.Powered;
            int bonus=SupplyBonus(b.kind);
            bool capped=Game.Me.units>=Catalog.UnitLimit;
            int waiting=0;
            var pending=Outstanding;
            if(pending!=null)for(int j=0;j<pending.Count;j++)
            {
                var c=pending[j];
                if(c.op==Op.Train&&c.ids?.Length==1&&c.ids[0]==b.id)waiting++;
            }
            int missing=b.waitingFunds&&b.queue?.Length>0?Mathf.Max(0,CurrentDef(b.queue[0]).cost-Game.Me.credits):0;
            int key=b.blocked?(capped?-3:-1):missing>0?-4-missing:p/10+(low?101:0)+bonus*256+waiting*8192;
            if(trainSecond==key)return;
            trainSecond=key;
            trainBar.color=b.blocked?Danger:low||missing>0?Amber:Mint;
            trainStatus.color=b.blocked?Danger:low||waiting>0||missing>0?Amber:Muted;
            int jobs=b.queue?.Length??0;
            string rate=low?"缺电  ":bonus>0?"提速 "+bonus+"%  ":"";
            string page=jobs>TrayCount?"  页 "+(queuePage+1)+"/"+((jobs+TrayCount-1)/TrayCount):"";
            string load=jobs+"/"+Catalog.Capacity(Game.View);
            spreadIdle.gameObject.SetActive(b.blocked&&!capped&&Game.View.UsesManeuvers);
            trainStatus.text=b.blocked?(capped?"人口已满    ·    队列将自动恢复":"出口堵塞  ·  队列 "+load):
                missing>0?"还差 "+missing+" 潮晶，到账自动开工   "+load+page:
                waiting>0?rate+"队列 "+load+"    待确认 "+waiting:
                jobs==0?rate+"队列 "+load:rate+"进度 "+p/10+"%   "+load+page+(Desktop?"  点图取消":"  右侧撤销");
        }
    }
}
