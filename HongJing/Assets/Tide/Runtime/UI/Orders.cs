using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
namespace Tide.Client
{
    public sealed partial class TideGame
    {
        int previousPrimary=-1,queuePage;
        static Mark MarkFor(Kind k)=>k switch
        {
            Kind.Core=>Mark.Core,Kind.Turbine=>Mark.Turbine,Kind.Depot=>Mark.Storage,Kind.Yard=>Mark.Foundry,Kind.Barracks=>Mark.Helmet,
            Kind.Hangar=>Mark.Launch,Kind.Lab=>Mark.Tech,Kind.Relay=>Mark.Relay,Kind.Beacon=>Mark.Outpost,
            Kind.Workshop=>Mark.Hospital,Kind.Spire=>Mark.Guard,Kind.Harvester=>Mark.Truck,Kind.Scout=>Mark.Eye,
            Kind.Lancer=>Mark.Aim,Kind.Surge=>Mark.Signal,Kind.Mender=>Mark.Repair,Kind.Bastion=>Mark.Anchor,
            Kind.Glider=>Mark.Wing,Kind.Wisp=>Mark.Radar,Kind.Tempest=>Mark.Launch,Kind.Weaver=>Mark.Energy,
            Kind.Rook=>Mark.Gear,Kind.Medic=>Mark.Hospital,Kind.Engineer=>Mark.Repair,Kind.Missile=>Mark.Launch,Kind.Runner=>Mark.Tank,
            Kind.Sniper=>Mark.Scope,Kind.Spy=>Mark.Agent,Kind.Drone=>Mark.Drone,
            Kind.Flak=>Mark.Aim,Kind.Jetpack=>Mark.Wing,Kind.Rotor=>Mark.Wing,
            Kind.House=>Mark.Outpost,Kind.Carrier=>Mark.Truck,Kind.Modular=>Mark.Gear,_=>Mark.Units
        };
        void Actions()
        {
            if(details)details.gameObject.SetActive(false);
            currentHover=null;ClearCards();
            BridgeUI.Drop(actions);
            panelRepair=null;
            if(previousPrimary!=Command.Primary)
            {
                // The field buttons work without opening a different tab. Keep an
                // explicit build/production choice or a collapsed deck in place.
                bool keep=CanService(Command.Focus)&&(compact||construction||category>0);
                if(!keep)
                {
                    category=0;refundCard=batchFive=false;
                    construction=PinnedBuild;compact=false;
                }
                queuePage=0;previousPrimary=Command.Primary;
            }
            actions=ui.Area("CommandDeck",DeckX,H-18,344,0);
            actions.localScale=Vector3.one*DeckScale;
            var root=ui.In(actions);
            if(Game.Player!=null)ReviewControls();
            else if(Game.WatchingTeam)NetWatchPanel();
            else if(Game.Spectating)
            {
                ui.Panel(0,-119,344,119);
                ui.Button(Game.Speed+" ×",9,-109,105,45,()=>{Game.Speed=Game.Speed==4?1:Game.Speed*2;dirty=true;});
                ui.Button("视角归位",122,-109,213,45,()=>{if(Game.Benchmark)Rig.Seek(new Vector2(Game.Map.width/2,Game.Map.height/2));else Command.Home();},icon:Mark.Home);
                ui.Primary("结束观看",9,-56,326,47,Port,Mark.Exit);
            }
            else if(Game.View.story.NoBuild)SquadDeck();
            else if(Command.Blueprint!=Kind.None)
            {
                var d=Catalog.Get(Command.Blueprint,Game.Me.faction);
                if(PinnedBuild)
                {
                    float h=202+(Catalog.BuildingsFor(Game.View).Length+2)/3*90;
                    Plate(0,-h,344,h,Mint);
                    BuildPanel(7-h);
                }
                ui.Panel(0,-202,344,202);
                ui.Icon(MarkFor(d.kind),12,-185,36,Mint);
                ui.Label(d.name,62,-192,246,47,22);
                if(Game.View.UsesManeuvers&&DefenceReach.Shows(d.kind))
                {
                    var coverage=new DefenceReach(d,Game.Me,true,Game.View.UsesTowerRange,Game.View.UsesOperations);
                    ui.Wrap(coverage.Readout(d.kind,true),16,-139,310,66,16,coverage.powered?Muted:Amber);
                }
                else ui.Wrap(d.description,16,-139,310,66,16,Muted);
                ui.Button("取消",11,-65,126,54,()=>Command.Cancel(),Steel,Text,Mark.Cross);
                ui.Primary("确认建造",146,-65,188,54,()=>Command.Confirm(),Mark.Check);
            }
            else
            {
                var b=Command.Focus;
                bool own=b.id!=0&&b.owner==Game.Self;
                bool structure=own&&Command.IsBuilding&&b.kind!=Kind.House;
                bool hold=own&&Command.Selected.Count==1&&CombinedArms.Capacity(b.kind)>0;
                bool building=category==0&&(construction||!own);
                bool showing=building&&!compact&&(construction||Command.Selected.Count==0);
                float body=category>0?172+(Roster[category].Length+1)/2*66:
                    showing?67+(Catalog.BuildingsFor(Game.View).Length+2)/3*90:
                    structure?FacilityHeight(b):hold&&b.kind==Kind.House?208:
                    own?(hold?392:Command.HasInfantry?350:300)+(Game.View.UsesManeuvers?57:0):126;
                float panelH=compact?61:body+51;
                facilityDeckTop=H-18-panelH*DeckScale;
                if(Desktop)Plate(0,-panelH,344,panelH,Mint);
                else ui.Panel(0,-panelH,344,panelH,Fade(Navy,.963f),true,"Commands");
                float top=8-panelH;
                if(!compact){Shortcuts(top);top+=51;}
                ui.Button("建造",8,top,Desktop?87:137,46,()=>{SelectCategory(0);construction=true;},building?Mint:Deck,building?Ink:Text,Mark.Build,17,true);
                string detail=structure?(b.kind==Kind.Lab?"科技":Recipes(b.kind)>0?"生产":"设施"):"指挥";
                ui.Button(detail,Desktop?101:151,top,Desktop?91:130,46,()=>{
                    SelectCategory(0);
                    if(!own){Command.Home(true);previousPrimary=Command.Primary;return;}
                },!building&&category==0?Mint:Deck,!building&&category==0?Ink:Text,structure?Mark.Gear:Mark.Fleet,17,true);
                if(Desktop)
                    ui.Button(PinnedBuild?"取消固定":"固定建造",198,top,83,46,()=>PinBuild(!PinnedBuild),
                        PinnedBuild?Steel:Deck,PinnedBuild?Amber:Text,null,15,true);
                ui.Button("",287,top,49,46,()=>{compact=!compact;dirty=true;},Deck,Text,compact?Mark.Plus:Mark.Minus);
                if(!compact)
                {
                    if(category>0)ProductionPanel(top+54);
                    else if(showing)BuildPanel(top+54);
                    else if(structure)FacilityPanel(b,top+54);
                    else if(hold)TransportPanel(b,top+54);
                    else if(own)UnitPanel(top+54);
                    else ui.Button("定位并选中指挥中心",8,-58,327,49,()=>Command.Home(true),Steel,Text,Mark.Core);
                }
            }
            if(Command.HasMode&&Command.Blueprint==Kind.None)
            {
                ui.Button("取消模式",((ui.Split?W-188:(W-163*DeckScale)/2)-DeckX)/DeckScale,Desktop?-204:((ui.Split?158:99)-H),163,43,()=>Command.Cancel(),Navy,Amber,Mark.Cross,16);
            }
            ui.In(root);
            if(box)box.SetAsLastSibling();
            if(toast)toast.SetAsLastSibling();
        }
        void SquadDeck()
        {
            var e=Command.Focus;
            bool own=e.id>0&&e.owner==Game.Self;
            bool hold=own&&Command.Selected.Count==1&&CombinedArms.Capacity(e.kind)>0;
            float body=hold&&e.kind==Kind.House?208:own?(hold?392:Command.HasInfantry?350:300)+57:126;
            float h=compact?61:body;
            facilityDeckTop=H-18-h*DeckScale;
            if(Desktop)Plate(0,-h,344,h,Amber);
            else ui.Panel(0,-h,344,h,Fade(Navy,.963f),true,"Commands");
            float top=8-h;
            ui.Button("小队目标",8,top,133,46,FocusMission,Steel,Amber,Mark.Flag,16,true);
            ui.Button("全选小队",148,top,132,46,()=>Command.Troops(false),Deck,Mint,Mark.Units,16,true);
            ui.Button("",287,top,49,46,()=>{compact=!compact;dirty=true;},Deck,Text,compact?Mark.Plus:Mark.Minus);
            if(compact)return;
            if(hold)TransportPanel(e,top+54);
            else if(own)UnitPanel(top+54);
            else ui.Button("定位小队    ·    本关不可建造",8,-58,327,49,()=>Command.Home(true),Steel,Text,Mark.Home,16);
        }
        void BuildPanel(float top)
        {
            var options=Catalog.BuildingsFor(Game.View);
            for(int i=0;i<options.Length;i++)
            {
                var k=options[i];
                var d=Catalog.Get(k,Game.Me.faction);
                float x=9+i%3*110,y=top+i/3*90;
                var btn=ui.Button("",x,y,105,85,()=>PlanCard(d),Deck);
                var old=ui.In(btn.GetComponent<RectTransform>());
                StudioIcon(d,btn);
                ui.In(old);
            }
            if(options.Length%3==1)
            {
                float y=top+options.Length/3*90;
                ui.Label("基础建设",127,y+5,193,30,16,Amber);
                ui.Wrap("发电站 → 兵营 → 战车工厂",127,y+34,196,45,14,Muted);
            }
        }
        // Damage and repairs can change a group's weapons without a selection
        // change. Keep the existing buttons under the pointer during repairs.
        static System.Collections.IEnumerator WatchFireOrders(CommandPost command,
            UnityEngine.UI.Button attack,UnityEngine.UI.Button force)
        {
            int tick=-1;
            while(attack&&force&&command.Frame!=null)
            {
                var frame=command.Frame;
                if(frame.tick!=tick)
                {
                    tick=frame.tick;
                    bool ground=false,air=false,special=false;
                    foreach(int id in command.Selected)
                    {
                        var e=frame.Find(id);
                        if(e.id==0||e.owner!=command.Battle.Self||FieldDamage.Disabled(e))continue;
                        if(Operations.Special(e.kind)){special=true;continue;}
                        if(CombinedArms.CanHit(e.kind,e.module,Kind.Core)){ground=true;break;}
                        air|=CombinedArms.CanHit(e.kind,e.module,Kind.Glider);
                    }
                    attack.interactable=ground||air||special;
                    force.interactable=ground;
                }
                yield return null;
            }
        }
        void UnitPanel(float top,bool vehicle=false)
        {
            bool miners=Command.OnlyTrucks;
            Kind special=Command.SpecialSelection;
            UnityEngine.UI.Button attack=null,force=null;
            void OrderButton(string title,int i,Mark icon,System.Action act,bool on=false)
            {
                float x=8+i%3*111,y=top+i/3*57;
                var signal=i switch {
                    0 or 9=>C(0xffac78),1 or 2 or 5=>C(0x9acdf2),
                    6 or 7 or 8=>C(0xaebfc9),_=>Mint};
                var tile=ui.Button("",x,y,105,52,act,on?Amber:Deck);
                if(i==0)attack=tile;
                if(i==9)force=tile;
                tile.name="Btn·"+title;
                InspectOrder(tile,i,miners);
                var saved=ui.In(tile.GetComponent<RectTransform>());
                bool selectionTool=i>=6&&i<=8;
                if(!selectionTool)CommandArt.Icon(ui.Pane,CommandArt.OrderSymbol(title,icon),6,8,36);
                bool keyed=Desktop&&!Options.customKeys&&(i<4||i==5||i>=9)&&!(miners&&(i==0||i==9));
                bool split=title.Length>2;
                if(split)
                {
                    string first=title.Length==4?"自动":"指定";
                    ui.Mid(first,50,4,51,21,14,on?Ink:Text,true);
                    ui.Mid(title.Length==4?"采矿":"矿",50,24,51,22,14,on?Ink:Text,true);
                }
                else if(selectionTool)ui.Mid(title,0,0,105,52,16,on?Ink:Text,true);
                else ui.Mid(title,45,keyed?8:0,56,keyed?44:52,16,on?Ink:Text,true);
                ui.Fill(2,50,101,1,Fade(on?Ink:signal,on ? .82f : .5f));
                if(Desktop&&!Options.customKeys)
                {
                    string key=i switch {0=>miners?null:"A",1=>"S",2=>"G",3=>"Z",5=>"V",9=>miners?null:"Ctrl",10=>"Alt",11=>"X",_=>null};
                    if(key?.Length>1)ui.Mid(key,64,-1,39,21,11,on?Ink:Muted,true);
                    else if(key!=null)ui.Mid(key,82,-1,20,21,11,on?Ink:Muted,true);
                }
                ui.In(saved);
            }
            if(miners)OrderButton("指定矿",0,Mark.Quartz,()=>Command.SetMode(Op.Harvest),Command.Mode==Op.Harvest);
            else if(special==Kind.Spy)OrderButton("潜入",0,Mark.Eye,()=>Command.SetMode(Op.Infiltrate),Command.Mode==Op.Infiltrate);
            else if(special==Kind.Drone)OrderButton("突击",0,Mark.Wing,()=>Command.SetMode(Op.Attack),Command.Mode==Op.Attack);
            else OrderButton("进攻",0,Mark.Aim,()=>Command.SetMode(Op.AttackMove),Command.Mode==Op.AttackMove);
            OrderButton("停止",1,Mark.Stop,()=>Command.Order(Op.Stop));
            OrderButton("驻守",2,Mark.Guard,()=>Command.Order(Op.Hold));
            OrderButton("巡逻",3,Mark.Patrol,()=>Command.SetMode(Op.Patrol),Command.Mode==Op.Patrol);
            OrderButton("跟随",4,Mark.Tail,()=>Command.SetMode(Op.Follow),Command.Mode==Op.Follow);
            OrderButton(Game.View.UsesAirOps&&AirOps.FixedWing(Command.Focus.kind)?"返航":"撤回",5,Mark.RallyHome,()=>Command.Order(Op.Retreat));
            OrderButton("追加",6,Mark.AddSquad,()=>{Command.Multi=!Command.Multi;Command.Remove=false;dirty=true;},Command.Multi);
            OrderButton("剔除",7,Mark.RemoveSquad,()=>{Command.Remove=!Command.Remove;Command.Multi=false;dirty=true;},Command.Remove);
            OrderButton("连续",8,Mark.Chain,()=>{Command.Chain=!Command.Chain;dirty=true;},Command.Chain);
            if(Game.View.UsesManeuvers)
            {
                if(miners)OrderButton("自动采矿",9,Mark.Loop,Command.ResumeHarvest);
                else OrderButton("强攻",9,Mark.Force,()=>Command.SetMode(Op.ForceFire),Command.Mode==Op.ForceFire);
                OrderButton("强移",10,Mark.Thrust,()=>Command.SetMode(Op.Move),Command.Mode==Op.Move);
                OrderButton("分散",11,Mark.Scatter,()=>Command.Order(Op.Scatter));
                top+=57;
            }
            if(!miners&&Game.View.UsesFieldDamage&&attack&&force)
                StartCoroutine(WatchFireOrders(Command,attack,force));
            if(vehicle)return;
            if(Command.HasInfantry)
                ui.Button(special==Kind.Spy?"搭乘运兵车":"登车 / 驻楼",8,top+172,327,46,()=>Command.SetMode(Op.Board),
                    Command.Mode==Op.Board?Amber:Steel,Command.Mode==Op.Board?Ink:Mint,Mark.Outpost,16,true);
            if(Command.Nearby.Count>1)
            {
                int count=Mathf.Min(3,Command.Nearby.Count);
                for(int j=0;j<count;j++)
                {
                    int id=Command.Nearby[j];
                    var nearby=Game.View.Find(id).kind;
                    var unitName=Catalog.Get(nearby,Game.Me.faction).name;
                    var pick=ui.Button("",8+j*111,-60,105,48,()=>Command.Select(id),Steel);
                    pick.name="Btn·"+unitName;
                    var old=ui.In((RectTransform)pick.transform);
                    CardImage(nearby,Game.Me.faction,2,3,49,40);
                    ui.Mid(unitName,52,0,51,48,13,Text,true).textWrappingMode=TMPro.TextWrappingModes.Normal;
                    ui.In(old);
                }
            }
            else ui.Button("取消选择",8,-60,327,48,()=>Command.Cancel(true),Ink,Muted,Mark.Cross,16);
        }
        // Keep the pointer target stable when status or ammunition changes.
        readonly TMPro.TextMeshProUGUI[] berths=new TMPro.TextMeshProUGUI[2];
        readonly int[] apronIds=new int[2];
        void ClearApron()
        {
            for(int i=0;i<2;i++){berths[i]=null;apronIds[i]=0;}
        }
        static string FlightName(FlightStage stage)=>stage switch
        {
            FlightStage.Ready=>"待命",FlightStage.Takeoff=>"起飞",FlightStage.Sortie=>"出击",
            FlightStage.Returning=>"返航",FlightStage.Landing=>"降落",FlightStage.Rearming=>"补给",
            FlightStage.Diverting=>"寻找备降场",_=>""
        };
        void AirportPanel(EntityState field,float top)
        {
            for(int i=0;i<2;++i)
            {
                int index=i;
                var card=ui.Button("",9+i*166,top,160,46,()=>{
                    int id=apronIds[index];
                    var unit=Game.View.Find(id);
                    if(id==0||unit.id!=id||unit.owner!=Game.Self||unit.airfield!=field.id)
                    {Note("每座机场有两个机位，轰炸机需占用两个");return;}
                    Command.Select(id);Rig.Seek(new Vector2(unit.x,unit.z));
                },Steel);
                card.name="Btn·机位"+(index+1);
                var old=ui.In(card.GetComponent<RectTransform>());
                ui.Badge(Mark.HangarSlot,4,11,23,Mint);
                berths[i]=ui.Mid("",29,1,127,44,15,Mint,true);
                ui.In(old);
            }
            RefreshApron(field);
        }
        void RefreshApron(EntityState field)
        {
            int used=0;
            foreach(var e in Game.View.Renderable())
            {
                if(e.owner!=Game.Self||e.airfield!=field.id||!AirOps.FixedWing(e.kind)||used>=2)continue;
                for(int j=0;j<AirOps.Slots(e.kind)&&used<2;j++,used++)
                {
                    apronIds[used]=e.id;
                    berths[used].text=j==0?CurrentDef(e.kind).name+"  "+FlightName(e.flight):"双机位  ·  "+e.cargo+" 发";
                    berths[used].color=e.flight==FlightStage.Ready?Mint:Amber;
                }
            }
            if(field.queue!=null)foreach(var k in field.queue)
                for(int j=0;j<AirOps.Slots(k)&&used<2;j++,used++)
                {
                    apronIds[used]=0;
                    berths[used].text=CurrentDef(k).name+"  预留";
                    berths[used].color=Amber;
                }
            for(;used<2;++used)
            {
                apronIds[used]=0;
                berths[used].text="空机位  0"+(used+1);
                berths[used].color=Muted;
            }
        }
        int Recipes(Kind type)
        {
            int n=0;foreach(var k in Catalog.UnitsFor(Game.View))if(Listed(k)&&CurrentDef(k).producer==type)n++;
            return n;
        }
        float FacilityHeight(EntityState b)
        {
            if(b.progress<1000)return 129;
            if(b.kind==Kind.Lab)return 352;
            return 131+(Recipes(b.kind)+1)/2*63+(Recipes(b.kind)>0?104:0)+(b.kind==Kind.Hangar&&Game.View.UsesAirOps?52:0);
        }
        void FacilityPanel(EntityState b,float top)
        {
            if(b.progress<1000)
            {
                ui.Button("取消施工并退款",9,top,326,56,()=>Command.Facility(Op.Cancel,b.kind),Steel,Text,Mark.Back,17);
                return;
            }
            if(b.kind==Kind.Lab)
            {
                int tech=Game.Me.tech;
                for(int n=1;n<=2;n++)
                {
                    int t=n;
                    float y=top+(n-1)*106;
                    string name=Catalog.TechName(t,Game.Me.faction);
                    ui.Button(name+(tech==0?"    "+Catalog.ResearchCost+" 晶":tech==n?"  已研发":"  已互斥"),9,y,326,44,
                        tech==0?()=>Ask("本局仅可选一条路线，确认研发"+name+"？",()=>{
                            Open(Page.Board);Command.Facility(Op.Research,Kind.None,t);
                        }):null,Deck,Amber,Mark.Tech,17);
                    ui.Wrap(Catalog.TechDescription(n),14,y+49,314,55,15,Muted);
                }
            }
            else
            {
                if(b.kind==Kind.Hangar&&Game.View.UsesAirOps)
                {
                    AirportPanel(b,top);
                    top+=52;
                }
                int slot=0;
                foreach(var k in Catalog.UnitsFor(Game.View))
                {
                    if(!Listed(k))continue;
                    var d=CurrentDef(k);
                    if(d.producer!=b.kind)continue;
                    float x=9+slot%2*166,y=top+slot/2*63;
                    var button=ui.Button("",x,y,160,58,()=>PlanCard(d),Deck);
                    var old=ui.In(button.GetComponent<RectTransform>());
                    StudioIcon(d,button);
                    ui.In(old);slot++;
                }
                if(slot>0)TrainingTray(top+(slot+1)/2*63+1);
            }
            panelRepair=ui.Button(b.repairing?"停修":"维修",9,-57,103,47,()=>ToggleRepair(b.id,b.repairing),Deck,Text,Mark.Repair,15);
            if(Recipes(b.kind)>0)ui.Button("集结",119,-57,103,47,()=>Command.SetMode(Op.Rally),Deck,Mint,Mark.Outpost,15);
            if(b.kind!=Kind.Core)ui.Button("出售",229,-57,105,47,()=>ConfirmSale(b),Deck,Danger,Mark.Bin,15);
        }
        void ConfirmSale(EntityState b)
        {
            if(b.id!=Command.Primary)return;
            b=Command.Focus;
            if(b.kind==Kind.Core||!CanService(b))return;
            bool lastRefinery=Game.View.UsesRefinerySlots&&b.kind==Kind.Depot&&!HasRefinery(Game.View,b.id);
            Ask(lastRefinery?"这是最后一座精炼厂，售出后采矿车将无法交矿。确认出售？":
                b.kind==Kind.Hangar&&AirOps.Assigned(Game.View,b.id)>0?"出售机场会损失停场飞机，空中机组将尝试备降。确认出售？":"确认出售该建筑？",()=>{
                Open(Page.Board);
                var current=Command.Focus;
                if(current.id==b.id&&current.kind==b.kind&&CanService(current))Command.Facility(Op.Sell);
            });
        }
    }
}
