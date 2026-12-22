using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using Contact=UnityEngine.InputSystem.EnhancedTouch.Touch;
using Phase=UnityEngine.InputSystem.TouchPhase;
namespace Tide.Client
{
    // Sample contacts before uGUI handles release. A button under the first
    // finger must not fire when the player pinches or drags out and back.
    [DefaultExecutionOrder(-100)]
    internal sealed class TouchGuard:MonoBehaviour
    {
        internal BridgeUI ui;
        bool suppression;
        int finger=-1;
        Vector2 start;
        void OnEnable()
        {
            if(!EnhancedTouchSupport.enabled)return;
            Contact.onFingerMove+=GuardPath;
            Contact.onFingerUp+=GuardPath;
        }
        void OnDisable()
        {
            if(!EnhancedTouchSupport.enabled)return;
            Contact.onFingerMove-=GuardPath;
            Contact.onFingerUp-=GuardPath;
        }
        // An excursion and return can be reported between consecutive Update calls.
        void GuardPath(Finger source)
        {
            if(ui==null||ui.TouchExcursion)return;
            var f=source.lastTouch;
            if(!f.valid)return;
            float threshold=ui.DragPixels;
            if(f.phase==Phase.Canceled||ui.Obstructed(f.screenPosition)||
               (f.screenPosition-f.startScreenPosition).sqrMagnitude>threshold*threshold)
            {
                ui.TouchExcursion=true;
                Interrupted();
            }
        }
        public void Interrupted()
        {
            suppression=true;
            if(ui!=null)ui.MutedGesture=true;
        }
        void OnApplicationFocus(bool focused){if(!focused)Interrupted();}
        void OnApplicationPause(bool paused){if(paused)Interrupted();}
        void Update()
        {
            if(ui==null||!EnhancedTouchSupport.enabled)return;
            var active=Contact.activeTouches;
            if(active.Count==0)
            {
                suppression=false;finger=-1;ui.MutedGesture=ui.TouchExcursion=false;return;
            }
            if(active.Count>1||ui.Changed){Interrupted();return;}
            var one=active[0];
            if(one.phase==Phase.Began&&!suppression){finger=one.touchId;start=one.screenPosition;}
            if(suppression||one.touchId!=finger||one.phase==Phase.Canceled||ui.Obstructed(one.screenPosition)||
               (one.screenPosition-start).sqrMagnitude>ui.DragPixels*ui.DragPixels)
                Interrupted();
        }
    }
}
