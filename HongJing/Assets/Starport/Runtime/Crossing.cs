using System;
using Tide.Client;
using Tide.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Starport
{
    // Only code shipped with this client can open a scene. Catalog text
    // never supplies file names, commands, or downloadable code.
    internal static class Titles
    {
        internal const string Lobby="Starport";
        internal const string Tide="tideworks";
        internal const string Game="Tideworks";
        internal static string Scene(string id)=>id switch { Tide=>Game,_=>null };
        internal static void Logo(Tide.Client.BridgeUI ui,float x,float y,float width)
        {
            var texture=Resources.Load<Texture2D>("Starport/TideTitle");
            float height=width*110f/472f;
            if(texture)ui.Picture(texture,x,y,width,height);
            else ui.Label("潮界工事",x,y,width,height,height*.78f,global::Tide.Client.Palette.Text,TMPro.TextAlignmentOptions.MidlineLeft,true);
        }

        // Keep the existing Windows product name and persistentDataPath. Limit
        // the caption change to the Unity player on this application's UI thread.
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
        static extern int GetClassNameW(IntPtr hwnd,System.Text.StringBuilder text,int size);
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
        static extern bool SetWindowTextW(IntPtr hwnd,string text);
#endif
        internal static void WindowTitle()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            var handle=GetActiveWindow();
            if(handle==IntPtr.Zero)return;
            var name=new System.Text.StringBuilder(64);
            if(GetClassNameW(handle,name,name.Capacity)>0&&name.ToString()=="UnityWndClass")
                SetWindowTextW(handle,"潮界工事");
#endif
        }
        internal static bool Installed(PlatformGame title)=>title!=null&&Scene(title.id)!=null&&Application.CanStreamedLevelBeLoaded(Scene(title.id));
#if !TIDE_PUBLIC
        internal static string[] TestArguments()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Android launches via an Intent. Accept only the local campaign
            // suite and a fresh session ID, never arbitrary flags or paths.
            if(Application.identifier=="org.tideworks.community.frontierqa" ||
               Application.identifier=="org.tideworks.community.coastqa")
            {
                using var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity=player.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent=activity.Call<AndroidJavaObject>("getIntent");
                string id=intent?.Call<string>("getStringExtra","tideCoastSession");
                if(Guid.TryParseExact(id,"N",out _))
                    return new[]{"-tideResumeTest","coast","-tideSession",id};
            }
#endif
            return Environment.GetCommandLineArgs();
        }

        internal static bool Diagnostic(string[] flags)
        {
            // These are isolated regression harnesses. The ordinary play and
            // harbor shortcuts still require both identity and launch approval.
            foreach(string flag in flags)
            {
                switch(flag)
                {
                    case "-tidePair": case "-tideValidate": case "-tidePerf":
                    case "-tideGestures": case "-tideResumeTest": case "-tideJourney":
                    case "-tideDevices": case "-tideNations": case "-tideAtlas": case "-tideFrames": case "-tideReel":
                        return true;
                }
            }
            return false;
        }
#endif
    }

    // One-shot memory handoff between account and gameplay scenes. No tokens in arguments.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class Crossing
    {
        static Crossing next;
        internal SessionLink Link;
        internal string Title,Target,Notice,Owner,Origin,Mode;
        internal bool Local;
#if !TIDE_PUBLIC
        internal int ApprovedCount=-1;
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            next?.Link?.Dispose();
            next=null;
        }
        internal static Crossing Take(string scene)
        {
            var pass=next;
            next=null;
            if(pass==null||pass.Target==scene)return pass;
            pass.Link?.Dispose();
            return null;
        }
        internal AsyncOperation Go(string target)
        {
            if(next!=null||!Application.CanStreamedLevelBeLoaded(target))return null;
            next=this;Target=target;
            try
            {
                var operation=SceneManager.LoadSceneAsync(target,LoadSceneMode.Single);
                if(operation==null)next=null;
                return operation;
            }
            catch(Exception)
            {
                next=null;return null;
            }
        }
    }
}
