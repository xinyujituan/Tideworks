using Tide.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using Image=UnityEngine.UI.Image;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // A production view is independent of the current selection. All
        // requests still use the same seat-bound commands as a factory click.
        int category;
        bool refundCard,batchFive;
        System.Collections.Generic.IReadOnlyList<Cmd> Outstanding=>Game.Network?link?.Outstanding:null;
        TextMeshProUGUI capacity;
        int lastCapacity=-1;
        static readonly string[] Categories={"","步兵","战车","空军","支援"};
        static readonly Kind[][] ClassicRoster={
            System.Array.Empty<Kind>(),
            new[]{Kind.Scout,Kind.Guard},
            new[]{Kind.Lancer,Kind.Surge,Kind.Bastion,Kind.Rook},
            new[]{Kind.Glider,Kind.Wisp,Kind.Tempest},
            new[]{Kind.Harvester,Kind.Mender,Kind.Weaver}
        };
        static readonly Kind[][] BattleRoster={
            System.Array.Empty<Kind>(),
            new[]{Kind.Scout,Kind.Guard,Kind.Missile,Kind.Engineer},
            new[]{Kind.Lancer,Kind.Runner,Kind.Bastion,Kind.Surge,Kind.Carrier,Kind.Modular},
            new[]{Kind.Glider,Kind.Wisp,Kind.Tempest},
            new[]{Kind.Harvester,Kind.Mender,Kind.Weaver,Kind.Rook}
        };
        static Kind[][] MakeRoster(bool shoulder,bool airborne,bool medical=false)=>new[]{
            System.Array.Empty<Kind>(),
            medical ? (shoulder?new[]{Kind.Scout,Kind.Guard,Kind.Missile,Kind.Engineer,Kind.Medic}:
                airborne?new[]{Kind.Scout,Kind.Guard,Kind.Engineer,Kind.Jetpack,Kind.Medic}:new[]{Kind.Scout,Kind.Guard,Kind.Engineer,Kind.Medic}):
            shoulder ? BattleRoster[1] : airborne ? new[]{Kind.Scout,Kind.Guard,Kind.Engineer,Kind.Jetpack} :
                new[]{Kind.Scout,Kind.Guard,Kind.Engineer},
            BattleRoster[2],
            new[]{Kind.Glider,Kind.Wisp,Kind.Tempest,Kind.Rotor},
            BattleRoster[4]
        };
        static readonly Kind[][] InfantryScreen=MakeRoster(true,false),GunScreen=MakeRoster(false,false),
            AirborneScreen=MakeRoster(false,true);
        static readonly Kind[][] MedicAA=MakeRoster(true,false,true),MedicGun=MakeRoster(false,false,true),
            MedicAir=MakeRoster(false,true,true);
        static Kind[][] SpecialRoster(Kind[][] roster,bool drones=false)
        {
            var result=(Kind[][])roster.Clone();
            var foot=new System.Collections.Generic.List<Kind>(roster[1]) {Kind.Sniper,Kind.Spy};
            result[1]=foot.ToArray();
            if(drones)result[3]=new[]{Kind.Glider,Kind.Wisp,Kind.Tempest,Kind.Rotor,Kind.Drone};
            return result;
        }
        static readonly Kind[][] OpsAA=SpecialRoster(MedicAA),OpsGun=SpecialRoster(MedicGun),
            OpsAir=SpecialRoster(MedicAir),OpsUkraine=SpecialRoster(MedicGun,true);
        Kind[][] Roster=>Game.View.UsesOperations?
            Game.Me.faction==Nations.Ukraine?OpsUkraine:AirOps.FlightTroops(Game.Me.faction)?OpsAir:
                AirOps.InfantryAA(Game.Me.faction)?OpsAA:OpsGun:
            Game.View.UsesFieldDamage?
            AirOps.FlightTroops(Game.Me.faction)?MedicAir:AirOps.InfantryAA(Game.Me.faction)?MedicAA:MedicGun:
            Game.View.UsesAirOps?
            AirOps.FlightTroops(Game.Me.faction)?AirborneScreen:AirOps.InfantryAA(Game.Me.faction)?InfantryScreen:GunScreen:
            Game.View.UsesCombinedArms?BattleRoster:ClassicRoster;
        bool Listed(Kind k)=>AirOps.Available(Game.Me.faction,k,Game.View.UsesAirOps);
        readonly int[] totalQueued=new int[Catalog.KindCount];
        readonly int[] topProgress=new int[Catalog.KindCount];

        Def CurrentDef(Kind type)=>Catalog.Get(type,Game.Me.faction,Game.View);
        void SelectCategory(int key)
        {
            if(Game.View.story.NoBuild){Note("小队行动，无法生产");return;}
            category=key;refundCard=batchFive=false;
            construction=false;compact=false;dirty=true;
        }
        static Mark CategoryArt(int index)=>index switch
        {
            1=>Mark.Helmet,2=>Mark.Tank,3=>Mark.Wing,_=>Mark.Supply
        };
        int PlantBonus(Kind kind)
        {
            if(!Game.View.UsesManeuvers||!Game.Me.Powered||Catalog.ProductionBonus(kind,4)==0)return 0;
            int ready=0;
            foreach(var e in Game.View.Renderable())
                if(e.kind==kind&&e.owner==Game.Self&&e.progress==1000&&++ready==4)break;
            return Catalog.ProductionBonus(kind,ready);
        }
        void Shortcuts(float top)
        {
            for(int j=1;j<=4;j++)
            {
                int k=j;
                bool hot=category==k;
                ui.Button(Categories[k],8+(k-1)*83,top,79,45,
                    ()=>SelectCategory(category==k?0:k),hot?Amber:Steel,hot?Ink:Text,CategoryArt(k),15,true,hot?Ink:Mint);
            }
        }
        void ProductionPanel(float top)
        {
            var types=Roster[category];
            for(int j=0;j<types.Length;j++)
            {
                var d=CurrentDef(types[j]);
                var btn=ui.Button("",9+(j%2)*166,top+(j/2)*66,160,60,()=>PurchaseCard(d),Deck);
                var old=ui.In(btn.GetComponent<RectTransform>());
                StudioIcon(d,btn);
                int i=cardCount-1;
                if(Desktop)
                {
                    cards[i].queueBackground=ui.Fill(28,1,43,20,Fade(Ink,.91f));
                    cards[i].queueBackground.gameObject.SetActive(false);
                    cards[i].queued=ui.Mid("",28,1,43,20,14,White,true);
                    btn.gameObject.AddComponent<CancelLast>().Action=()=>CancelProduct(d);
                }
                cards[i].tint=ui.Fill(1,56,1,3,Mint);
                cards[i].amount=-1;
                ui.In(old);
            }
            capacity=ui.Label("",10,-100,324,30,15,Muted);
            lastCapacity=-1;
            if(Desktop)ui.Button(refundCard?"恢复生产":"取消排队",9,-64,121,52,()=>{refundCard=!refundCard;batchFive=false;dirty=true;},
                refundCard?Amber:Steel,refundCard?Ink:Text,Mark.Back,15,true);
            ui.Button("×5",Desktop?135:9,-64,Desktop?72:160,52,()=>{
                refundCard=false;batchFive=!batchFive;dirty=true;
                Note(batchFive?"批量生产已开启，每次最多加入 5 个":"已恢复单个生产");
            },batchFive?Amber:Deck,batchFive?Ink:Mint,Mark.Group,17,true);
            ui.Button("定位工厂",Desktop?212:175,-64,Desktop?122:159,52,GoToProduction,Deck,Mint,Mark.Home,15,true);
        }
        bool Producer(Kind type,int tab)
        {
            if(!Catalog.Get(type).building)return false;
            foreach(var kind in Roster[tab])if(CurrentDef(kind).producer==type)return true;
            return false;
        }
        float RecipeSeconds(Def d,int bonus)=>ProductionOrders.Seconds(Game.View,Game.Self,d,bonus);
        void GoToProduction()
        {
            if(category<1||Game==null)return;
            EntityState first=default;
            int closest=int.MaxValue;
            foreach(var e in Game.View.Renderable())
            {
                if(e.owner!=Game.Self||!Producer(e.kind,category))continue;
                int next=e.id<=Command.Primary?int.MaxValue/2+e.id:e.id;
                if(next>=closest)continue;
                closest=next;first=e;
            }
            if(first.id<=0)
            {
                Note("先建成"+CurrentDef(CurrentDef(Roster[category][0]).producer).name,true);
                return;
            }
            SelectCategory(0);Command.Select(first.id);
            Rig.Seek(new Vector2(first.x,first.z));
        }
        void PurchaseCard(Def d,int preferred=0)
        {
            if((category<1&&preferred==0)||Game==null||Game.Spectating||ScreenPage!=Page.Board)return;
            if(preferred==0&&refundCard){CancelProduct(d);return;}
            ulong ready=ReadyBuildings();
            if((ready&(1UL<<(int)d.producer))==0)
            {
                Note("先建成"+CurrentDef(d.producer).name,true);return;
            }
            if(!HasPlan(d,ready)){ExplainRequirement(d);return;}
            bool group=(preferred==0&&batchFive)||(Desktop&&Keyboard.current!=null&&Keyboard.current.shiftKey.isPressed);
            int count=group?5:1;
            // Include earlier clicks even if their authoritative frame is in flight.
            // Each successful dispatch appends one item to this same read-only view.
            var pending=Outstanding;
            bool prepay=!Game.View.UsesVeterancy;
            int sent=0,budget=prepay?ProductionOrders.Available(Game.View,Game.Self,pending):0;
            int bays=Game.View.UsesAirOps?AirOps.Slots(d.kind):0;
            for(int j=0;j<count;j++)
            {
                if(prepay&&budget<d.cost){Note(sent>0?"资金不足，已加入 "+sent+" 个":"资金不足，还差 "+(d.cost-budget),true);return;}
                int id=ProductionOrders.Choose(Game.View,Game.Self,pending,d,j==0?preferred:0);
                if(id==0){Note((sent>0?"已加入 "+sent+" 个，":"")+(bays==2?"轰炸机需要同一机场的两个空机位":bays==1?"机位或队列已满，请增建机场":"生产队列已满"),true);break;}
                if(!Command.Submit(new Cmd{op=Op.Train,kind=d.kind,ids=new[]{id}}))break;
                sent++;
                if(prepay)budget-=d.cost;
            }
        }
        void CancelProduct(Def d)
        {
            if(category<1||Game==null||ScreenPage!=Page.Board||Game.Spectating||ui.Changed)return;
            int id=0,index=-1,best=int.MinValue;
            foreach(var e in Game.View.Renderable())
            {
                if(e.kind!=d.producer||e.owner!=Game.Self||e.queue==null)continue;
                for(int i=e.queue.Length-1;i>=0;i--)
                {
                    if(e.queue[i]!=d.kind)continue;
                    // Drop a later task before interrupting a nearly completed one.
                    int score=i*1001-e.train;
                    if(score>best){id=e.id;best=score;index=i;}
                    break;
                }
            }
            if(id>0)Command.Submit(new Cmd{op=Op.Cancel,ids=new[]{id},index=index,kind=d.kind});
            else Note("队列中没有"+d.name);
            if(refundCard){refundCard=false;dirty=true;}
        }
        void ProductionStats()
        {
            if(!capacity||category<=0)return;
            System.Array.Clear(totalQueued,0,totalQueued.Length);
            System.Array.Clear(topProgress,0,topProgress.Length);
            int sites=0,tasks=0,blocked=0,used=0,unfunded=0;
            foreach(var e in Game.View.Renderable())
            {
                if(e.owner!=Game.Self||e.progress<1000||!Producer(e.kind,category))continue;
                sites++;
                if(category==3 && Game.View.UsesAirOps)used+=ReservedBays(e.id);
                if(e.blocked)blocked++;
                if(e.waitingFunds)unfunded++;
                if(e.queue==null)continue;
                tasks+=e.queue.Length;
                for(int i=0;i<e.queue.Length;i++)
                {
                    int kind=(int)e.queue[i];
                    totalQueued[kind]++;
                    if(i==0)topProgress[kind]=Mathf.Max(topProgress[kind],e.train);
                }
            }
            int awaiting=0;
            var pending=Outstanding;
            if(pending!=null)for(int i=0;i<pending.Count;i++)
            {
                var c=pending[i];
                if(c.op==Op.Train&&System.Array.IndexOf(Roster[category],c.kind)>=0)awaiting++;
            }
            var primary=CurrentDef(Roster[category][0]).producer;
            int bonus=SupplyBonus(primary);
            bool low=!Game.Me.Powered;
            int factory=SupplyBonus(Kind.Yard),workshop=SupplyBonus(Kind.Workshop);
            int state=unchecked((((((sites*4096+tasks)*128+blocked)*257+used)*31+bonus)*31+factory)*31+workshop);
            state=unchecked((state*67+awaiting)*83+unfunded);
            if(low)state^=int.MinValue;
            if(lastCapacity!=state)
            {
                string summary="";
                if(sites>0)
                {
                    bool air=category==3 && Game.View.UsesAirOps;
                    string speed=low?"缺电减速":
                        category==4?(factory>0?"车厂 +"+factory+"% ":"")+(workshop>0?"维修厂 +"+workshop+"%":""):
                        bonus>0?"提速 +"+bonus+"%":"";
                    if(unfunded>0)speed="等潮晶 "+unfunded+" 座";
                    if(awaiting>0)speed="待确认 "+awaiting;
                    if(blocked>0)speed=Game.Me.units>=Catalog.UnitLimit?"人口已满":"出口堵塞";
                    summary=(air?"机位 "+used+"/"+(sites*AirOps.Bays):"设施 "+sites)+
                        "   队列 "+tasks+"/"+(sites*Catalog.Capacity(Game.View))+
                        (speed!=""?"   "+speed:batchFive?"   连造 ×5":Desktop?"   Shift ×5":"");
                }
                capacity.text=refundCard?"点选兵种，撤回一个排队项目":
                    sites==0?"先建成"+CurrentDef(primary).name:summary;
                capacity.color=blocked>0||refundCard||low||awaiting>0||unfunded>0?Amber:Muted;
                lastCapacity=state;
            }
            for(int i=0;i<cardCount;i++)
            {
                ref var card=ref cards[i];
                int kind=(int)card.def.kind,n=totalQueued[kind],progress=topProgress[kind];
                if(card.undo)BindUndo(ref card,n);
                else if(card.amount!=n)
                {
                    card.amount=n;
                    card.queueBackground.gameObject.SetActive(n>0);
                    card.queued.text=n==0?"":"×"+n;
                }
                card.tint.rectTransform.sizeDelta=new Vector2(progress*(card.undo&&n>0?.104f:.158f),3);
            }
        }
    }
}
