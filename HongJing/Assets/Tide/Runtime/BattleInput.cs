using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Tide.Sim;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using Phase = UnityEngine.InputSystem.TouchPhase;
namespace Tide.Client
{
    internal sealed class BattleInput
    {
        public Rect Minimap;
        public readonly Rect[] GroupSlots=new Rect[10];
        public Action Menu,Build,HudToggle,Snapshot,ReviewPause,ReviewSpeed,ReviewSeat;
        public Action<int> ReviewJump,Production;
        public Action Sell;
        readonly Vector2?[] bookmarks=new Vector2?[4];
        public Vector2? Alert;
        float lastMatch=-10,lastArmy=-10;
        public bool Visible=true;
        public Action<Rect?> BoxChanged;
        readonly CommandPost cmd;
        readonly BridgeUI ui;
        readonly ClientOptions options;
        readonly CommandCamera rig;
        public enum Track { None, Ignore, Ready, Scroll, Box, Mini, Group, Place, Pinch }
        public Track ActionState{get;private set;}
        public bool TouchUsed{get;private set;}
        Vector2 down,last,pinchCenter,tapPos;
        double clicked=-1;
        float press,span;
        int lastId,group,contact,pinchA,pinchB;
        int armedPlan=-1;
        Vector2 armedSite;
        bool pairTap;
        double pairBegan;
        int remainingFinger;
        bool right,middle,touch,dragged,shift,suppress,lastWasOrder,lastTouch,lastRight;
        int ignoreMouse;
        int blockKeyThrough;
        public BattleInput(CommandPost cmd,BridgeUI ui,ClientOptions options)
        {
            this.cmd=cmd;this.ui=ui;this.options=options;rig=cmd.Camera;
        }
        public void Cancel()
        {
            if(ActionState==Track.Box)BoxChanged?.Invoke(null);
            ActionState=Track.None;span=0;clicked=-1;lastId=0;suppress=false;
            pairTap=false;remainingFinger=0;armedPlan=-1;
            blockKeyThrough=Time.frameCount;
        }
        public void DisableUntilRelease()
        {
            Cancel();suppress=true;
            // A control hand-off may happen while a uGUI button is held.
            if(UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.enabled&&Touch.activeTouches.Count!=0)
            {
                TouchUsed=true;
                ui.MutedGesture=true;
            }
        }
        public void Poll(float dt)
        {
            if(ActionState==Track.Mini&&Operations.Blackout(cmd.Frame))DisableUntilRelease();
            ReadKeys(dt);
            var fingers=Touch.activeTouches;
            if(fingers.Count>0)
            {
                TouchUsed=true;
                ignoreMouse=Time.frameCount+3;
                if(fingers.Count>1)
                {
                    if(fingers.Count!=2||suppress){DisableUntilRelease();return;}
                    Pair(fingers[0],fingers[1]);
                    return;
                }
                var f=fingers[0];
                if(ActionState==Track.Pinch)
                {
                    if(f.touchId!=remainingFinger||f.phase==Phase.Began||f.phase==Phase.Canceled)
                    {DisableUntilRelease();return;}
                    pairTap&=StillTap(f);
                    if(f.phase==Phase.Ended)FinishPair();
                    return;
                }
                if(suppress)
                {
                    if(f.phase==Phase.Ended||f.phase==Phase.Canceled)Cancel();
                    return;
                }
                if(f.phase==Phase.Began){contact=f.touchId;Down(f.screenPosition,true);}
                else if(f.phase==Phase.Canceled||!touch||f.touchId!=contact)Cancel();
                else if(f.phase==Phase.Ended)Release(f.screenPosition,f.time-f.startTime,f.time);
                else Drag(f.screenPosition);
                return;
            }
            if(suppress)
            {
                var held=Mouse.current;
                if(held!=null&&(held.leftButton.isPressed||held.rightButton.isPressed||held.middleButton.isPressed))return;
            }
            if(touch&&ActionState!=Track.None||suppress||ActionState==Track.Pinch)Cancel();
            if(Time.frameCount<=ignoreMouse)return;
            var m=Mouse.current;
            if(m==null)return;
            var p=m.position.ReadValue();
            if(m.leftButton.wasPressedThisFrame||m.rightButton.wasPressedThisFrame||m.middleButton.wasPressedThisFrame)
                Down(p,false,m.rightButton.wasPressedThisFrame,m.middleButton.wasPressedThisFrame);
            if(ActionState!=Track.None)
            {
                var btn=right?m.rightButton:middle?m.middleButton:m.leftButton;
                if(btn.wasReleasedThisFrame)Up(p);
                else if(btn.isPressed)Drag(p);
                else Cancel();
            }
            MouseHover(p,m.delta.ReadValue(),m.scroll.ReadValue().y,dt);
        }
        bool StillTap(Touch finger)=>!ui.TouchExcursion&&finger.time-pairBegan<=.36&&
            (finger.screenPosition-finger.startScreenPosition).sqrMagnitude<=ui.DragPixels*ui.DragPixels;
        void Pair(Touch a,Touch b)
        {
            bool first=ActionState!=Track.Pinch;
            // EnhancedTouch also reports fingers that ended this frame.
            // Never turn two unrelated taps or a finger replacement into a chord.
            if(a.phase==Phase.Canceled||b.phase==Phase.Canceled||remainingFinger!=0||
                (!first&&!(a.touchId==pinchA&&b.touchId==pinchB||a.touchId==pinchB&&b.touchId==pinchA))||
                (first&&(!a.isInProgress||!b.isInProgress)))
            {DisableUntilRelease();return;}
            if(first)
            {
                pinchA=a.touchId;pinchB=b.touchId;
                pairBegan=Math.Min(a.startTime,b.startTime);
                pairTap=Visible&&!cmd.Battle.Spectating&&
                    (ActionState==Track.None||ActionState==Track.Ready||ActionState==Track.Place)&&
                    !ui.Hit(a.startScreenPosition)&&!ui.Hit(b.startScreenPosition);
            }
            pairTap&=StillTap(a)&&StillTap(b);
            if(!a.isInProgress||!b.isInProgress)
            {
                if(!a.isInProgress&&!b.isInProgress)FinishPair();
                else remainingFinger=a.isInProgress?a.touchId:b.touchId;
                return;
            }
            // Filter stationary contact jitter and apply the entire delta once
            // either finger crosses the threshold. Preserve the initial pivot.
            if(first||!pairTap)Pinch(a.screenPosition,b.screenPosition);
        }
        void FinishPair()
        {
            if(pairTap&&!suppress&&!ui.Changed)cmd.Cancel(true);
            DisableUntilRelease();
        }
        internal void MouseHover(Vector2 p,Vector2 motion,float scroll,float dt)
        {
            // Android can expose a parked virtual mouse forever. A position
            // alone (including remapping after a fold) cannot end touch input.
            // Button presses already claimed the pointer in Down.
            bool wheel=Mathf.Abs(scroll)>.01f;
            if(TouchUsed&&!wheel&&motion.sqrMagnitude<1f)return;
            TouchUsed=false;
            // Status bar, radar and dock reach the edge. A stationary cursor on
            // the outer rim should keep scrolling even over those panels.
            if(!Application.isMobilePlatform&&Application.isFocused&&ActionState==Track.None&&!suppress&&Visible)
                PanAtEdge(p,dt,Screen.fullScreen);
            if(ui.Hit(p))return;
            if(wheel)rig.Zoom(p,Mathf.Exp(-Mathf.Sign(scroll)*.14f));
            if(cmd.Blueprint!=Kind.None&&ActionState!=Track.Scroll)cmd.Preview(rig.Ground(p));
        }
        internal void PanAtEdge(Vector2 p,float dt,bool fullscreen)
        {
            if(!options.PanAtEdge(fullscreen))return;
            Vector2 v=EdgeDirection(p,Screen.width,Screen.height);
            if(v.sqrMagnitude>0)rig.Move(v,dt*options.edgePan);
        }
        internal static Vector2 EdgeDirection(Vector2 p,int w,int h)
        {
            if(p.x<0||p.y<0||p.x>w||p.y>h||w<64||h<64)return Vector2.zero;
            float band=Mathf.Clamp(h*.009f,7f,16f);
            return new Vector2(p.x<band?-1:p.x>w-band?1:0,p.y<band?-1:p.y>h-band?1:0).normalized;
        }
        internal void ReadKeys(float dt)
        {
            var k=Keyboard.current;
            if(k==null||Time.frameCount<=blockKeyThrough)return;
            bool K(Key key) => key!=Key.None&&k[key].wasPressedThisFrame;
            shift=k.shiftKey.isPressed;
            if(K(Key.F10)||!Visible&&K(Key.Escape)){HudToggle?.Invoke();return;}
            if(!Visible)return;
            if(K(Key.F5))Snapshot?.Invoke();
            if(K(Key.Escape))
            {
                Cancel();
                if(cmd.HasMode)cmd.Cancel();else Menu?.Invoke();return;
            }
            bool wasd=options.customKeys||cmd.Battle.Player!=null;
            int x=(wasd&&k.dKey.isPressed||k.rightArrowKey.isPressed?1:0)-(wasd&&k.aKey.isPressed||k.leftArrowKey.isPressed?1:0);
            int y=(wasd&&k.wKey.isPressed||k.upArrowKey.isPressed?1:0)-(wasd&&k.sKey.isPressed||k.downArrowKey.isPressed?1:0);
            if(x!=0||y!=0)rig.Move(new Vector2(x,y).normalized,dt*options.pan);
            if(cmd.Battle.Player!=null)
            {
                if(K(Key.Space)||K(Key.P))ReviewPause?.Invoke();
                if(K(Key.PageDown))ReviewJump?.Invoke(10);
                if(K(Key.PageUp))ReviewJump?.Invoke(-10);
                if(K(Key.Tab))ReviewSeat?.Invoke();
                if(K(Key.Home))cmd.Home();
                if(K(Key.Equals)||K(Key.NumpadPlus))ReviewSpeed?.Invoke();
                return;
            }
            bool ctrl=k.ctrlKey.isPressed,alt=k.altKey.isPressed;
            if(K(Key.Home)||K(options.customKeys?options.baseKey:Key.H)){cmd.Home();return;}
            if(cmd.Battle.WatchingTeam)return;
            for(int i=0;i<10;i++) if(K((Key)((int)Key.Digit1+i)))cmd.Group(i,ctrl,.36f,shift,alt);
            if(options.customKeys)
            {
                if(K(options.army))cmd.Troops(false);
                if(K(options.idle))cmd.Troops(true);
                if(cmd.Battle.Spectating)return;
                if(K(options.build))Build?.Invoke();
                if(K(options.march))cmd.SetMode(cmd.PrimaryOrder);
                if(K(options.stop))cmd.Order(Op.Stop);
                if(K(options.hold))cmd.Order(Op.Hold);
                if(K(options.recall))cmd.Order(Op.Retreat);
                if(K(Key.P))cmd.SetMode(Op.Patrol);
                if(K(Key.G))cmd.SetMode(Op.Ping);
            }
            else
            {
                if(K(Key.Space)){if(Alert.HasValue)rig.Seek(Alert.Value,true);else cmd.Home();}
                for(int i=0;i<bookmarks.Length;i++)
                    if(K((Key)((int)Key.F1+i)))
                    {
                        if(ctrl){bookmarks[i]=rig.Center;cmd.Message("已记录地点  F"+(i+1));}
                        else if(bookmarks[i].HasValue)rig.Seek(bookmarks[i].Value,true);
                        else cmd.Message("Ctrl + F"+(i+1)+" 保存当前位置");
                    }
                if(K(Key.T)){cmd.MatchSelection(Time.unscaledTime-lastMatch<.42f,shift);lastMatch=Time.unscaledTime;}
                if(K(Key.P)){cmd.MatchSelection(Time.unscaledTime-lastArmy<.42f,shift,true);lastArmy=Time.unscaledTime;}
                if(K(Key.I))cmd.Troops(true);
                if(K(Key.Y))cmd.MatchSelection(false,shift,true,true);
                if(K(Key.N)||K(Key.M))cmd.NextUnit(K(Key.M));
                if(cmd.Battle.Spectating)return;
                if(K(Key.Q))Production?.Invoke(0);
                if(K(Key.W))Production?.Invoke(4);
                if(K(Key.E))Production?.Invoke(1);
                if(K(Key.R))Production?.Invoke(2);
                if(K(Key.U))Production?.Invoke(3);
                if(K(Key.A)||K(Key.F))cmd.SetMode(cmd.PrimaryOrder);
                if(K(Key.S))cmd.Order(Op.Stop);
                if(K(Key.G))cmd.Order(Op.Hold);
                if(K(Key.X)&&cmd.Frame.UsesManeuvers)cmd.Order(Op.Scatter);
                if(K(Key.V))cmd.Order(Op.Retreat);
                if(K(Key.Z))cmd.SetMode(Op.Patrol);
                if(K(Key.B))cmd.SetMode(Op.Ping);
                var focus=cmd.Focus;
                if(K(Key.D)&&focus.manifest!=0)cmd.Disembark(focus.id,focus.manifest);
                if((K(Key.K)||K(Key.L))&&cmd.IsBuilding&&focus.owner==cmd.Battle.Self&&focus.kind!=Kind.House)
                {
                    if(K(Key.K))cmd.Facility(Op.Repair);
                    else Sell?.Invoke();
                }
            }
            if(K(Key.Enter)&&cmd.Blueprint!=Kind.None)cmd.Confirm();
        }
        bool Add=>shift||cmd.Multi;
        bool Sub=>cmd.Remove||Keyboard.current!=null&&Keyboard.current.altKey.isPressed;
        public void Down(Vector2 pixel,bool finger,bool secondary=false,bool wheel=false)
        {
            if(suppress)return;
            TouchUsed=finger;
            touch=finger;right=secondary;middle=wheel;dragged=false;press=Time.unscaledTime;
            if(!finger||cmd.Blueprint==Kind.None)armedPlan=-1;
            down=last=pixel;
            var pt=ui.ScreenToUI(pixel);
            if(!Visible){ActionState=wheel||finger?Track.Scroll:Track.Ignore;return;}
            if(ui.ConsumedFrame==Time.frameCount||ui.Obstructed(pixel)){armedPlan=-1;ActionState=Track.Ignore;return;}
            if(right&&cmd.Blueprint!=Kind.None){cmd.Cancel();ActionState=Track.Ignore;return;}
            if(Visible&&Minimap.Contains(pt))
            {
                armedPlan=-1;
                if(Operations.Blackout(cmd.Frame)){ActionState=Track.Ignore;return;}
                if(right&&!finger)
                {
                    ActionState=Track.Ignore;clicked=-1;lastWasOrder=false;
                    if(!cmd.Battle.Spectating)Mini(pixel,true);
                    return;
                }
                ActionState=Track.Mini;
                if(!right&&(!touch||cmd.Mode==Op.None))Mini(pixel,false);
                return;
            }
            for(int i=0;i<GroupSlots.Length;i++)
                if(Visible&&GroupSlots[i].Contains(pt)){armedPlan=-1;ActionState=Track.Group;group=i;return;}
            if(ui.Hit(pixel)){armedPlan=-1;ActionState=Track.Ignore;return;}
            if(right&&options.leftOrders)
            {
                if(cmd.HasMode)cmd.Cancel();else cmd.Cancel(true);
                ActionState=Track.Ignore;return;
            }
            if(right&&cmd.Mode==Op.None&&(cmd.Box||cmd.Multi||cmd.Remove)&&!cmd.Chain)
            {cmd.Cancel();ActionState=Track.Ignore;return;}
            if(wheel){ActionState=Track.Scroll;return;}
            // Submit on mouse down. A small movement before button-up must
            // neither drop the order nor enter double-tap classification.
            if(!finger&&cmd.Blueprint==Kind.None&&!cmd.Battle.Spectating&&
                (right||cmd.IsArmy&&Ctrl))
            {
                ActionState=Track.Ignore;clicked=-1;lastWasOrder=false;
                Issue(rig.Ground(pixel),cmd.Pick(pixel,false,options.TapRadius));
                return;
            }
            if(cmd.Blueprint!=Kind.None)
            {
                Preview(pixel);ActionState=Track.Place;
            }
            else ActionState=Track.Ready;
        }
        public void Pinch(Vector2 a,Vector2 b)
        {
            if(ActionState!=Track.Pinch)
            {
                if(ActionState==Track.Ignore||ActionState==Track.Mini||ActionState==Track.Group||ui.Hit(a)||ui.Hit(b))suppress=true;
                if(ActionState==Track.Box)BoxChanged?.Invoke(null);
                ActionState=Track.Pinch;span=0;clicked=-1;armedPlan=-1;
            }
            if(suppress)return;
            Vector2 center=(a+b)*.5f;
            float distance=Mathf.Max((a-b).magnitude,12f);
            if(span>0)
            {
                rig.Drag(center-pinchCenter);
                rig.Zoom(center,Mathf.Clamp(Mathf.Pow(span/distance,options.PinchRatio),.66f,1.5f),true);
            }
            span=distance;pinchCenter=center;
        }
        void Preview(Vector2 pixel)=>cmd.Preview(rig.Ground(pixel+(touch?new Vector2(0,options.PlanLift*ui.Scale):Vector2.zero)));
        public void Drag(Vector2 pixel)
        {
            float threshold=touch?ui.DragPixels:Mathf.Max(4,ui.Scale*5);
            if((pixel-down).sqrMagnitude>threshold*threshold)dragged=true;
            if(ActionState==Track.Ready&&dragged)
            {
                bool box=cmd.Box||!cmd.Battle.Spectating&&cmd.Selected.Count==0&&cmd.Mode==Op.None;
                ActionState=right?Track.Ignore:touch&&!box?Track.Scroll:Track.Box;
            }
            if(dragged){clicked=-1;armedPlan=-1;}
            switch(ActionState)
            {
                case Track.Scroll: rig.Drag(pixel-last,options.pan);break;
                case Track.Mini: if(!right&&(!touch||cmd.Mode==Op.None))Mini(pixel,false); break;
                case Track.Place: Preview(pixel);break;
                case Track.Box:
                    var a=ui.ScreenToUI(down);var b=ui.ScreenToUI(pixel);
                    BoxChanged?.Invoke(new Rect(Vector2.Min(a,b),Vector2.Max(a,b)-Vector2.Min(a,b)));break;
            }
            // Consume the full distance when crossing the dead zone, independent of frame rate.
            if(ActionState!=Track.Ready)last=pixel;
        }
        public void Up(Vector2 pixel)=>Release(pixel,Time.unscaledTime-press,Time.unscaledTime);
        bool Repeated(int id,Vector2 pixel,double now)
        {
            bool same=touch==lastTouch&&right==lastRight&&now>=clicked&&now-clicked<(touch?options.DoubleTap:.31)&&
                id==lastId&&(tapPos-pixel).sqrMagnitude<Mathf.Pow(26*ui.Scale,2);
            clicked=now;lastId=id;tapPos=pixel;lastTouch=touch;lastRight=right;
            return same;
        }
        void Release(Vector2 pixel,double elapsed,double now)
        {
            Drag(pixel);
            var action=ActionState;ActionState=Track.None;
            if(action==Track.Box){BoxChanged?.Invoke(null);cmd.Rectangle(down,pixel,Add,Sub);return;}
            if(touch&&ui.MutedGesture){armedPlan=-1;return;}
            if(action==Track.Group)
            {
                if(!dragged&&GroupSlots[group].Contains(ui.ScreenToUI(pixel)))
                {
                    if(touch)cmd.TouchGroup(group,elapsed>=options.SaveHold,options.DoubleTap+.05f);
                    else cmd.Group(group,elapsed>.47||Ctrl);
                }
                return;
            }
            if(touch&&elapsed>.53){armedPlan=-1;return;}
            if(action==Track.Mini)
            {
                if(!dragged&&(right||touch&&cmd.Mode!=Op.None)&&Minimap.Contains(ui.ScreenToUI(pixel)))
                {
                    if(Repeated(-1,pixel,now)&&lastWasOrder){clicked=-1;lastWasOrder=false;return;}
                    lastWasOrder=true;
                    Mini(pixel,true);
                }
                return;
            }
            if(ui.Hit(pixel)){armedPlan=-1;return;}
            if(action==Track.Place)
            {
                if(dragged||cmd.Blueprint==Kind.None)return;
                if(!touch){cmd.Confirm();return;}
                // Match the lifted and snapped cell, not the raw screen point.
                // A suggested site or a drag preview never counts as a tap.
                if(armedPlan==cmd.PlanNumber&&cmd.Site==armedSite)
                {
                    armedPlan=-1;
                    cmd.Confirm();
                }
                else
                {
                    armedPlan=cmd.Problem==""?cmd.PlanNumber:-1;
                    armedSite=cmd.Site;
                }
                return;
            }
            if(action!=Track.Ready||dragged)return;
            int id=cmd.Pick(pixel,touch,options.TapRadius);
            bool isDouble=Repeated(id,pixel,now);
            if(touch&&isDouble&&lastWasOrder){clicked=-1;lastWasOrder=false;return;}
            lastWasOrder=false;
            bool contextual=(touch||options.leftOrders)&&cmd.IsArmy&&
                (id==0||cmd.Frame.Find(id).owner!=cmd.Battle.Self||!Add&&!Sub&&cmd.BoardTarget(cmd.Frame.Find(id)));
            bool rally=touch&&cmd.CanSetRally&&!Add&&!Sub&&
                (id==0||cmd.Focus.kind==Kind.Core&&cmd.Frame.Find(id).kind==Kind.Ore);
            if(!cmd.Box&&!cmd.Battle.Spectating&&(right||cmd.Mode!=Op.None||contextual||rally))
            {
                lastWasOrder=true;
                cmd.Dispatch(rig.Ground(pixel),id,shift);
                return;
            }
            if(cmd.Box){cmd.Box=false;cmd.Notify();}
            cmd.Select(id,Add,Sub,isDouble);
        }
        static bool Ctrl=>Keyboard.current!=null&&Keyboard.current.ctrlKey.isPressed;
        void Issue(Vector2 dest,int id)
        {
            if(!touch&&cmd.Frame.UsesManeuvers&&cmd.IsArmy)
            {
                if(Ctrl){cmd.Order(Op.ForceFire,dest,0,shift);return;}
                if(right&&Keyboard.current!=null&&Keyboard.current.altKey.isPressed)
                {cmd.DriveThrough(dest,id,shift);return;}
            }
            cmd.Dispatch(dest,id,shift);
        }
        void Mini(Vector2 p,bool order)
        {
            if(Operations.Blackout(cmd.Frame))return;
            var v=ui.ScreenToUI(p);
            Vector2 dest=new Vector2(Mathf.Clamp01((v.x-Minimap.x)/Minimap.width)*(cmd.Battle.Map.width-1),
                (1-Mathf.Clamp01((v.y-Minimap.y)/Minimap.height))*(cmd.Battle.Map.height-1));
            if(order&&!cmd.Battle.Spectating)Issue(dest,0);
            else rig.Seek(dest,true);
        }
    }
}
