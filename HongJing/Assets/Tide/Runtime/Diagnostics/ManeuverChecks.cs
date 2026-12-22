#if !TIDE_PUBLIC
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Tide.Sim;
namespace Tide.Client
{
    // Hidden smoke-test players often have no foreground focus. Only this
    // virtual test keyboard may accept input in that case. Real devices keep
    // their normal focus policy, and none of this ships in TIDE_PUBLIC.
    [UnityEngine.InputSystem.Layouts.InputControlLayout(stateType=typeof(KeyboardState),canRunInBackground=true)]
    public sealed class ManeuverProbeKeyboard : Keyboard { }

    public sealed partial class TideGame
    {
        IEnumerator RefineryChecks()
        {
            var config=new MatchConfig{map=6,seed=42,credits=1400,seats=new[]{
                new Seat{team=0,name="红岸",faction=0},new Seat{team=1,name="北陆",faction=1}}};
            Begin(new Battle(config));
            yield return LayoutReady();
            var depot=Owned(Kind.Depot);
            var truck=Owned(Kind.Harvester);
            Command.Select(truck.id);
            Rig.SetSize(6.0f,true);
            FocusPoint(depot.x,depot.z+1.7f);
            Check(Game.View.UsesRefinerySlots&&depot.id>0&&truck.id>0,"refinery match with two starter trucks");
            bool Loading()=>Command.Focus.train==1&&Command.Focus.cargo>0;
            yield return new WaitUntil(()=>Loading()||Game.View.tick>220);
            Check(Loading()&&Game.Me.gathered==0,"driving back with unpaid ore");
            yield return Picture("01-return",.055f);
            yield return new WaitUntil(()=>Command.Focus.train>480||Game.View.tick>260);
            var h=Command.Focus;
            Check(h.train>480&&h.cargo==72&&Game.Me.gathered==0&&
                Mathf.Abs(h.x-depot.x)==1&&Mathf.Abs(h.z-depot.z)==2.5f&&h.dx==depot.x&&h.dz==depot.z,
                "aligned at own hopper without early credit");
            Check(orderText.text.Contains("卸矿")&&orderText.text.Contains("待入账"),"unloading progress visible");
            yield return Picture("02-unload",.06f);
            yield return new WaitUntil(()=>Game.Me.gathered>=144||Game.View.tick>360);
            Check(Game.Me.gathered==144&&Game.Me.credits==1544,"two complete deliveries credited exactly once");
            yield return Picture("03-paid",.18f);
        }

        IEnumerator ManeuverChecks()
        {
            var config=new MatchConfig{map=0,seed=42,credits=5000,seats=new[]{
                new Seat{team=0,name="红岸",faction=0},new Seat{team=1,name="北陆",faction=1}}};
            Options.leftOrders=false;Options.customKeys=false;
            Begin(new Battle(config));
            yield return LayoutReady();
            var guard=Owned(Kind.Guard);
            var ore=Game.View.Renderable().First(e=>e.kind==Kind.Ore);
            var truck=Owned(Kind.Harvester);
            Command.Select(guard.id);
            var mine=FocusPoint(ore.x,ore.z,.72f);
            Cmd issued=null;
            Game.Sent+=command=>issued=command;
            TapAt(mine,false,true);
            Check(issued!=null&&issued.op==Op.Move&&issued.target==0,"mine hit without miner moves group");
            Command.Order(Op.Stop);
            Command.Select(truck.id);
            TapAt(mine,false,true);
            Check(issued.op==Op.Harvest&&issued.target==ore.id,"miner still targets central seam");
            Command.Select(guard.id);
            yield return LayoutReady();
            InputSystem.RegisterLayout<ManeuverProbeKeyboard>();
            var key=InputSystem.AddDevice<ManeuverProbeKeyboard>();
            void CheckKey(Key press)
            {
                key.MakeCurrent();
                Check(key.enabled && key.canRunInBackground && Keyboard.current==key &&
                      key[press].isPressed && key[press].wasPressedThisFrame,
                      "virtual key "+press+" / focused="+Application.isFocused);
            }
            IEnumerator Stroke(params Key[] keys)
            {
                InputSystem.QueueStateEvent(key,new KeyboardState(keys));
                yield return null;
                foreach(var pressed in keys)CheckKey(pressed);
                input.ReadKeys(.016f);
                InputSystem.QueueStateEvent(key,new KeyboardState());
                yield return null;
            }
            try
            {
                Rig.SetSize(10,true);Rig.Seek(new Vector2(16,12),true);
                yield return Stroke(Key.T);
                Check(Command.Selected.Count>=2&&Command.Selected.All(id=>Game.View.Find(id).kind==Kind.Guard),"T same class");
                yield return Stroke(Key.LeftCtrl,Key.Digit3);
                int selected=Command.Selected.Count;
                Command.Cancel(true);
                yield return Stroke(Key.Digit3);
                Check(Command.Selected.Count==selected&&Command.Groups[2].Count==selected,"Ctrl 3 store and recall");
                yield return Stroke(Key.LeftCtrl,Key.Digit0);
                Check(Command.Groups[9].Count==selected,"Ctrl 0 stores tenth group");
                Command.Cancel(true);
                yield return Stroke(Key.Digit0);
                Check(Command.Selected.Count==selected,"digit 0 recalls tenth group");
                yield return Stroke(Key.LeftCtrl,Key.F2);
                var place=Rig.Center;
                Rig.Seek(new Vector2(38,40),true);
                yield return Stroke(Key.F2);
                Check((Rig.Desired-place).sqrMagnitude<.001f,"location bookmark");
                yield return Stroke(Key.G);
                Check(issued.op==Op.Hold,"G hold");
                yield return Stroke(Key.X);
                Check(issued.op==Op.Scatter,"X scatter");
                yield return Stroke(Key.S);
                Check(issued.op==Op.Stop,"S stop");
                yield return Stroke(Key.Z);
                Check(Command.Mode==Op.Patrol,"Z patrol");
                TapAt(FocusPoint(20,14),false,true);
                Check(issued.op==Op.Patrol,"patrol issued on custom route");
                yield return Stroke(Key.S);
                InputSystem.QueueStateEvent(key,new KeyboardState(Key.LeftCtrl));
                yield return null;
                CheckKey(Key.LeftCtrl);
                TapAt(FocusPoint(16,12),false);
                Check(issued.op==Op.ForceFire&&issued.target==0,"Ctrl left ground fire at coordinates");
                InputSystem.QueueStateEvent(key,new KeyboardState(Key.LeftAlt));
                yield return null;
                CheckKey(Key.LeftAlt);
                TapAt(FocusPoint(19,14),false,true);
                Check(issued.op==Op.Move&&issued.target==0,"Alt right through move");
                yield return Stroke(Key.S);
                yield return Stroke(Key.R);
                Check(category==2,"R vehicle category");
                yield return Picture("01-vehicle",.051f);
                yield return Stroke(Key.E);
                Check(category==1,"E infantry category");
                yield return Stroke(Key.U);
                Check(category==3,"U aviation category");
                yield return Stroke(Key.Q);
                Check(category==0&&construction,"Q structure palette");
            }
            finally
            {
                InputSystem.RemoveDevice(key);
                InputSystem.RemoveLayout(nameof(ManeuverProbeKeyboard));
            }
            var pref=new ClientOptions();
            Check(pref.PanAtEdge(true)&&!pref.PanAtEdge(false),"default fullscreen edges only");
            pref.edge=true;Check(pref.PanAtEdge(false),"window edge opt in");
            pref.suppressEdge=true;Check(!pref.PanAtEdge(true),"edge disable");
            for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)
            {
                var expected=new Vector2(x,y).normalized;
                var actual=BattleInput.EdgeDirection(new Vector2((x+1)*960,(y+1)*540),1920,1080);
                Check((actual-expected).sqrMagnitude<.001f,"edge direction "+x+" "+y);
            }
            Check(BattleInput.EdgeDirection(new Vector2(1921,240),1920,1080)==Vector2.zero,"mouse outside client");
            SelectCategory(0);
            Command.Cancel(true);Command.Select(guard.id);
            yield return LayoutReady();
            if(Desktop)
            {
                var btn=ui.Base.GetComponentsInChildren<UnityEngine.UI.Button>().FirstOrDefault(b=>b.name=="Btn·强攻");
                var tip=btn?btn.GetComponent<HoverDetails>():null;
                Check(tip!=null,"force-fire hint component");
                if(tip!=null)
                {
                    int commands=Game.Commands;
                    tip.OnPointerEnter(null);
                    hoverSince=Time.unscaledTime-.32f;
                    HoverCard();
                    Check(details.gameObject.activeSelf&&modelName.text.Contains("强制")&&modelCost.text.Contains("Ctrl"),
                        "desktop hover explains Ctrl force fire");
                    yield return Picture("01b-aim",.06f);
                    tip.OnPointerExit(null);
                    Check(!details.gameObject.activeSelf&&Game.Commands==commands,"hover leaves no order or overlay");
                }
            }
            yield return PressUI("强攻");
            yield return LayoutReady();
            Check(orderText.text.Contains("强制开火")&&orderText.text.Contains("地面"),"touch prompts a fixed point");
            yield return Picture("01c-point",.044f);
            TapAt(FocusPoint(17,13),true);
            Check(issued.op==Op.ForceFire&&issued.target==0,"touch force fire");
            yield return Picture("02-suppress",.14f);
            yield return PressUI("强移");
            yield return LayoutReady();
            Check(orderText.text.Contains("碾压"),"touch distinguishes through move");
            TapAt(FocusPoint(19,13),true);
            Check(issued.op==Op.Move,"touch through move");
            yield return PressUI("分散");
            Check(issued.op==Op.Scatter,"touch scatter");
            Command.Order(Op.Stop);
            Command.Cancel(true);
            // Run the very same match commands used in play, with no AI or
            // synthetic art. Captures are taken in the normal battle camera.
            bool BuildAt(Kind k)
            {
                for(int z=4;z<=22;z++)for(int x=5;x<=21;x++)
                {
                    if(Rules.CanBuild(Game.Map,Game.Placement,k,x,z)!="")continue;
                    if(Command.Submit(new Cmd{op=Op.Build,kind=k,x=x,z=z}))return true;
                }
                return false;
            }
            void AdvanceSteps(int n)
            {
                for(int i=0;i<n;i++)Game.Advance(.05001f);
            }
            Check(BuildAt(Kind.Turbine),"power plant site");
            AdvanceSteps(145);
            Check(BuildAt(Kind.Barracks),"barracks A site");
            AdvanceSteps(135);
            Check(BuildAt(Kind.Barracks),"barracks B site");
            AdvanceSteps(145);
            var barracks=Owned(Kind.Barracks);
            if(barracks.id==0){Check(false,"barracks missing");yield break;}
            Rig.Seek(new Vector2(13,11),true);
            Command.Select(barracks.id);
            for(int i=0;i<32;i++)Check(Command.Facility(Op.Train,i==30?Kind.Scout:Kind.Guard),"training slot "+(i+1));
            Check(Command.Focus.queue.Length==32&&PlantBonus(Kind.Barracks)==15,"32 jobs and double facility bonus");
            yield return Picture("03-max-queue",.044f);
            var deck=actions;
            for(int slide=0;slide<5;slide++)
            {
                trayNext.onClick.Invoke();yield return null;
            }
            Check(queuePage==5&&actions==deck,"sixth queue page without rebuilding deck");
            yield return Picture("04-last-page",.044f);
            yield return PressUI("取消排队31");
            Check(Command.Focus.queue.Length==31&&!Command.Focus.queue.Contains(Kind.Scout),"cancel exact item on sixth page");
            while(Command.Focus.queue.Length>0)if(!Command.Facility(Op.Cancel))break;
            Check(Command.Focus.queue.Length==0,"release remaining jobs");
            yield return LayoutReady();
            SelectCategory(1);
            yield return PressUI("训练",Kind.Guard);
            yield return PressUI("训练",Kind.Guard);
            Check(Game.View.Renderable().Count(e=>e.owner==0&&e.kind==Kind.Barracks&&e.queue.Length>0)==2,"production spreads over two barracks");
            yield return Picture("05-parallel",.071f);
            yield return PressUI("×5");
            yield return LayoutReady();
            Check(batchFive&&!refundCard,"mobile batch toggle");
            yield return PressUI("训练",Kind.Guard);
            var loads=Game.View.Renderable().Where(e=>e.owner==0&&e.kind==Kind.Barracks).Select(e=>e.queue.Length).OrderBy(x=>x).ToArray();
            Check(loads.Length==2&&loads[0]==3&&loads[1]==4,"five new jobs split across producers");
            yield return Picture("05b-batch",.071f);
            if(Desktop)
            {
                yield return PressUI("取消排队");
                yield return LayoutReady();
                Check(!batchFive&&refundCard,"refund mode disarms batch");
                yield return PressUI("训练",Kind.Guard);
            }
            else
            {
                yield return PressUI("撤销"+Kind.Guard);
                Check(batchFive&&!refundCard,"one tap cancel keeps mobile batch setting");
            }
            Check(issued.op==Op.Cancel&&issued.kind==Kind.Guard&&Game.View.Renderable().Where(e=>e.owner==0&&e.kind==Kind.Barracks).All(e=>e.queue.Length==3),"cancel one recipe in longest queue");
            SelectCategory(0);
            Game.Speed=1;
            // Drive an opponent into the defences with an ordinary world command.
            var scout=Game.Simulation.View(1).entities.First(e=>e.owner==1&&e.kind==Kind.Scout);
            Command.Troops(false);Command.Order(Op.Hold);Command.Cancel(true);
            var w=Game.Simulation;
            string reason=w.Submit(1,new Cmd{op=Op.Move,ids=new[]{scout.id},x=guard.x,z=guard.z});
            Check(reason=="","enemy scout dispatched "+reason);
            for(int t=0;t<2600&&Game.View.Find(scout.id).id==0;t+=3)AdvanceSteps(3);
            var inbound=Game.View.Find(scout.id);
            Check(inbound.id!=0,"incoming scout visible");
            if(inbound.id!=0)
            {
                Rig.SetSize(4.2f,true);
                Rig.Seek(new Vector2(inbound.x,inbound.z),true);
                int until=Game.View.tick+450;
                while(Game.View.tick<until&&Game.View.Find(scout.id).id!=0)
                {
                    inbound=Game.View.Find(scout.id);
                    Rig.Seek(new Vector2(inbound.x,inbound.z),true);
                    yield return null;
                }
                yield return Picture("06-fall",.21f);
                Check(Fleet.FallenCount>0&&Fleet.DrawnFallen>0&&Game.View.Find(scout.id).id==0,"no live actor, visible fallen soldier");
                yield return Picture("07-grounded",.87f);
                AdvanceSteps(160);
                yield return Picture("08-cleared",.063f);
                Check(Fleet.FallenCount==0&&Fleet.DrawnFallen==0,"bodies expire");
            }

            Rig.SetSize(8f,true);
            Rig.Seek(new Vector2(13,11),true);
            Command.Plan(Kind.Turbine);
            Check(Command.Problem==""&&!Command.NarrowLane,"touch suggestion leaves a road open");
            var lanes=new LanePreview(Game.Map);
            Vector2 aisle=default;
            for(int z=3;z<=24 && aisle==default;z++)
                for(int x=3;x<=24;x++)
                {
                    int gap=CommandPost.LaneGap(Game.Placement,Kind.Turbine,x,z);
                    if(gap>=2 && gap<=3 && Rules.CanBuild(Game.Map,Game.Placement,Kind.Turbine,x,z)=="" &&
                       !lanes.Cuts(Game.Placement,Kind.Turbine,x,z))
                    {aisle=new Vector2(x,z);break;}
                }
            Check(aisle!=default,"legal one-way ore lane found");
            if(aisle!=default)
            {
                FocusPoint(aisle.x,aisle.y);
                Command.Preview(aisle);
                yield return LayoutReady();
                Check(!Command.NarrowLane&&!Command.CutsLane&&Command.Problem=="" &&
                      Command.MineGap>=2&&Command.MineGap<=3&&orderText.text.Contains("会车") &&
                      orderText.text.Contains(Command.MineGap+" 格"),"mining lane allows one truck, advises passing space");
                yield return Picture("09a-passing",.071f);
            }
            Vector2 tight=default;
            for(int z=6;z<=20 && tight==default;z++)
                for(int x=6;x<=20;x++)
                    if(Rules.CanBuild(Game.Map,Game.Placement,Kind.Turbine,x,z)=="" &&
                       CommandPost.CrowdsLane(Game.Placement,Kind.Turbine,x,z)&&
                       !lanes.Cuts(Game.Placement,Kind.Turbine,x,z))
                    {tight=new Vector2(x,z);break;}
            Check(tight!=default,"narrow but legal site found");
            if(tight!=default)
            {
                FocusPoint(tight.x,tight.y);
                Command.Preview(tight);
                yield return LayoutReady();
                Check(Command.NarrowLane&&!Command.CutsLane&&Command.Problem=="","traffic warning is advisory");
                yield return Picture("09-lane",.071f);
                Check(Command.Confirm()&&!Command.NarrowLane&&Command.MineGap==4,"manual placement still allowed and warning cleared");
            }
            Rig.SetSize(11.2f,true);
            Rig.Seek(new Vector2(16,16),true);
            Command.Plan(Kind.Spire);
            yield return LayoutReady();
            Check(Command.Problem==""&&Fleet.Coverage.sight==14&&Fleet.Coverage.range==9.75f,"tower projected reach");
            yield return Picture("11-tower-preview",.12f);
            Check(Command.Confirm(),"construct previewed tower");
            AdvanceSteps(159);
            var tower=Owned(Kind.Spire);
            Check(tower.id>0&&tower.progress==1000,"tower ready");
            Command.Select(tower.id);
            Rig.Seek(new Vector2(tower.x,tower.z),true);
            yield return LayoutReady();
            Check(Fleet.Coverage.range==9.75f&&Fleet.Coverage.sight==14,"own tower circles");
            yield return Picture("12-tower-range",.12f);
            Command.Cancel(true);
            yield return LayoutReady();
            Check(Fleet.Coverage.sight==0,"release tower circles");
            var live=Game.Me;
            live.used=live.power;
            var spare=new DefenceReach(CurrentDef(Kind.Spire),live,true,Game.View.UsesTowerRange);
            var ground=new DefenceReach(CurrentDef(Kind.Flak),live,true,Game.View.UsesTowerRange);
            Check(!spare.powered&&spare.sight==11&&spare.range==9.75f&&!ground.powered&&ground.sight==6&&ground.range==0,
                "preview predicts power shortfall for both defences");
            var oldTower=new DefenceReach(CurrentDef(Kind.Spire),live,true,false);
            Check(oldTower.sight==8&&oldTower.range==6,"earlier saves keep their emergency tower circles");
            if(Fleet.Low)
            {
                Rig.SetSize(7.2f,true);
                Rig.Seek(new Vector2(13,11),true);
                yield return Picture("10-close",.06f);
                Check(Fleet.CloseDetails>0 && Fleet.CloseDetails<=55,"bounded close detail at the base "+Fleet.CloseDetails);
                if(Rig.MaxSize>10.5f)
                {
                    Rig.SetSize(Rig.MaxSize,true);
                    yield return LayoutReady();
                    Check(Fleet.CloseDetails==0,"strategic view restores lightweight meshes");
                }
            }
            int prior=Game.Commands;
            var trucks=Game.View.Renderable().Where(e=>e.kind==Kind.Harvester&&e.owner==Game.Self).ToArray();
            Check(trucks.Length>1,"multiple local trucks for HUD");
            yield return PressUI("轮选矿车");
            int firstTruck=Command.Primary;
            Check(trucks.Any(t=>t.id==firstTruck)&&Command.Selected.Count==1,"wallet focuses an owned truck");
            yield return PressUI("轮选矿车");
            Check(firstTruck!=Command.Primary&&trucks.Any(t=>t.id==Command.Primary)&&Game.Commands==prior,
                "second press changes truck without orders");
            HaulStatus(new Snapshot{tick=deliveryTick+60*World.Hz});
            Check(haulIndicator.Type==Mark.Alert,"notice after 60s without any deposit");
            HaulStatus(new Snapshot{tick=deliveryTick+1});
            Check(haulIndicator.Type==Mark.Truck,"alert clears on delivery");
            Rig.SetSize(9.3f,true);
            yield return Picture("13-truck",.53f);
            Check(Command.OnlyTrucks&&ui.Base.GetComponentsInChildren<UnityEngine.UI.Button>()
                .All(b=>b.name!="Btn·强攻"&&b.name!="Btn·进攻"),"no attack controls for unarmed trucks");
            yield return PressUI("指定矿");
            Check(Command.Mode==Op.Harvest,"deliberate manual mining mode");
            Command.Dispatch(new Vector2(8,8));
            Check(Game.Commands==prior&&Command.Mode==Op.Harvest,"missing pit keeps current route and mode");
            Command.Dispatch(new Vector2(ore.x,ore.z),ore.id);
            Check(Game.Commands==prior+1&&Command.Mode==Op.None,"explicit mining dispatch");
            yield return PressUI("停止");
            yield return PressUI("自动采矿");
            Check(Game.Commands==prior+3&&Command.Focus.order==Op.Harvest&&Command.Mode==Op.None&&
                issued.kind==Kind.Harvester&&issued.target==0&&!issued.append,"single tap resumes automatic mining");
            AdvanceSteps(World.Hz+3);
            Check(Command.Focus.order==Op.Harvest&&(Command.Focus.target>0||Command.Focus.cargo>0),
                "resumed worker en route to mine or drop-off");

            Command.Plan(Kind.Turbine);
            Vector2 cut=default;
            var frame=Game.Placement;
            for(int z=2;z<=28&&cut==default;z++)
                for(int x=2;x<=28;x++)
                    if(Rules.CanBuild(Game.Map,frame,Kind.Turbine,x,z)==""&&lanes.Cuts(frame,Kind.Turbine,x,z))
                    {cut=new Vector2(x,z);break;}
            Check(cut!=default,"legal building that severs a vehicle lane");
            if(cut!=default)
            {
                FocusPoint(cut.x,cut.y);
                Command.Preview(cut);
                yield return LayoutReady();
                Check(Command.CutsLane&&Command.NarrowLane&&Command.Problem=="","road cut warns, still legal");
                yield return Picture("14-block",.1f);
                Check(Command.Confirm()&&!Command.CutsLane,"roadblock remains a tactical option");
            }
            Command.Cancel(true);

            // Two real trucks, an ordinary opening mine and a real depletion.
            foreach(var worker in trucks)Command.Select(worker.id,true);
            Command.Order(Op.Harvest,new Vector2(ore.x,ore.z),ore.id);
            int waiting=0;
            for(int i=0;i<300&&waiting==0;i++)
            {
                AdvanceSteps(World.Hz);
                var site=Game.View.Find(ore.id);
                if(site.hp!=0||site.train<=0)continue;
                foreach(var a in trucks)
                {
                    var h=Game.View.Find(a.id);
                    if(h.order==Op.Harvest&&h.target==site.id&&h.cargo==0){waiting=h.id;break;}
                }
            }
            Check(waiting>0,"assigned truck waits after actual depletion");
            if(waiting>0)
            {
                Command.Select(waiting);
                FocusPoint(ore.x,ore.z);
                yield return LayoutReady();
                Check(orderText.text.Contains("等矿")&&orderText.text.Contains("秒回补"),"watch replenishment from a waiting truck");
                yield return Picture("15-waiting",.127f);
                AdvanceSteps(Game.View.Find(ore.id).train+1);
                yield return LayoutReady();
                Check(Game.View.Find(ore.id).hp>0&&!orderText.text.Contains("等矿"),"countdown removed when mine resumes");
            }
        }
    }
}
#endif
