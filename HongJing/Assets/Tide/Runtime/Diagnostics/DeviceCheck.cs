#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Tide.Sim;
using Phase=UnityEngine.InputSystem.TouchPhase;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Use the real player window for this test. An offscreen target has
        // fixed dimensions and cannot prove that Windows changed mode.
        IEnumerator DisplayCheck()
        {
            Check(Options.SessionOnly&&!proofSurface,"display test isolated on real window");
            if(!Options.SessionOnly||proofSurface)yield break;
            int w=Screen.width,h=Screen.height;
            bool fullscreen=Screen.fullScreen;
            IEnumerator Settled(bool full,int width,int height)
            {
                float end=Time.realtimeSinceStartup+6;
                while(Time.realtimeSinceStartup<end&&(Screen.fullScreen!=full||Screen.width!=width||Screen.height!=height||ui.Changed))
                    yield return null;
                yield return null;
                Check(Screen.fullScreen==full&&Screen.width==width&&Screen.height==height&&!ui.Changed,
                    "actual "+Screen.fullScreenMode+" "+Screen.width+"x"+Screen.height+" expected "+full+" "+width+"x"+height);
            }
            Open(Page.Settings);
            if(!fullscreen)yield return PressUI("窗口");
            var native=ClientOptions.NativeSize;
            yield return Settled(true,native.x,native.y);
            yield return PressUI("自动适配");
            yield return PressUI("1280 × 720");
            yield return Settled(true,1280,720);
            yield return PressUI("全屏");
            yield return Settled(false,1280,720);
            yield return PressUI("1280 × 720");
            yield return PressUI("960 × 540");
            yield return Settled(false,960,540);
            var saved=JsonUtility.FromJson<ClientOptions>(JsonUtility.ToJson(Options));
            Check(saved.displayWidth==960&&saved.displayHeight==540&&saved.windowed,"display settings roundtrip");
            Screen.SetResolution(w,h,fullscreen?FullScreenMode.FullScreenWindow:FullScreenMode.Windowed);
            yield return Settled(fullscreen,w,h);
        }

        // An isolated player test. Only target synthetic Input System devices, never
        // move the desktop pointer or send key events to another process.
        IEnumerator DeviceCheck()
        {
            var behavior=InputSystem.settings.backgroundBehavior;
            var originalMouse=Mouse.current;
            var originalKeys=Keyboard.current;
            var originalPanel=Touchscreen.current;
            Mouse mouse=null;
            Keyboard keys=null;
            Touchscreen panel=null;
            try
            {
                // The hidden proof window has no OS focus. Keep the three
                // process-local synthetic devices active under this test only.
                InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
                mouse=InputSystem.AddDevice<Mouse>("ProofMouse");
                keys=InputSystem.AddDevice<Keyboard>("ProofKeys");
                panel=InputSystem.AddDevice<Touchscreen>("ProofPanel");
                foreach(var d in new InputDevice[]{mouse,keys,panel})
                    if(!d.enabled)InputSystem.EnableDevice(d);
                Quick();
                yield return LayoutReady();
                string trace=Path.Combine(report,"input.csv");
                File.WriteAllText(trace,"frame,tick,stimulus,action,selected,issued,waypoints,cameraX,cameraZ,zoom,targetSize,mouseX,mouseY,keyCount,mouseReady,keyReady,panelReady,pointerSurface,groundX,groundZ,plan,siteX,siteZ,problem\n");
                var accepted=new List<Cmd>();
                Game.Sent+=cmd=>accepted.Add(cmd);
                void Sample(string name)
                {
                    mouse.MakeCurrent();keys.MakeCurrent();panel.MakeCurrent();
                    if(ScreenPage==Page.Board)input.Poll(1/60f);
                    var pixel=mouse.position.ReadValue();
                    var ground=Rig.Ground(pixel);
                    var surface=ui.HitName(pixel).Replace(',', ' ');
                    File.AppendAllText(trace,FormattableString.Invariant(
                        $"{Time.frameCount},{Game.View.tick},{name},{input.ActionState},{Command.Selected.Count},{Game.Commands},{Fleet.PreviewPoints},{Rig.Center.x:F3},{Rig.Center.y:F3},{Rig.Size:F3},{Rig.Target:F3},{mouse.position.x.ReadValue():F1},{mouse.position.y.ReadValue():F1},{(keys.anyKey.isPressed?1:0)},{mouse.enabled},{keys.enabled},{panel.enabled},{surface},{ground.x:F3},{ground.y:F3},{Command.Blueprint},{Command.Site.x},{Command.Site.y},{Command.Problem}\n"));
                }
                IEnumerator KeyFrame(params Key[] held)
                {
                    InputSystem.QueueStateEvent(keys,new KeyboardState(held));
                    yield return null;
                    Sample("keys-"+string.Join("+",held));
                }
                IEnumerator Press(params Key[] held)
                {
                    yield return KeyFrame(held);
                    yield return KeyFrame();
                    extraSteps++;
                }
                IEnumerator MouseFrame(Vector2 position,MouseButton? down=null,int wheel=0)
                {
                    var m=new MouseState{position=position,scroll=new Vector2(0,wheel)};
                    if(down.HasValue)m=m.WithButton(down.Value);
                    InputSystem.QueueStateEvent(mouse,m);
                    yield return null;
                    Sample("pointer-"+(down?.ToString()??"free")+"-"+wheel);
                }
                IEnumerator Click(Vector2 position,MouseButton btn)
                {
                    yield return MouseFrame(position,btn);
                    yield return MouseFrame(position);
                    extraSteps++;
                }
                void Contact(int id,Phase phase,Vector2 pos)=>
                    InputSystem.QueueStateEvent(panel,new TouchState{touchId=id,phase=phase,position=pos,pressure=phase==Phase.Ended?0:1});
                IEnumerator TouchFrame(int id,Phase phase,Vector2 pos)
                {
                    Contact(id,phase,pos);
                    yield return null;
                    Sample("touch-"+phase);
                }
                Vector2 ButtonPoint(Button button)
                {
                    var r=(RectTransform)button.transform;
                    return RectTransformUtility.WorldToScreenPoint(bridge.worldCamera,r.TransformPoint(r.rect.center));
                }
                Vector2 Control(string name)=>ButtonPoint(ui.Base.GetComponentsInChildren<Button>().First(b=>b.name=="Btn·"+name));
                Vector2 Card(Kind kind)=>ButtonPoint(ui.Base.GetComponentsInChildren<Button>().First(
                    b=>b.GetComponentsInChildren<RawImage>().Any(p=>p.name==kind.ToString())));

                yield return KeyFrame();
                Check(mouse.added&&keys.added&&panel.added&&keys==Keyboard.current&&mouse==Mouse.current,"virtual devices are current");
                Vector2 focus=new Vector2(Screen.width*.4f,Screen.height*.54f);
                yield return MouseFrame(focus);
                var start=Rig.Desired;
                yield return Press(Key.RightArrow,Key.UpArrow);
                Check((Rig.Desired-start).magnitude>.03f,"diagonal keyboard pan");
                start=Rig.Center;
                yield return MouseFrame(focus,MouseButton.Middle);
                yield return MouseFrame(focus+new Vector2(60,20),MouseButton.Middle);
                yield return MouseFrame(focus+new Vector2(60,20));extraSteps++;
                Check((Rig.Center-start).magnitude>.44f&&Game.Commands==0,"middle drag moves camera only");
                var size=Rig.Target;
                yield return MouseFrame(focus,null,120);
                Check(Rig.Target<size,"wheel zoom at pointer");
                Check(Options.customKeys&&!Options.windowed,"WASD and fullscreen defaults");
                Rig.Seek(new Vector2(28,25),true);
                foreach(var k in new[]{Key.W,Key.A,Key.S,Key.D})
                {
                    start=Rig.Desired;
                    yield return Press(k);
                    Check(Vector2.Distance(start,Rig.Desired)>.03f&&Game.Commands==0&&category==0&&!Command.HasMode,"camera only "+k);
                }
                yield return Press(Key.Home);
                var core=Owned(Kind.Core);
                var basePoint=new Vector2(core.x,core.z);
                Check(Vector2.Distance(Rig.Center,basePoint)<.05f,"immediate Home");
                Rig.Seek(new Vector2(28,25),true);
                yield return Press(Key.Space);
                Check(Vector2.Distance(Rig.Center,basePoint)<.05f,"WASD Space");
                Options.customKeys=false;
                Rig.Seek(new Vector2(28,25),true);
                yield return Press(Key.H);
                var home=Owned(Kind.Core);
                Check(Vector2.Distance(Rig.Desired,new Vector2(home.x,home.z))<.05f,"home hotkey");
                Rig.SetSize(8.46f,true);
                var guard=Owned(Kind.Guard);
                var position=FocusPoint(guard.x,guard.z,.58f);
                yield return MouseFrame(position,MouseButton.Left);
                Check(Command.Selected.Count==0,"left press alone does not select");
                yield return MouseFrame(position);
                Check(Command.Primary==guard.id&&guard.id>0,"left click release");
                yield return Click(position,MouseButton.Left);
                Check(Command.Selected.Count>1&&Command.Selected.All(id=>Game.View.Find(id).kind==Kind.Guard),"double left selects type");
                yield return Press(Key.P);
                yield return Press(Key.P);
                int troops=Command.Selected.Count;
                Check(troops>=4&&Command.IsArmy,"army key");
                yield return Press(Key.LeftCtrl,Key.Digit1);
                Check(troops>0&&Command.Groups[0].Count==troops,"Ctrl + 1 stores formation");
                yield return Click(FocusPoint(28,25),MouseButton.Left);
                Check(Command.Selected.Count==0&&Game.Commands==0,"clear selection on ground");
                yield return Press(Key.Digit1);
                Check(troops>0&&Command.Selected.Count==troops&&Command.Selected.SetEquals(Command.Groups[0]),"group key recalls");
                yield return Press(Key.Digit1);
                Check((Rig.Desired-new Vector2(28,25)).magnitude>8&&Rig.Desired.x<22,"repeat group key centres");
                Rig.Seek(new Vector2(19,18),true);
                var target=Rig.Pixel(20,18);
                yield return Click(target,MouseButton.Right);
                Check(accepted.Count==1&&accepted[0].op==Op.Move&&!accepted[0].append,"ground context move");
                yield return KeyFrame(Key.LeftShift);
                yield return Click(Rig.Pixel(23,16),MouseButton.Right);
                yield return KeyFrame();
                Check(accepted.Count==2&&accepted[1].op==Op.Move&&accepted[1].append&&Fleet.PreviewPoints==2,"Shift queues second destination");
                yield return Press(Key.F);
                Check(Command.Mode==Op.AttackMove,"attack move key");
                // On a narrow screen the dock covers this world point. Pan
                // to reveal the same tile, then click through the real mouse.
                var attack=Rig.Pixel(25,24);
                yield return LayoutReady();
                if(ui.Hit(attack))
                {
                    attack=FocusPoint(25,24);
                    yield return LayoutReady();
                }
                Check(!ui.Hit(attack)&&Vector2.Distance(Rig.Ground(attack),new Vector2(25,24))<.01f,
                    "attack destination clear of command panel");
                yield return Click(attack,MouseButton.Left);
                Check(accepted.Count==3&&accepted[2].op==Op.AttackMove&&!accepted[2].append&&Fleet.PreviewPoints==1,
                    "explicit mode replaces queued route");
                yield return Press(Key.S);
                Check(accepted.Count==4&&accepted[3].op==Op.Stop&&Fleet.PreviewPoints==0,"stop clears route");
                yield return Press(Key.Z);
                Check(Command.Mode==Op.Patrol,"Z enters patrol mode");
                yield return Press(Key.Escape);
                Check(!Command.HasMode&&ScreenPage==Page.Board,"escape cancels patrol without pause");
                int n=Game.Commands;
                yield return Press(Key.F10);
                Check(!input.Visible&&!ui.Base.gameObject.activeInHierarchy&&Fleet.HideSignals,"hide overlays");
                yield return Click(target,MouseButton.Right);
                Check(Game.Commands==n,"no orders while HUD hidden");
                yield return Press(Key.Escape);
                Check(input.Visible&&ui.Base.gameObject.activeInHierarchy&&!Fleet.HideSignals,"restore overlay");
                yield return LayoutReady();
                // These clicks reach the real input module and GraphicRaycaster.
                yield return Click(Control("建造"),MouseButton.Left);
                yield return LayoutReady();
                Check(construction&&Game.Commands==n,"uGUI build tab consumes click");
                if(!construction)yield break;
                yield return Click(Card(Kind.Yard),MouseButton.Left);
                Check(Command.Blueprint==Kind.None&&Game.Commands==n,"factory locked before power and barracks");
                Check(Command.Submit(new Cmd{op=Op.Build,kind=Kind.Turbine,x=16,z=10}),"initial generator");
                Game.Speed=4;
                yield return WaitBuilt(Kind.Turbine);
                Check(Command.Submit(new Cmd{op=Op.Build,kind=Kind.Barracks,x=11,z=16}),"establish barracks");
                yield return WaitBuilt(Kind.Barracks);
                n=Game.Commands;int beforeYard=Game.Me.spent;
                Game.Speed=1;
                yield return LayoutReady();
                yield return Click(Card(Kind.Yard),MouseButton.Left);
                Check(Command.Blueprint==Kind.Yard&&Game.Commands==n,"uGUI workshop placement");
                yield return LayoutReady();
                var tile=FocusPoint(11,6);
                // Test-only Seek above can teleport the lens after LateUpdate. A
                // camera-space proof canvas still projects the previous field until
                // the next render. Present that new view before the hover event.
                if(proofSurface!=null)yield return LayoutReady();
                Check(!ui.Hit(tile)&&Vector2.Distance(Rig.Ground(tile),new Vector2(11,6))<.01f,
                    "first hover targets a rendered and unobstructed site");
                yield return MouseFrame(tile);
                bool aligned=Command.Site==new Vector2(11,6)&&Command.Problem=="";
                Check(aligned,"hover snaps build grid");
                if(!aligned)yield return Picture("00-preview-mismatch",.04f);
                yield return MouseFrame(Rig.Pixel(10,6));
                Check(Command.Site==new Vector2(10,6)&&Game.Commands==n,"preview follows adjacent grid without a click");
                yield return MouseFrame(tile);
                Check(Command.Site==new Vector2(11,6)&&Command.Problem==""&&Game.Commands==n,"hover returns to legal site without charge");
                yield return Click(tile,MouseButton.Left);
                Check(Owned(Kind.Yard).id>0&&Owned(Kind.Yard).x==11&&Owned(Kind.Yard).z==6&&Game.Commands==n+1&&Game.Me.spent==beforeYard+Catalog.Get(Kind.Yard).cost,"left confirms single build charge");
                if(Owned(Kind.Yard).id==0)yield break;
                Game.Speed=4;
                yield return new WaitUntil(()=>Owned(Kind.Yard).progress>=1000||Game.View.tick>1100);
                Game.Speed=1;
                var yard=Owned(Kind.Yard);
                yield return Click(FocusPoint(yard.x,yard.z,.72f),MouseButton.Left);
                yield return LayoutReady();
                Check(Command.Primary==yard.id&&yard.progress==1000,"finished building selected");
                if(Command.Primary!=yard.id||yard.progress<1000)yield break;
                n=Game.Commands;
                bool Visible(RectTransform control)=>control&&control.gameObject.activeInHierarchy;
                Check(construction&&Visible(sellHere)&&!Visible(repairHere)&&!Visible(stopHere),
                    "full factory offers sale without leaving the build tab");
                if(!Visible(sellHere))yield break;
                // Exercise the view with copied snapshots, never alter the match.
                var probe=yard;
                probe.hp=probe.maxHp-1;
                TrackFacilityActions(probe);
                Check(Visible(repairHere)&&Visible(sellHere)&&repairHere.anchoredPosition.x<sellHere.anchoredPosition.x,
                    "damage adds repair on the left of the selected factory");
                probe.repairing=true;
                TrackFacilityActions(probe);
                Check(!Visible(repairHere)&&Visible(stopHere)&&Visible(sellHere),"repair switches to stop");
                probe.progress=999;
                TrackFacilityActions(probe);
                Check(!Visible(facilityActions),"construction has no field actions");
                probe=yard;probe.owner=-1;
                TrackFacilityActions(probe);
                Check(!Visible(facilityActions),"foreign building has no field actions");
                TrackFacilityActions(yard);
                yield return LayoutReady();
                var salePoint=Control("建筑出售");
                Check(ui.HitName(salePoint)=="Btn·建筑出售","field sale intercepts pointer");
                yield return Click(salePoint,MouseButton.Left);
                yield return LayoutReady();
                Check(ScreenPage==Page.Confirm&&Game.Commands==n,"sale waits for confirmation without issuing a rally order");
                if(ScreenPage!=Page.Confirm)yield break;
                yield return Click(Control("取消"),MouseButton.Left);
                yield return LayoutReady();
                Check(ScreenPage==Page.Board&&construction&&Command.Primary==yard.id&&Game.Commands==n,
                    "cancel sale keeps the building and tab");
                bool priorDeck=Options.touchDeck;
                Options.touchDeck=true;Open(Page.Board);
                yield return LayoutReady();
                salePoint=Control("建筑出售");
                input.Down(salePoint,true);
                Check(input.ActionState==BattleInput.Track.Ignore,"touch on sale is consumed before ground targeting");
                input.Up(salePoint);
                Check(Game.Commands==n&&Command.Primary==yard.id,"touch on field action never sets a rally point");
                Options.touchDeck=priorDeck;Open(Page.Board);
                yield return LayoutReady();
                yield return Click(Control("生产"),MouseButton.Left);
                yield return LayoutReady();
                var originalDeck=actions;
                var fixedSlot=Card(Kind.Lancer);
                yield return Click(fixedSlot,MouseButton.Left);
                yield return LayoutReady();
                Check(originalDeck==actions && (fixedSlot-Card(Kind.Lancer)).sqrMagnitude<.1f,
                    "first job never moves the production card");
                yield return Click(fixedSlot,MouseButton.Left);
                yield return LayoutReady();
                Check(Owned(Kind.Yard).queue.Length==2&&Game.Commands==n+2,"two left clicks train twice");
                if(Desktop)
                {
                    yield return Click(Card(Kind.Lancer),MouseButton.Right);
                    Check(Owned(Kind.Yard).queue.Length==1&&Game.Commands==n+3&&accepted.Last().op==Op.Cancel&&accepted.Last().index==1,
                        "right card click cancels latest once");
                }
                int startCount=Owned(Kind.Yard).queue.Length;
                n=Game.Commands;
                for(int i=0;i<6;i++)yield return Click(fixedSlot,MouseButton.Left);
                Check(originalDeck==actions&&n+6==Game.Commands&&Owned(Kind.Yard).queue.Length==startCount+6,
                    "six rapid clicks on same slot through first page");
                yield return Picture("01-input-production",.06f);
                yield return Press(Key.P);
                yield return Press(Key.P);
                Options.touchDeck=true;Configure();Open(Page.Board);
                yield return LayoutReady();
                yield return MouseFrame(focus);
                int before=Game.Commands;
                var destination=FocusPoint(31,27);
                var offset=new Vector2(44*ui.Scale,0);
                var pivot=Rig.Ground(destination);
                size=Rig.Size;
                yield return TouchFrame(1,Phase.Began,destination-offset);
                Check(input.TouchUsed&&input.ActionState==BattleInput.Track.Ready&&Game.Commands==before,"first contact held");
                yield return TouchFrame(2,Phase.Began,destination+offset);
                Check(input.ActionState==BattleInput.Track.Pinch&&ui.MutedGesture,"second contact cancels tap");
                Contact(1,Phase.Moved,destination-offset*1.48f);
                yield return TouchFrame(2,Phase.Moved,destination+offset*1.48f);
                Check(Rig.Size<size*.81f&&Vector2.Distance(Rig.Ground(destination),pivot)<.055f,"two contact zoom and pivot");
                yield return TouchFrame(2,Phase.Ended,destination+offset*1.48f);
                yield return TouchFrame(1,Phase.Ended,destination-offset*1.48f);
                yield return null;Sample("clear-contacts");extraSteps++;
                Check(Game.Commands==before&&input.ActionState==BattleInput.Track.None,"lifting both never orders");
                yield return TouchFrame(3,Phase.Began,destination);
                yield return TouchFrame(3,Phase.Canceled,destination);
                yield return null;Sample("after-interrupt");extraSteps++;
                Check(Game.Commands==before,"OS cancellation aborts touch");
                Vector2 retreat=Control("撤回");
                yield return TouchFrame(4,Phase.Began,retreat);
                yield return TouchFrame(4,Phase.Moved,destination);
                yield return TouchFrame(4,Phase.Moved,retreat);
                yield return TouchFrame(4,Phase.Ended,retreat);
                yield return null;Sample("drag-on-ui");extraSteps++;
                Check(Game.Commands==before,"drag out and back does not trigger retreat");
                yield return TouchFrame(5,Phase.Began,retreat);
                yield return TouchFrame(6,Phase.Began,destination);
                yield return TouchFrame(6,Phase.Ended,destination);
                yield return TouchFrame(5,Phase.Ended,retreat);
                yield return null;Sample("pinch-on-ui");extraSteps++;
                Check(Game.Commands==before,"second finger blocks UI commit");
                if(Game.Commands!=before)misorders+=Game.Commands-before;
                before=Game.Commands;
                yield return TouchFrame(7,Phase.Began,destination);
                yield return TouchFrame(7,Phase.Ended,destination);
                yield return null;Sample("touch-order");extraSteps++;
                Check(Game.Commands==before+1&&accepted.Last().op==Op.Move,"one ground tap moves");
                yield return TouchFrame(8,Phase.Began,retreat);
                yield return TouchFrame(8,Phase.Ended,retreat);
                yield return null;Sample("touch-retreat");extraSteps++;
                Check(Game.Commands==before+2&&accepted.Last().op==Op.Retreat,"single uGUI touch retreats exactly once");
                yield return Picture("02-input-touch",.04f);
                // Touch events that occur between two renders must still cancel a tap.
                before=Game.Commands;
                input.Cancel();
                yield return TouchFrame(9,Phase.Began,destination);
                Contact(9,Phase.Moved,destination+offset);
                yield return TouchFrame(9,Phase.Ended,destination);
                yield return null;Sample("fast-return-ground");extraSteps++;
                Check(Game.Commands==before,"move and return before next render cancels ground tap");
                yield return TouchFrame(10,Phase.Began,retreat);
                Contact(10,Phase.Moved,destination);
                yield return TouchFrame(10,Phase.Ended,retreat);
                yield return null;Sample("fast-return-ui");extraSteps++;
                Check(Game.Commands==before,"move and return before next render cancels uGUI click");
                yield return TouchFrame(11,Phase.Began,retreat);
                input.DisableUntilRelease();
                yield return TouchFrame(11,Phase.Ended,retreat);
                yield return null;Sample("handoff-on-ui");extraSteps++;
                Check(Game.Commands==before,"control hand-off cancels a held uGUI button");
                yield return TouchFrame(12,Phase.Began,destination-offset);
                yield return TouchFrame(13,Phase.Began,destination+offset);
                Check(input.ActionState==BattleInput.Track.Pinch,"second pinch acquires two fresh contacts");
                start=Rig.Center;size=Rig.Size;
                yield return TouchFrame(14,Phase.Began,destination+offset*2);
                yield return TouchFrame(12,Phase.Ended,destination-offset*2);
                yield return TouchFrame(14,Phase.Moved,destination-offset*2);
                yield return TouchFrame(13,Phase.Ended,destination+offset);
                yield return TouchFrame(14,Phase.Ended,destination-offset*2);
                yield return null;Sample("third-contact");extraSteps++;
                Check(Vector2.Distance(start,Rig.Center)<.01f&&Mathf.Abs(size-Rig.Size)<.01f&&Game.Commands==before,
                    "third contact and finger replacement do not jump camera or order");
                if(Game.Commands!=before)misorders+=Game.Commands-before;
                before=Game.Commands;
                yield return TouchFrame(15,Phase.Began,retreat);
                yield return TouchFrame(15,Phase.Ended,retreat);
                yield return null;Sample("clean-release");extraSteps++;
                Check(Game.Commands==before+1&&accepted.Last().op==Op.Retreat,"fresh tap after interrupted input works once");
                before=Game.Commands;
                int selectedBeforeTap=Command.Selected.Count;
                Contact(16,Phase.Began,destination-offset);
                yield return TouchFrame(17,Phase.Began,destination+offset);
                yield return TouchFrame(16,Phase.Ended,destination-offset);
                Check(selectedBeforeTap>0&&Command.Selected.Count==selectedBeforeTap,"first lift waits for second finger");
                yield return TouchFrame(17,Phase.Ended,destination+offset);
                yield return null;Sample("two-finger-clear");extraSteps++;
                Check(Command.Selected.Count==0&&Game.Commands==before,"stationary two finger tap clears without an order");
                Check(misorders==0,"no unintended commands");
                Options.touchDeck=false;Configure();Open(Page.Board);
                yield return MouseFrame(focus);
                yield return LayoutReady();
                if(Desktop)
                {
                    yield return LayoutReady();
                    int baseline=Game.Commands;
                    yield return Click(Control("固定建造"),MouseButton.Left);
                    Command.Select(Owned(Kind.Harvester).id);
                    yield return LayoutReady();
                    Check(PinnedBuild&&construction&&cardCount>0,"pinned after unit selection");
                    yield return Picture("08-pinned",.08f);
                    yield return Click(Card(Kind.Turbine),MouseButton.Left);
                    yield return LayoutReady();
                    Check(Command.Blueprint==Kind.Turbine&&cardCount>0,"pinned during placement");
                    yield return Picture("08-placement",.08f);
                    yield return Press(Key.Escape);
                    yield return LayoutReady();
                    yield return Click(Control("指挥"),MouseButton.Left);
                    yield return LayoutReady();
                    Check(!construction&&PinnedBuild,"manual command tab while pinned");
                    Command.Select(Owned(Kind.Core).id);
                    yield return LayoutReady();
                    Check(construction&&cardCount>0,"pin returns with new selection");
                    Check(!Visible(sellHere),"command center cannot be sold from the field");
                    yield return Click(Control("取消固定"),MouseButton.Left);
                    yield return LayoutReady();
                    Check(!PinnedBuild&&!construction&&Game.Commands==baseline,"unpin restores context without orders");
                    Options.customKeys=true;
                    Open(Page.Settings);
                    yield return PressUI("视角与操作");
                    yield return LayoutReady();
                    var form=ui.Base;
                    var bar=ui.Base.GetComponentsInChildren<Slider>().First(b=>b.name=="边缘滚屏速度");
                    var track=(RectTransform)bar.transform;
                    Vector2 Point(float u)=>RectTransformUtility.WorldToScreenPoint(bridge.worldCamera,track.TransformPoint(new Vector2(u*track.rect.width,-24)));
                    float EdgeTravel()
                    {
                        Rig.Seek(new Vector2(28,25),true);
                        var origin=Rig.Desired;
                        input.PanAtEdge(new Vector2(Screen.width-1,Screen.height*.5f),1/60f,true);
                        return Vector2.Distance(origin,Rig.Desired);
                    }
                    float normal=EdgeTravel();
                    yield return MouseFrame(Point(.24f),MouseButton.Left);
                    yield return MouseFrame(Point(.995f),MouseButton.Left);
                    yield return MouseFrame(Point(.995f));
                    Check(Options.edgePan==5&&Options.pan==1&&form==ui.Base,"drag edge independently to 5x");
                    Check(normal>.01f&&Mathf.Abs(EdgeTravel()/normal-5)<.002f,"edge displacement matches 5x");
                    yield return Picture("09-speed",.08f);
                    yield return Click(Point(.005f),MouseButton.Left);
                    Check(!Options.PanAtEdge(true)&&EdgeTravel()==0&&form==ui.Base,"zero stops scrolling");
                    yield return Click(Point(.5f),MouseButton.Left);
                    Check(Options.PanAtEdge(true)&&Mathf.Abs(Options.edgePan-2.5f)<.11f,"edge re-enabled");
                    track=(RectTransform)ui.Base.GetComponentsInChildren<Slider>().First(b=>b.name=="键盘与拖动速度").transform;
                    yield return Click(Point(.995f),MouseButton.Left);
                    Check(Options.pan==5&&Mathf.Abs(Options.edgePan-2.5f)<.11f,"keyboard slider independent of edge speed");
                    yield return PressUI("仅全屏");
                    yield return PressUI("跟随选择");
                    var stored=JsonUtility.FromJson<ClientOptions>(JsonUtility.ToJson(Options));
                    Check(stored.pinConstruction&&stored.PanAtEdge(false)&&stored.edgePan==Options.edgePan&&
                        stored.pan==5&&stored.customKeys&&form==ui.Base,"local control settings roundtrip without page rebuild");
                    Open(Page.Board);
                    yield return LayoutReady();
                    yield return MouseFrame(focus);
                    Rig.Seek(new Vector2(28,25),true);
                    start=Rig.Desired;
                    yield return Press(Key.D);
                    Check(Mathf.Abs(Vector2.Distance(start,Rig.Desired)/normal-5)<.01f,"D displacement matches 5x");
                }
            }
            finally
            {
                if(panel!=null&&panel.added)InputSystem.RemoveDevice(panel);
                if(keys!=null&&keys.added)InputSystem.RemoveDevice(keys);
                if(mouse!=null&&mouse.added)InputSystem.RemoveDevice(mouse);
                InputSystem.settings.backgroundBehavior=behavior;
                if(originalPanel!=null&&originalPanel.added)originalPanel.MakeCurrent();
                if(originalMouse!=null&&originalMouse.added)originalMouse.MakeCurrent();
                if(originalKeys!=null&&originalKeys.added)originalKeys.MakeCurrent();
            }
        }
    }
}
#endif
