using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.EnhancedTouch;
using Contact=UnityEngine.InputSystem.EnhancedTouch.Touch;
using Phase=UnityEngine.InputSystem.TouchPhase;

namespace Tide.Client
{
    // Only a completed release is committed. No simulation is started during a scrub.
    internal sealed class ReplayCursor:MonoBehaviour,IPointerDownHandler,IDragHandler,IPointerUpHandler
    {
        internal BridgeUI ui;
        internal Rect Area;
        internal System.Action<float,bool> Preview;
        int pointer;
        bool held;
        bool Single()
        {
            if(!EnhancedTouchSupport.enabled)return true;
            var contacts=Contact.activeTouches;
            return contacts.Count==0||contacts.Count==1&&contacts[0].phase!=Phase.Canceled;
        }
        void Cancel()
        {
            if(!held)return;
            held=false;Preview?.Invoke(-1,false);
        }
        void OnDisable()=>Cancel();
        void OnApplicationFocus(bool value){if(!value)Cancel();}
        void OnApplicationPause(bool value){if(value)Cancel();}
        void Update(){if(held&&(!Single()||ui.Changed))Cancel();}
        public void OnPointerDown(PointerEventData e)
        {
            if(e.button!=PointerEventData.InputButton.Left||held||!Single())
            {Cancel();return;}
            pointer=e.pointerId;held=true;Point(e,false);
        }
        public void OnDrag(PointerEventData e)=>Point(e,false);
        public void OnPointerUp(PointerEventData e)=>Point(e,true);
        void Point(PointerEventData e,bool release)
        {
            if(!held||e.pointerId!=pointer)return;
            // Use canvas coordinates, including safe insets and UI scale. The world
            // camera may still be tweening to another seat between drag and release.
            Vector2 local=ui.ScreenToUI(e.position);
            if(ui.Changed||ui.Obstructed(e.position)||!Single()||
               Mathf.Abs(local.y-Area.center.y)>Area.height*1.82f||
               local.x<Area.xMin-Area.height*.91f||local.x>Area.xMax+Area.height*.91f)
            {Cancel();return;}
            ui.Consume();
            if(release)held=false;
            Preview?.Invoke(Mathf.InverseLerp(Area.xMin,Area.xMax,local.x),release);
        }
    }
}
