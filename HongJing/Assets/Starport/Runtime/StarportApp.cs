using System;
using System.Collections.Generic;
using Tide.Client;
using Tide.Net;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using static Tide.Client.Palette;

namespace Starport
{
    [DefaultExecutionOrder(65)]
    public sealed partial class StarportApp:MonoBehaviour
    {
        [SerializeField] Camera backdrop;
        [SerializeField] Canvas canvas;
        enum ScreenKind { Login, Register, Endpoint, Appeal, Profile, SignOut, Lost, Connecting }
        ScreenKind view;
        BridgeUI ui;
        SessionLink link;
        ClientOptions options;
        readonly List<TMP_InputField> fields=new List<TMP_InputField>(4);
        string url,editUrl,account="",password="",nickname="",appeal="",rename="";
        string message="";
        bool warning,remember,stored,showPassword,leaving,localOnly;
        string startMode="";
        bool entered;
        ScreenKind cancelSignOut;
        Profile localProfile;
        Profile Me=>localOnly?localProfile:link.Player;
        TextMeshProUGUI notice;
        RectTransform blocker,loader;
        TMP_InputField focusLater;
        int focusAt;
        float W=>ui.W;
        float H=>ui.H;
        bool Signed=>localOnly?localProfile!=null:link.SignedIn;
        bool Locked=>leaving||link.Busy;
        bool AuthView=>view==ScreenKind.Login||view==ScreenKind.Register||view==ScreenKind.Endpoint||view==ScreenKind.Appeal;
        public void Bind(Camera camera,Canvas uiCanvas){backdrop=camera;canvas=uiCanvas;}

        void Start()
        {
#if TIDE_PUBLIC
            var previous=Crossing.Take(Titles.Lobby);
            options=ClientOptions.Load();
            link=previous?.Link??new SessionLink();
            url=!string.IsNullOrEmpty(link.Origin)?link.Origin:
                string.IsNullOrEmpty(options.lobby)?ClientOptions.DefaultLobby:options.lobby;
#else
            string[] flags=Titles.TestArguments();
            if(Titles.Diagnostic(flags)&&!Application.isEditor)
            {
                leaving=true;
                SceneManager.LoadScene(Titles.Game);
                return;
            }
            var previous=Crossing.Take(Titles.Lobby);
            startMode=previous!=null?"":Array.IndexOf(flags,"-tideAirRaid")>=0?"airRaid":
                Array.IndexOf(flags,"-tideDistrict")>=0?"district":Array.IndexOf(flags,"-tideColumn")>=0?"column":Array.IndexOf(flags,"-tideHarbor")>=0?"harbor":
                Array.IndexOf(flags,"-tidePlay")>=0?"skirmish":"";
            bool qa=StartProbe(flags);
            options=qa?new ClientOptions {SessionOnly=true}:ClientOptions.Load();
            link=previous?.Link??new SessionLink(qa);
            url=qa?ProbeUrl:!string.IsNullOrEmpty(link.Origin)?link.Origin:
                string.IsNullOrEmpty(options.lobby)?ClientOptions.DefaultLobby:options.lobby;
#endif
            if(previous==null)options.ApplyDisplay(true);
            Titles.WindowTitle();
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=Mathf.Clamp(options.fps,30,60);
            Application.runInBackground=true;
            UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.Enable();
            ui=new BridgeUI(canvas,()=>{}){DragUnits=options.DragDistance};
            gameObject.AddComponent<TouchGuard>().ui=ui;
#if TIDE_PUBLIC
            pendingPass=previous;
            RequestRelease();
#else
            ContinueLogin(previous);
#endif
        }

        void ContinueLogin(Crossing previous)
        {
            link.Reply+=Reply;
            // Reading an existing record is distinct from opting in to saving
            // credentials for a newly typed account on this device.
            stored=link.SignedIn?link.Stored:link.Contact(url,true,true)&&link.Stored;
            remember=false;
            if(previous?.Mode=="account"&&previous.Title==Titles.Tide)
            {
                if(previous.Local&&stored&&LocalValid()&&previous.Owner==localProfile.id)
                {
                    localOnly=true;
                    Show(ScreenKind.Profile);
                    return;
                }
                if(!previous.Local&&link.SignedIn&&previous.Owner==link.Player.id)
                {
                    entered=true;
#if !TIDE_PUBLIC
                    Launches=previous.ApprovedCount;
#endif
                    Show(ScreenKind.Profile);
                    return;
                }
            }
            if(link.SignedIn)ResetLogin("请重新登录",true);
            else
            {
                Show(ScreenKind.Login);
                if(!string.IsNullOrEmpty(previous?.Notice))Status(previous.Notice,true);
                else if(previous?.Local==true)
                    Status(previous.Mode=="account"?"离线身份已不可用，请重新登录":"联网后可继续上次登录");
            }
        }

        void OnDestroy()
        {
#if TIDE_PUBLIC
            StopUpdating();
#endif
            if(link!=null)
            {
                link.Reply-=Reply;
                if(!leaving)link.Dispose();
            }
            if(ui!=null)UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.Disable();
            ui?.Dispose();
        }
        void OnApplicationFocus(bool focus)
        {
            if(ui==null||leaving)return;
            if(!focus&&showPassword)
            {
                showPassword=false;
                foreach(var field in fields)
                    if(field&&field.name=="Password")UpdateMask(field);
            }
            if(focus)Titles.WindowTitle();
        }
        void Update()
        {
            if(ui==null||leaving)return;
#if TIDE_PUBLIC
            if(!versionReady){PollRelease();return;}
#endif
            if(ui.Changed)Refresh();
            link.Pump(false);
            if(leaving)return;
            if(loader)loader.localEulerAngles=new Vector3(0,0,-240*Time.unscaledTime);
            if(Locked)return;
            if(focusLater&&Time.frameCount>=focusAt)
            {
                Focus(focusLater);focusLater=null;
            }
            Keys();
        }
        void Keys()
        {
            var k=Keyboard.current;
            if(k==null)return;
            int at=fields.FindIndex(f=>f&&(f.isFocused||EventSystem.current?.currentSelectedGameObject==f.gameObject));
            if(k.tabKey.wasPressedThisFrame&&fields.Count>0)
            {
                bool back=k.leftShiftKey.isPressed||k.rightShiftKey.isPressed;
                Focus(fields[at<0?(back?fields.Count-1:0):(at+fields.Count+(back?-1:1))%fields.Count]);return;
            }
            if(k.escapeKey.wasPressedThisFrame)
            {
                if(at>=0){EventSystem.current.SetSelectedGameObject(null);return;}
                switch(view)
                {
                    case ScreenKind.SignOut: Show(cancelSignOut);break;
                    case ScreenKind.Profile: ReturnToMenu();break;
                    case ScreenKind.Register: case ScreenKind.Endpoint: case ScreenKind.Appeal: Show(ScreenKind.Login);break;
                }
            }
        }
        void Focus(TMP_InputField item)
        {
            if(!item||!item.isActiveAndEnabled||!EventSystem.current)return;
            EventSystem.current.SetSelectedGameObject(item.gameObject);
            BridgeUI.Activate(item);
        }
        void Show(ScreenKind target)
        {
            if(leaving)return;
            if(target==ScreenKind.SignOut)cancelSignOut=view;
            if(view!=target){password="";showPassword=false;}
            view=target;
            message="";warning=false;
            if(view==ScreenKind.Profile)rename=Me?.name??"";
            Refresh();
        }
        void Refresh()
        {
            if(!Signed&&!AuthView)view=ScreenKind.Login;
            if(view==ScreenKind.Endpoint)showPassword=false;
            fields.Clear();focusLater=null;visibilityIcon=null;
            if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);
            ui.Measure(1,options.avoidFold);
            ui.TextSize=Mathf.Clamp(options.font,1,1.16f);
            ui.Reset();
            notice=null;blocker=loader=null;
            if(AuthView)AccountScreen();
            else IdentityScreen();
            if(!notice)notice=ui.Mid("",38,H-62,W-76,38,16,Text);
            Status(message,warning);
            if(link.Busy)LockScreen();
        }
        void Status(string text,bool trouble=false)
        {
            message=text??"";warning=trouble;
            if(!notice)return;
            notice.text=message;
            notice.color=warning?C(0xFFAD91):C(0x91F1D6);
        }
        void LockScreen(string text=null)
        {
            if(blocker)return;
            blocker=ui.Area("Waiting",0,0,W,H);
            var old=ui.In(blocker);
            ui.Fill(0,0,W,H,C(0x010914,text==null?.20f:.66f),true);
            float x=W*.5f-178,y=H*.5f-38;
            var plate=ui.Fill(x,y,356,76,Deck);
            CommandArt.Plate(plate);
            Insignia(Badge.Radar,Sign.Connection,x+9,y+9,58,Silver);
            loader=Icon(Sign.Spin,x+310,y+24,28,Amber).rectTransform;
            loader.pivot=Vector2.one*.5f;
            loader.anchoredPosition+=new Vector2(14,-14);
            ui.Label(text??"请稍候",x+80,y,220,76,19,White);
            ui.In(old);
        }
        void Unlock()
        {
            if(blocker)BridgeUI.Drop(blocker);
            blocker=loader=null;
        }
        void Quit()
        {
            if(Locked)return;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying=false;
#else
            Application.Quit();
#endif
        }
    }
}
