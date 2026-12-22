#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Diagnostics;
using UnityEngine;
using Tide.Sim;
namespace Tide.Client
{
    public sealed partial class TideGame
    {
        Vector2 FocusPoint(float x,float z,float lift=0)
        {
            Vector2 aim=new Vector2(Screen.width*.435f,Screen.height*.523f);
            var site=new Vector2(x,z);
            Rig.Seek(site-(Rig.Ground(aim)-Rig.Center),true);
            return Rig.Pixel(x,z,lift);
        }
        void TapAt(Vector2 at,bool finger,bool right=false)
        {
            long start=Stopwatch.GetTimestamp();
            input.Down(at,finger,right);
            input.Up(at);
            feedbackMs.Add((Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency);
            extraSteps++;
        }
        Vector2 MiniPixel(int x,int z)
        {
            var r=input.Minimap;
            return ui.UIToScreen(new Vector2(r.x+r.width*x/(Game.Map.width-1),r.yMax-r.height*z/(Game.Map.height-1)));
        }
        IEnumerator LayoutReady()
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            input.Cancel();
        }
        EntityState Owned(Kind k)=>Game.View.Renderable().FirstOrDefault(e=>e.owner==Game.Self&&e.kind==k);
        IEnumerator WaitBuilt(Kind k)
        {
            int deadline=Game.View.tick+600;
            yield return new WaitUntil(()=>Game.Over||Game.View.tick>=deadline||Owned(k).progress==1000);
            Check(Owned(k).progress==1000,"operational "+k);
        }
        IEnumerator PlaceFromPanel(Kind k,int x,int z,bool finger)
        {
            int spent=Game.Me.spent,n=Game.Commands;
            Command.Cancel(true);yield return LayoutReady();
            if(compact||!ui.Base.GetComponentsInChildren<UnityEngine.UI.RawImage>().Any(i=>i.name==k.ToString()))
                yield return PressUI("建造");
            yield return PressUI("蓝图",k);
            yield return LayoutReady();
            Check(Command.Blueprint==k,"placement mode "+k);
            var at=FocusPoint(x,z);
            if(finger)at.y-=Options.PlanLift*ui.Scale;
            var first=at+new Vector2(-64*ui.Scale,11*ui.Scale);
            if(finger)
            {
                if(ui.Split)
                {
                    Vector2 offLimits=ui.UIToScreen(new Vector2((ui.GapStart+ui.GapEnd)*.5f,H*.53f));
                    Vector2 siteBefore=Command.Site;
                    input.Down(offLimits,true);
                    bool ignored=input.ActionState==BattleInput.Track.Ignore;
                    input.Drag(at);input.Up(at);extraSteps++;
                    Check(ignored&&Command.Site==siteBefore&&Game.Commands==n&&Game.Me.spent==spent,"touch started on hinge must not place "+k);
                }
                Check(!ui.Obstructed(first)&&!ui.Obstructed(at),"placement uses uninterrupted surface "+k);
                input.Down(first,true);input.Drag(at);
                input.Up(at);extraSteps++;
                Check(Game.Commands==n&&Game.Me.spent==spent,"touch release only previews "+k);
                if(k==Kind.Turbine)
                {
                    // Scripted games skip Poll. Drive its hover path directly
                    // with a parked cursor, including after the 3-frame guard.
                    var site=new Vector2(x,z);
                    for(int frame=0;frame<6;frame++)
                    {
                        yield return null;
                        input.MouseHover(first,Vector2.zero,0,1f/60);
                    }
                    Check(input.TouchUsed&&Command.Site==site&&Command.Problem==""&&
                        Game.Commands==n&&Game.Me.spent==spent,"touch preview survives parked mouse after lift");
                    var ground=Rig.Ground(first);
                    var other=new Vector2(Rules.Snap(ground.x),Rules.Snap(ground.y));
                    input.MouseHover(first,first-at,0,1f/60);
                    Check(!input.TouchUsed&&other!=site&&Command.Site==other&&Game.Commands==n,
                        "deliberate mouse movement resumes unlifted grid hover");
                    input.Down(first,true);input.Drag(at);input.Up(at);extraSteps++;
                    Check(input.TouchUsed&&Command.Site==site&&Command.Problem==""&&
                        Game.Commands==n&&Game.Me.spent==spent,"touch retakes preview without charging");
                }
                if(Command.Site!=new Vector2(x,z)||Command.Problem!="")
                {
                    missed++;
                    Check(false,"snapped "+k+" "+Command.Site+" "+Command.Problem);
                    yield return Picture("missed-site-"+k,.04f);
                    yield break;
                }
                Check(true,"snapped "+k+" "+Command.Site);
                if(checkStage=="gestures"&&k==Kind.Barracks)
                {
                    TapAt(at,true);
                    Check(Command.Blueprint==k&&Game.Commands==n&&Game.Me.spent==spent,"first tap after a drag only arms the snapped cell");
                    TapAt(at,true);
                }
                else yield return PressUI("确认建造");
            }
            else TapAt(at,false);
            if(Game.Commands>n+1||Game.Me.spent-spent>Catalog.Get(k,Game.Me.faction).cost)duplicateCharges++;
            bool landed=Game.View.Renderable().Any(e=>e.owner==Game.Self&&e.kind==k&&Rules.Snap(e.x)==x&&Rules.Snap(e.z)==z);
            if(Game.Commands==n||!landed)missed++;
            Check(Game.Commands==n+1&&Game.Me.spent==spent+Catalog.Get(k,Game.Me.faction).cost&&
                Command.Blueprint==Kind.None,"one command one charge "+k);
            Check(landed,"building visible on intended tile "+k);
        }
        IEnumerator ExerciseGestures()
        {
            bool folded=Options.avoidFold;
            bool cutout=ui.CutoutPreview;
            Options.touchDeck=true;
            yield return PressUI("剧情战役");
            yield return PressUI("基础操作练习");
            for(int page=1;page<=5;page++)
            {
                yield return PressUI("触控指引");
                Check(touchLesson==page%5,"touch guide page "+page);
                if(page==1)yield return Picture("00-touch-help",.04f);
            }
            Game.Speed=4;
            yield return new WaitUntil(()=>Game.Me.gathered>0);
            Game.Speed=1;
            Check(Game.Me.gathered>0,"ore delivered");
            string trace=Path.Combine(report,"orders.csv");
            File.WriteAllText(trace,"frame,tick,sequence,op,count,target,x,z,spent\n");
            Game.Sent+=cmd=>File.AppendAllText(trace,FormattableString.Invariant(
                $"{Time.frameCount},{cmd.tick},{cmd.seq},{cmd.op},{cmd.ids?.Length??0},{cmd.target},{cmd.x:F2},{cmd.z:F2},{Game.Me.spent}\n"));
            yield return PlaceFromPanel(Kind.Turbine,16,10,true);
            yield return Picture("01-touch-placement",.05f);
            Game.Speed=4;
            yield return WaitBuilt(Kind.Turbine);
            yield return PlaceFromPanel(Kind.Barracks,11,16,true);
            yield return WaitBuilt(Kind.Barracks);
            yield return PlaceFromPanel(Kind.Yard,11,6,false);
            yield return WaitBuilt(Kind.Yard);
            if(Owned(Kind.Yard).id==0)yield break;
            Game.Speed=1;
            yield return LayoutReady();
            var barracks=Owned(Kind.Barracks);
            TapAt(FocusPoint(barracks.x,barracks.z,.72f),true);
            int prior=Game.Commands;
            var rally=FocusPoint(18,16);
            for(int x=19;x<26&&Command.Pick(rally,true,Options.TapRadius)!=0;x++)rally=FocusPoint(x,16);
            var rallySite=Rig.Ground(rally);
            TapAt(rally,true);
            var assignedSite=Owned(Kind.Barracks);
            Check(Command.Primary==barracks.id&&Game.Commands==prior+1&&
                Vector2.Distance(rallySite,new Vector2(assignedSite.dx,assignedSite.dz))<.05f,"tap ground after selecting barracks sets rally directly");
            yield return LayoutReady();
            var yard=Owned(Kind.Yard);
            TapAt(FocusPoint(yard.x,yard.z,.98f),true);
            Check(Command.Primary==yard.id,"touch select producer");
            int n=Game.Commands;
            yield return PressUI("训练",Kind.Mender);
            yield return PressUI("训练",Kind.Lancer);
            Check(Game.Commands==n+2&&Owned(Kind.Yard).queue.Length==2,"two distinct queue entries");
            yield return Picture("02-touch-production",.06f);
            yield return PressUI("撤销"+Kind.Lancer);
            Check(Game.Commands==n+3&&Owned(Kind.Yard).queue.Length==1,"right third cancels only one workshop job");
            yield return PressUI("训练",Kind.Lancer);
            yield return PressUI("集结");
            yield return LayoutReady();
            n=Game.Commands;
            TapAt(FocusPoint(18,12),true);
            Check(Game.Commands==n+1&&Command.Mode==Op.None,"rally point");
            var direct=Command.Primary;
            int assigned=Game.Commands;
            yield return PressUI("步兵");
            yield return PressUI("前线补员",Kind.Guard);
            yield return PressUI("前线补员",Kind.Guard);
            yield return PressUI("撤销"+Kind.Guard);
            Check(Command.Primary==direct&&Owned(Kind.Barracks).queue.Length==1&&
                Game.Commands==assigned+3,"remote production and cancel keep selection");
            yield return PressUI("战车");
            yield return PressUI("前线补员",Kind.Lancer);
            Check(Command.Primary==direct&&Game.Commands==assigned+4,"switch production without home");
            yield return PressUI("生产");
            Game.Speed=4;
            yield return new WaitUntil(()=>Game.Me.produced>=2||Game.View.tick>2000);
            Game.Speed=1;
            Check(Game.Me.produced>=2,"production completed");
            var home=Owned(Kind.Core);
            yield return LayoutReady();
            TapAt(FocusPoint(home.x,home.z,2.28f),true);
            Check(Command.Primary==home.id,"tower visible high point is selectable");
            var patrol=Owned(Kind.Guard);
            var pick=FocusPoint(patrol.x,patrol.z,.33f);
            input.Cancel();n=Game.Commands;
            input.Down(pick,true);Check(!Command.Selected.Contains(patrol.id),"no order before lift");
            input.Up(pick);extraSteps++;
            if(Command.Primary!=patrol.id)missed++;
            Check(Command.Primary==patrol.id,"single selection");
            TapAt(pick,true);
            var candidates=Game.View.Renderable().Where(e=>e.owner==0&&e.kind==Kind.Guard)
                .Where(e=>{var p=Rig.Pixel(e.x,e.z);return p.x>=0&&p.x<=Screen.width&&p.y>=0&&p.y<=Screen.height;}).ToArray();
            Check(candidates.Length>1&&Command.Selected.SetEquals(candidates.Select(e=>e.id))&&Game.Commands==n,"double tap selects visible type");
            Command.Cancel(true);
            yield return PressUI("框选");
            yield return LayoutReady();
            pick=FocusPoint(patrol.x,patrol.z,.33f);
            Vector2 shift=new Vector2(47*ui.Scale,48*ui.Scale);
            input.Down(pick-shift,true);input.Drag(pick+shift);
            Check(box.gameObject.activeInHierarchy,"visible selection rectangle");
            var tint=box.GetComponent<UnityEngine.UI.Image>();
            Check(tint.color.a>.10f&&tint.color.a<.30f&&box.childCount==4&&
                !box.GetComponent<UnityEngine.UI.Outline>()&&!tint.raycastTarget,"four thin borders and single translucent fill");
            yield return Picture("02b-box",.035f);
            input.Up(pick+shift);extraSteps++;
            Check(Command.Selected.Contains(patrol.id)&&!Command.Box&&Game.Commands==n,"touch box commits once");
            if(!Command.Selected.Contains(patrol.id))missed++;
            Command.Cancel(true);
            yield return LayoutReady();
            pick=FocusPoint(patrol.x,patrol.z,.33f);
            input.Down(pick-shift,true);input.Drag(pick+shift);input.Up(pick+shift);extraSteps++;
            Check(Command.Selected.Contains(patrol.id)&&!Command.Box&&Game.Commands==n,"single drag when unselected selects troops without box button");
            Command.Troops(false);
            yield return LayoutReady();
            int troops=Command.Selected.Count;
            var groupAt=ui.UIToScreen(input.GroupSlots[1].center);
            TapAt(groupAt,true);
            Check(Command.Groups[1].Count==troops&&troops>=6,"tap empty slot registers group");
            input.Down(groupAt,true);yield return new WaitForSecondsRealtime(Options.SaveHold+.09f);input.Up(groupAt);extraSteps++;
            Check(Command.Groups[1].Count==0&&Command.Selected.Count==troops&&Game.Commands==n,"hold occupied slot clears group without deselecting troops");
            TapAt(groupAt,true);
            Command.Cancel(true);TapAt(groupAt,true);
            Check(Command.Selected.Count==troops,"tap recalls group");
            Rig.Seek(new Vector2(38,38),true);
            TapAt(groupAt,true);
            Check(Rig.Desired.x<28&&Rig.Desired.y<28,"double tap group recentres");
            yield return Picture("03-groups",.35f);
            input.Cancel();
            n=Game.Commands;
            var target=FocusPoint(26,24);
            TapAt(target,true);TapAt(target,true);
            if(Game.Commands>n+1)misorders+=Game.Commands-n-1;
            Check(Game.Commands==n+1,"double ground tap sends one move");
            yield return PressUI("撤回");
            Check(Game.Commands==n+2,"retreat");
            yield return LayoutReady();
            var mini=MiniPixel(35,35);
            n=Game.Commands;
            TapAt(mini,true);
            Check(Game.Commands==n&&(Rig.Center-new Vector2(35,35)).sqrMagnitude<.01f,"minimap camera only");
            yield return PressUI("进攻");
            yield return LayoutReady();
            TapAt(MiniPixel(21,23),true);
            Check(Game.Commands==n+1&&Command.Mode==Op.None,"explicit touch minimap order");
            n=Game.Commands;
            TapAt(MiniPixel(27,25),false,true);
            Check(Game.Commands==n+1,"secondary map order");
            Command.Order(Op.Stop);
            Command.Group(1,false);
            yield return LayoutReady();
            int anchors=Command.Selected.Count,before=Game.Me.spent;
            n=Game.Commands;
            bool originalMirror=Options.mirror;
            var centre=new Vector2(Screen.width*.385f,Screen.height*.516f);
            var delta=new Vector2(29,24)*ui.Scale;
            for(int j=0;j<12;j++)
            {
                input.Cancel();Rig.SetSize(8.45f,true);Rig.Seek(new Vector2(32,32),true);
                input.Down(centre,true);input.Drag(centre+delta);input.Up(centre+delta);extraSteps++;
                Check((Rig.Center-new Vector2(32,32)).magnitude>.1f,"pan "+j);
                input.Down(centre,true);
                var pt=Rig.Ground(centre);
                var span=new Vector2(33,0)*ui.Scale;
                input.Pinch(centre-span,centre+span);input.Pinch(centre-span*1.5f,centre+span*1.5f);
                input.Up(centre);extraSteps++;
                Check(Rig.Size<7.5f&&Vector2.Distance(pt,Rig.Ground(centre))<.045f,"pinch pivot "+j);
                input.Cancel();input.Down(centre,true);OnApplicationFocus(false);input.Up(centre);extraSteps++;
                input.Cancel();
                var money=ui.Base.Find("TideCrystals") as RectTransform;
                var start=RectTransformUtility.WorldToScreenPoint(bridge.worldCamera,money.TransformPoint(money.rect.center));
                input.Down(start,true);bool held=input.ActionState==BattleInput.Track.Ignore;
                input.Drag(centre);input.Up(centre);extraSteps++;
                Check(held,"HUD consumes touch "+j);
                input.Cancel();
                input.Down(centre,true);
                var saved=Rig.Center;
                Options.mirror=j%2==0?!originalMirror:originalMirror;
                Options.touchDeck=(j&2)==0;
                ui.CutoutPreview=j%2==0?!cutout:cutout;
                Options.avoidFold=j%2==0?!folded:folded;
                Configure();Open(Page.Board);input.Up(centre);extraSteps++;
                yield return LayoutReady();
                Check((Rig.Center-saved).sqrMagnitude<.002f&&Command.Selected.Count==anchors&&
                    Command.Selected.SetEquals(Command.Groups[1]),"layout preserves view "+j);
                if(Command.Selected.Count!=anchors)missed++;
                if(Game.Commands!=n){misorders+=Game.Commands-n;n=Game.Commands;}
                if(j==0||j==11)yield return Picture("04-layout-"+j,.03f);
            }
            Options.avoidFold=folded;Options.mirror=originalMirror;Options.touchDeck=false;
            ui.CutoutPreview=cutout;Configure();Open(Page.Board);
            yield return LayoutReady();
            Check(Game.Me.spent==before,"no spend in gesture repeats");
            input.Down(centre,true);yield return new WaitForSecondsRealtime(.63f);input.Up(centre);extraSteps++;
            Check(Game.Commands==n,"long hold on field cancels pending tap");
            Command.Plan(Kind.Turbine);
            input.Cancel();var a=FocusPoint(home.x,home.z);input.Down(a,true);input.Up(a);extraSteps++;
            Check(!Command.Confirm()&&Game.Me.spent==before,"occupied foundation rejected");
            input.Cancel();TapAt(a,false,true);
            Check(!input.TouchUsed&&Command.Blueprint==Kind.None&&Game.Commands==n,"right click cancels build");
            yield return LayoutReady();
            Command.Troops(false);
            Options.leftOrders=true;
            TapAt(FocusPoint(26,25),false);
            Check(Game.Commands==n+1,"classic left command option");
            TapAt(FocusPoint(25,24),false,true);
            Check(Game.Commands==n+1&&Command.Selected.Count==0,"classic right clears");
            Options.leftOrders=false;
            Command.Troops(false);Command.SetMode(Op.AttackMove);
            TapAt(FocusPoint(32,32),false,true);
            Check(Game.Commands==n+2&&Command.Mode==Op.None,"right target in explicit mode");
            int rapid=Game.Commands;
            var click=FocusPoint(25,22);
            for(int pressIndex=0;pressIndex<12;pressIndex++)
            {
                Vector2 point=click+Vector2.right*pressIndex;
                input.Down(point,false,true);
                Check(Game.Commands==rapid+pressIndex+1,"right mouse press accepted immediately "+pressIndex);
                input.Drag(point+Vector2.right*39);
                input.Up(point+Vector2.right*45);
            }
            for(int j=0;j<5;j++)TapAt(MiniPixel(24,23),false,true);
            Check(Game.Commands==rapid+17,"rapid right clicks, no lost or duplicate drags");
            Command.Troops(false);
            Rig.Seek(new Vector2(21,19),true);
            n=Game.Commands;
            Command.Order(Op.Move,new Vector2(16,17));
            Command.Order(Op.Move,new Vector2(23,15),0,true);
            Command.Order(Op.AttackMove,new Vector2(25,23),0,true);
            Check(Fleet.PreviewPoints==3&&Game.Commands==n+3,"queued destinations track accepted orders");
            yield return Picture("05-route",.08f);
            Command.Order(Op.Retreat);
            Check(Fleet.PreviewPoints==0&&Game.Commands==n+4,"retreat replaces route");
            Check(extraSteps>=50&&missed==0&&misorders==0&&duplicateCharges==0,"gesture accounting");
            yield return Picture("05-formation",.12f);
            StartBenchmark(1000,0,true,true);
            yield return LayoutReady();
            Command.Troops(false);
            int regiment=Command.Selected.Count;
            Command.Group(0,true);Command.Cancel(true);Command.Group(0,false);
            Check(Game.Practice&&!Game.Spectating&&Game.Me.ai==0&&regiment>32&&
                Command.Selected.Count>0&&Command.Selected.SetEquals(Command.Groups[0]),"live practice local control");
            n=Game.Commands;
            TapAt(MiniPixel(65,65),false,true);
            Check(Game.Commands==n+1&&Game.Placement.seat==0&&Game.View.seat==-1,"practice orders use owner placement regardless of reveal");
            yield return Picture("06-thousand-command",.21f);
            Check(!Game.Submit(new Cmd{op=Op.Surrender}).Equals(""),"practice excludes result");
            yield return GestureOptions();
        }
    }
}
#endif
