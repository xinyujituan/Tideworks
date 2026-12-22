using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Tide.Net;
namespace Tide.Client
{
    [Serializable]
    public sealed class ClientOptions
    {
        [NonSerialized] internal bool SessionOnly;
        public int fps=60,quality=1;
        // The zero position on every new dial retains the old input profile.
        public int slip,pressLength,pinchRate,buildLift,reach,tapWindow,renderBudget;
        public float DragDistance=>slip==1?18:slip==2?9:13;
        public float SaveHold=>pressLength==1?.63f:pressLength==2?.37f:.47f;
        public float PinchRatio=>pinchRate==1?1.33f:pinchRate==2?.73f:1;
        public float PlanLift=>buildLift==1?87:buildLift==2?45:63;
        public float TapRadius=>reach==1?1.23f:reach==2?.83f:1;
        public float DoubleTap=>tapWindow==1?.4f:tapWindow==2?.25f:.31f;
        public void ResetTouch()
        {
            slip=pressLength=pinchRate=buildLift=reach=tapWindow=0;
        }
        public float music=.52f,sfx=.75f,scale=1,font=1,pan=1;
        public float radio=1,alarms=1;
        public bool mirror,accessible,reduce,edge,touchDeck,leftOrders,avoidFold,vibrate=true;
        public bool healthBars;
        // Existing profiles retain all remapped keys. The previous default also
        // serialized customKeys=false, so store the explicit classic opt-in separately.
        public bool suppressEdge,classicKeys,pinConstruction,windowed;
        public bool customKeys { get=>!classicKeys; set=>classicKeys=!value; }
        public float edgePan=1;
        public int displayWidth,displayHeight;
        public bool PanAtEdge(bool fullscreen)=>!suppressEdge&&edgePan>0&&(edge||fullscreen);
        public static Vector2Int NativeSize=>new Vector2Int(Display.main.systemWidth,Display.main.systemHeight);
        public void ApplyDisplay(bool startup=false)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if(startup&&SessionOnly)return;
            if(startup)
                foreach(string flag in Environment.GetCommandLineArgs())
                    if(flag is "-screen-fullscreen" or "-screen-width" or "-screen-height")return;
            var native=NativeSize;
            if(native.x<=0||native.y<=0)return;
            var size=new Vector2Int(displayWidth,displayHeight);
            if(size.x<800||size.y<540||size.x>native.x||size.y>native.y)
                size=windowed?new Vector2Int(Mathf.Min(1440,native.x*9/10),Mathf.Min(810,native.y*9/10)):native;
            var mode=windowed?FullScreenMode.Windowed:FullScreenMode.FullScreenWindow;
            if(Screen.fullScreenMode!=mode||Screen.width!=size.x||Screen.height!=size.y)
                Screen.SetResolution(size.x,size.y,mode);
#endif
        }
        public Key march=Key.F,stop=Key.X,hold=Key.H,recall=Key.R,idle=Key.I,baseKey=Key.Space,army=Key.Q,build=Key.B;
        public const string DefaultLobby=Online.LobbyUrl;
        public string lobby=DefaultLobby;
        public static ClientOptions Load()
        {
            var value=new ClientOptions();
            if(Application.isMobilePlatform){value.fps=30;value.quality=0;}
            try {var s=PlayerPrefs.GetString("tide.settings.v1",""); if(!string.IsNullOrEmpty(s))JsonUtility.FromJsonOverwrite(s,value);}
            catch(ArgumentException) {Debug.LogWarning("设置文件已损坏，恢复默认设置");}
            if(value.fps!=30&&value.fps!=60&&value.fps!=120)value.fps=Application.isMobilePlatform?30:60;
            value.quality=value.quality==0?0:1;
            if(!(value.scale>=.9f&&value.scale<=1.1f))value.scale=1;
            if(!(value.font>=.95f&&value.font<=1.13f))value.font=1;
            if(!(value.pan>=.1f&&value.pan<=5))value.pan=1;
            if(!(value.edgePan>=.1f&&value.edgePan<=5))value.edgePan=1;
            if(!Application.isMobilePlatform)
            {
                var native=NativeSize;
                if(value.displayWidth<800||value.displayHeight<540||value.displayWidth>native.x||value.displayHeight>native.y)
                    value.displayWidth=value.displayHeight=0;
            }
            return value;
        }
        public void Apply()
        {
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=fps;
            Screen.sleepTimeout=SleepTimeout.NeverSleep;
        }
        public void Save()
        {
            Apply();
            if(SessionOnly)return;
            PlayerPrefs.SetString("tide.settings.v1",JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }
    }
}
