#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Tide.Client;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Starport
{
    public sealed partial class StarportApp
    {
        string ProbeUrl;
        bool StartProbe(string[] flags)
        {
            int i=Array.IndexOf(flags,"-starportCheck");
            int profile=Array.IndexOf(flags,"-starportProfile");
            if(i<0 && profile<0)return false;
            if(i<0){Application.Quit(5);ProbeUrl="http://127.0.0.1:1";return true;}
            if(i+2>=flags.Length||!int.TryParse(flags[i+1],out int port)||port<1024||port>65535||
                !Guid.TryParseExact(flags[i+2],"N",out Guid id))
            {
                Application.Quit(5);ProbeUrl="http://127.0.0.1:1";return true;
            }
            ProbeUrl="http://127.0.0.1:"+port;
            if(profile>=0&&!LauncherScope.Begin(flags,ProbeUrl,id,profile))
            {
                Application.Quit(5);ProbeUrl="http://127.0.0.1:1";return true;
            }
            if(!FindAnyObjectByType<LauncherCheck>())
            {
                var host=new GameObject("潮界工事入口回归");
                DontDestroyOnLoad(host);
                host.AddComponent<LauncherCheck>().Init(ProbeUrl,id);
            }
            return true;
        }

        internal bool ScreenIs(string key)=>!leaving&&link!=null&&!link.Busy&&view.ToString()==key;
        internal bool Authenticated=>Signed&&link.SignedIn;
        internal int Launches {get;private set;}=-1;
        internal string Nick=>Me?.name;
        internal bool Rejected=>warning;
        internal bool HasPicker=>ui.Base.Find("PlayTitle")||ui.Base.Find("Title.tideworks");
        internal bool HiddenPass=>!showPassword;
        internal void DrainProbe(bool release)
        {
            // The diagnostic driver lives on a separate DontDestroyOnLoad host.
            // Never change the normal account screen or its close button path.
            if(link?.IsCheck!=true||options==null||!options.SessionOnly)return;
            enabled=false;
            if(!release)return;
            if(canvas){canvas.enabled=false;canvas.worldCamera=null;}
            if(backdrop)backdrop.enabled=false;
        }
    }

    // Standalone test only. Require an isolated loopback instance before
    // issuing even a single account mutation. Run identifiers are random.
    internal sealed partial class LauncherCheck:MonoBehaviour
    {
        string origin,root,phase="begin",run;
        int total;
        bool done,finishing;
        double began;
        StarportApp App=>FindAnyObjectByType<StarportApp>();
        TideGame Game=>FindAnyObjectByType<TideGame>();
        Canvas Root=>FindAnyObjectByType<Canvas>();
        [Serializable] sealed class Health { public bool ok=false,test=false; public string role=""; }
        internal void Init(string url,Guid id)
        {
            origin=url;run=id.ToString("N");
            root=LauncherScope.Active ? Path.Combine(LauncherScope.Home,"report-"+run) :
                Path.Combine(Application.persistentDataPath,"Reports","starport-"+run);
            if(Directory.Exists(root)){done=true;Application.Quit(6);return;}
            Directory.CreateDirectory(root);
            began=Time.realtimeSinceStartupAsDouble;
            Debug.Log("[STARPORT-REPORT] "+root);
            Log("START "+Application.version+" "+Screen.width+"x"+Screen.height);
            Application.logMessageReceived+=Errors;
            StartCoroutine(Run());
        }
        void OnDestroy()=>Application.logMessageReceived-=Errors;
        IEnumerator ExitProbe()
        {
            if(done||finishing)yield break;
            phase="stop-driver";
            var app=App;
            if(app)app.DrainProbe(false);
            Log("DRAIN stop submissions frame="+Time.frameCount);
            yield return null;
            if(app)app.DrainProbe(true);
            yield return null;
            Log("DRAIN cameras released frame="+Time.frameCount);
            yield return null;
            yield return null;
            if(done)yield break;
            Log("DRAIN request quit frame="+Time.frameCount+" checks="+total);
            finishing=true;
            Application.Quit(0);
        }
        void OnApplicationQuit()
        {
            if(!finishing||done)return;
            done=true;
            Log("DRAIN OnApplicationQuit");
            Log("PASS total="+total);
        }
        void Update()
        {
            if(!done&&Time.realtimeSinceStartupAsDouble-began>160)Fail("timeout");
        }
        void Errors(string text,string trace,LogType type)
        {
            if(type==LogType.Exception||type==LogType.Error||type==LogType.Assert)Fail(type.ToString());
        }
        void Log(string msg)=>File.AppendAllText(Path.Combine(root,"launcher.log"),
            (Time.realtimeSinceStartupAsDouble-began).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" "+msg+"\n");
        void Fail(string why)
        {
            if(done)return;
            done=true;
            Log("FAIL "+phase+" "+why);
            Application.Quit(2);
        }
        void Require(bool ok,string label)
        {
            if(!ok){Fail(label);throw new InvalidOperationException(label);}
            Log("OK "+label);total++;
        }
        IEnumerator Wait(string label,Func<bool> ready,int timeout=22)
        {
            phase=label;
            double end=Time.realtimeSinceStartupAsDouble+timeout;
            yield return null;
            while(!ready()&&Time.realtimeSinceStartupAsDouble<end)yield return null;
            Require(ready(),label);
            yield return null;
        }
        bool View(string target)=>App&&App.ScreenIs(target);
        T Element<T>(string name) where T:Component
        {
            var found=Root.GetComponentsInChildren<T>(false).Where(c=>c.name==name).ToArray();
            if(found.Length!=1)throw new InvalidOperationException("Control "+name+" "+found.Length);
            return found[0];
        }
        void Click(string key)
        {
            phase="click "+key;
            var b=Element<Button>(key);
            if(!b.interactable||!b.isActiveAndEnabled)throw new InvalidOperationException(key);
            var corners=new Vector3[4];((RectTransform)b.transform).GetWorldCorners(corners);
            foreach(var point in corners)
                if(point.x<-.1f||point.y<-.1f||point.x>Screen.width+.1f||point.y>Screen.height+.1f)
                    throw new InvalidOperationException("Outside "+key);
            b.onClick.Invoke();
        }
        void Type(string key,string value)
        {
            phase="field "+key;
            var t=Element<TMP_InputField>(key);
            t.text=value;t.ForceLabelUpdate();
        }
        IEnumerator Picture(string id)
        {
            phase=id;yield return null;yield return null;
            var canvas=Root;
            var g=new GameObject("Launcher check camera",typeof(Camera));
            var cam=g.GetComponent<Camera>();
            var rt=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var old=RenderTexture.active;
            var prior=canvas.renderMode;
            try
            {
                cam.enabled=false;cam.cullingMask=1<<canvas.gameObject.layer;cam.targetTexture=rt;
                cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
                cam.orthographic=true;cam.orthographicSize=5;
                cam.nearClipPlane=.1f;cam.farClipPlane=10;cam.allowMSAA=false;cam.allowHDR=false;
                cam.GetUniversalAdditionalCameraData().renderShadows=false;
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=cam;canvas.planeDistance=1;
                Canvas.ForceUpdateCanvases();
                cam.Render();
                RenderTexture.active=rt;
                var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false,false);
                tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();
                File.WriteAllBytes(Path.Combine(root,id+".png"),tex.EncodeToPNG());
                float high=0,low=1;
                for(int y=8;y<rt.height;y+=13)for(int x=8;x<rt.width;x+=13)
                {
                    float v=tex.GetPixel(x,y).grayscale;
                    high=Mathf.Max(high,v);low=Mathf.Min(low,v);
                }
                Object.Destroy(tex);
                Require(high-low>.37f,"image "+id);
                var clipped=canvas.GetComponentsInChildren<TMP_Text>().Where(t=>!string.IsNullOrEmpty(t.text)&&t.isTextTruncated).ToArray();
                Require(clipped.Length==0,id+" truncation="+clipped.Length);
            }
            finally
            {
                canvas.worldCamera=null;canvas.renderMode=prior;cam.targetTexture=null;
                Object.Destroy(g);RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);
                Canvas.ForceUpdateCanvases();
            }
            yield return null;
        }
        IEnumerator ProbeQuickDeployment()
        {
            Click("Btn·快速开战");
            yield return Wait("deployment-shown",()=>Game&&Game.ScreenPage==Page.Council&&HasButton("Btn·开始对局"));
            Require(Game.Game==null,"deployment-before-simulation");
            Click("Btn·开始对局");
        }

        IEnumerator Run()
        {
            if(LauncherScope.Active){yield return ProfileRun();yield break;}
            phase="isolation";
            using(var request=UnityWebRequest.Get(origin+"/health"))
            {
                request.redirectLimit=0;request.timeout=12;
                yield return request.SendWebRequest();
                var health=request.result==UnityWebRequest.Result.Success?JsonUtility.FromJson<Health>(request.downloadHandler.text):null;
                Require(health!=null&&health.ok&&health.test&&health.role=="lobby","isolated-loopback");
            }
            yield return Wait("login",()=>View("Login"));
            Require(!App.Authenticated&&!App.HasPicker&&App.Launches==-1&&!Game,"no-catalog-or-game-before-login");
            yield return Picture("00-login");
            Click("Connection");yield return Wait("endpoint",()=>View("Endpoint"));
            Type("Endpoint","http://invalid.example");
            Click("SaveEndpoint");Require(App.Rejected&&App.ScreenIs("Endpoint"),"refuse-plain-endpoint");
            yield return Picture("01-endpoint");
            Type("Endpoint",origin);Click("SaveEndpoint");yield return Wait("saved",()=>View("Login"));
            Click("Register");yield return Wait("register-form",()=>View("Register"));
            yield return Picture("02-register");
            string name="qa_star_"+run.Substring(0,16);
            string secret=Guid.NewGuid().ToString("N")+"X9";
            Type("Account",name);Type("Password","small");Type("Nickname","黎明号");
            Click("Submit");Require(App.Rejected&&!App.Authenticated,"registration-validation");
            Type("Password",secret);
            Require(App.HiddenPass&&Element<TMP_InputField>("Password").inputType==TMP_InputField.InputType.Password,"password-mask");
            Click("Reveal");
            Require(!App.HiddenPass,"show-password-choice");
            Click("Reveal");
            Require(App.HiddenPass,"hide-password-choice");
            // A second tap on the same frame must not issue another launch.
            var submit=Element<Button>("Submit");
            submit.onClick.Invoke();submit.onClick.Invoke();
            bool raid=Array.IndexOf(Environment.GetCommandLineArgs(),"-tideAirRaid")>=0;
            if(raid)
            {
                yield return Wait("air-raid-deployment",()=>Game&&!App&&Game.ScreenPage==Page.Council&&HasButton("Btn·开始对局"),36);
                Require(Game.Game==null && HasButton("Btn·空中突袭"),"air-raid-before-simulation");
                yield return Picture("05-air-deployment");
                Click("Btn·开始对局");
                yield return Wait("air-raid-handover",()=>Game&&Game.ScreenPage==Page.Board&&Game.Game?.View.tick>2370,36);
                Require(Game.Game.AirRaid && !Game.Game.Network && Game.Game.Me.faction==1 &&
                    Game.Game.View.players[1].faction==0 && Game.Game.View.entities.Take(Game.Game.View.EntityCount)
                        .Count(e=>e.owner==0 && e.kind==Tide.Sim.Kind.Jetpack)==3,"air-raid-flying-rifles");
                Game.Port();
            }
            yield return Wait("title-scene",()=>Game&&Game.ScreenPage==Page.Port&&!App,36);
            yield return Picture("03-direct-menu");
            Click("Btn·账号管理");
            yield return Wait("account",()=>View("Profile")&&!Game,36);
            Require(App.Authenticated&&!App.HasPicker&&App.Nick=="黎明号"&&App.Launches==1,"direct-authorized-entry");
            yield return Picture("04-profile");
            Type("Rename","极地测绘员");Click("SaveName");
            yield return Wait("rename",()=>View("Profile")&&App.Nick=="极地测绘员");
            Click("CloseProfile");
            yield return Wait("account-to-menu",()=>Game&&Game.ScreenPage==Page.Port&&!App,36);
            yield return Picture("05-game-menu");
            Click("Btn·联机大厅");
            yield return Wait("no-second-signin",()=>Game&&Game.ScreenPage==Page.Lobby);
            yield return Picture("06-online");
            Game.CheckPlatformBack();
            yield return Wait("game-home",()=>Game&&Game.ScreenPage==Page.Port);
            yield return ProbeQuickDeployment();
            yield return Wait("offline-start",()=>Game&&Game.ScreenPage==Page.Board&&Game.Game?.View.tick>3);
            Require(!Game.Game.Network,"offline-simulation");
            Game.Port();
            yield return Wait("return-option",()=>Game&&Game.ScreenPage==Page.Port);
            Click("Btn·账号管理");
            yield return Wait("back-to-account",()=>View("Profile")&&!Game,36);
            Require(App.Nick=="极地测绘员"&&!App.HasPicker&&App.Launches==1,"same-account-one-launch");
            yield return Picture("07-returned");
            Click("Logout");yield return null;
            yield return Picture("08-sign-out");
            Click("ConfirmLogout");yield return Wait("signout",()=>View("Login"));
            Require(!App.Authenticated&&!App.HasPicker&&App.Launches==-1,"catalog-cleared");
            Type("Account",name);Type("Password","invalid-test-password");
            Click("Submit");yield return Wait("reject-login",()=>View("Login")&&App.Rejected);
            Require(!App.Authenticated&&!App.HasPicker,"no-guest-entry");
            Type("Password",secret);Click("Submit");
            yield return Wait("second-signin",()=>Game&&Game.ScreenPage==Page.Port&&!App,36);
            Click("Btn·账号管理");
            yield return Wait("second-profile",()=>View("Profile")&&!Game,36);
            Require(App.Nick=="极地测绘员"&&App.Launches==2,"profile-and-count-persist");
            Click("Logout");yield return null;Click("ConfirmLogout");
            yield return Wait("closed",()=>View("Login"));
            yield return ExitProbe();
        }
    }
}
#endif
