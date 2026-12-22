#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Tide.Client;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace Starport
{
    public sealed partial class StarportApp
    {
        internal bool IsolatedProfile=>link.IsCheck && options.SessionOnly &&
            LauncherScope.Active && link.Origin==LauncherScope.Origin && link.CanPersist;
        internal bool KeepChoice=>remember;
        internal bool SavedChoice=>stored && link.Stored;
        internal bool PracticeOnly=>localOnly && localProfile!=null && !link.SignedIn &&
            !String.IsNullOrEmpty(permitLabel) && !HasPicker;
        internal void SimulateLostPracticePermit()
        {
            if(!IsolatedProfile||LauncherScope.Phase!="keep"||!SavedChoice)
                throw new InvalidOperationException("Isolated profile required");
            // The remembered sign-in now includes a launch. Remove just the
            // isolated permit to exercise a previously unlicensed device.
            link.RemovePractice();
        }
        internal bool ProfileMessage(string expected)=>message!=null&&message.Contains(expected);
    }

    internal sealed partial class LauncherCheck
    {
        string ProbeAccount=>"qa_star_"+LauncherScope.Group.Substring(0,16);
        string ProbeNick=>"潮汀"+LauncherScope.Group.Substring(0,8);
        bool HasButton(string name)=>Root.GetComponentsInChildren<Button>(false).Any(b=>b.name==name&&b.interactable);
        string DetailPath(string leaf)=>Path.Combine(LauncherScope.Home,leaf);
        void ProfileFiles(bool session,bool permit)
        {
            Require(LauncherScope.Active && File.Exists(DetailPath("tide-session.v1"))==session &&
                File.Exists(DetailPath("starport-practice.v1"))==permit,"profile-state");
        }
        IEnumerator ProfileNetwork(bool online)
        {
            using(var request=UnityWebRequest.Get(origin+"/health"))
            {
                request.redirectLimit=0;request.timeout=8;
                yield return request.SendWebRequest();
                if(!online)
                {
                    Require(request.responseCode<=0 && request.result==UnityWebRequest.Result.ConnectionError,
                        "no-listener-on-isolated-port");
                    yield break;
                }
                var health=request.result==UnityWebRequest.Result.Success ?
                    JsonUtility.FromJson<Health>(request.downloadHandler.text) : null;
                Require(health!=null&&health.ok&&health.test&&health.role=="lobby","isolated-loopback");
            }
        }
        IEnumerator ProfileLogin(bool register,bool keep,bool banned=false)
        {
            if(register)
            {
                Click("Register");
                yield return Wait("registration-form",()=>View("Register"));
                Type("Nickname",ProbeNick);
            }
            Require(App.IsolatedProfile && !App.KeepChoice && HasButton("KeepSession"),"manual-opt-in");
            if(keep)
            {
                Click("KeepSession");yield return null;
                Require(App.KeepChoice,"keep-selected");
            }
            Type("Account",ProbeAccount);
            string secret=Environment.GetEnvironmentVariable("TIDE_QA_STAR_PASS");
            Environment.SetEnvironmentVariable("TIDE_QA_STAR_PASS",null);
            Require(secret!=null&&secret.Length==40&&secret.All(Uri.IsHexDigit),"temporary-input");
            Type("Password",secret);secret=null;
            Require(App.HiddenPass,"masked");
            Click("Submit");
            if(banned)
            {
                yield return Wait("banned-appeal",()=>View("Appeal")&&App.Rejected);
                Require(!App.HasPicker&&!App.Authenticated&&!Game&&App.ProfileMessage("申诉"),"blocked-account");
                ProfileFiles(false,false);
                yield break;
            }
            yield return CheckOnlineEntry("explicit-sign-in");
            Require(!Game&&App.IsolatedProfile&&App.SavedChoice==keep&&App.Nick==ProbeNick,"identity-and-choice");
        }
        IEnumerator CheckOnlineEntry(string label)
        {
            yield return Wait(label,()=>Game&&Game.ScreenPage==Page.Port&&!App,50);
            Require(Game.Options.SessionOnly&&HasButton("Btn·联机大厅")&&HasButton("Btn·账号管理"),"normal-title-session-only");
            Click("Btn·账号管理");
            yield return Wait("online-title-return",()=>View("Profile")&&!Game&&App.Authenticated,50);
            Require(!App.HasPicker&&!App.PracticeOnly&&App.Nick==ProbeNick,"direct-authorized-entry");
        }
        void CheckLaunchCount(int expected)
        {
            Require(View("Profile")&&App.SavedChoice&&App.Launches==expected,"one-direct-entry");
            ProfileFiles(true,true);
        }
        IEnumerator ProfileExit(bool offline)
        {
            Require(View("Profile"),"exit-profile");
            Click("Logout");yield return Wait("exit-prompt",()=>View("SignOut"));
            Click("CancelLogout");yield return Wait("cancel-exit",()=>View("Profile"));
            ProfileFiles(true,true);
            Click("Logout");yield return Wait("confirm-exit",()=>View("SignOut"));
            Click("ConfirmLogout");
            yield return Wait(offline?"offline-forgotten":"online-signed-out",()=>View("Login"));
            Require(!HasButton("Resume")&&!App.Authenticated&&!App.HasPicker&&!Game,"no-resume-after-exit");
            ProfileFiles(false,false);
        }
        IEnumerator ProfileSelectOffline()
        {
            Click("Resume");
            yield return Wait("offline-game",()=>Game&&Game.ScreenPage==Page.Port&&!App,50);
            Require(Game.Options.SessionOnly&&!HasButton("Btn·联机大厅")&&HasButton("Btn·重新登录"),"offline-session");
            Click("Btn·账号管理");
            yield return Wait("practice-profile",()=>View("Profile")&&App.PracticeOnly&&!Game,50);
            Require(HasButton("RetryOnline")&&HasButton("CloseProfile")&&!App.Authenticated&&!Game,
                "only-approved-local-practice");
            ProfileFiles(true,true);
        }
        IEnumerator ProfileReturnOnline()
        {
            yield return ProfileSelectOffline();
            Click("RetryOnline");
            yield return Wait("still-offline",()=>View("Profile")&&App.PracticeOnly&&App.Rejected&&HasButton("RetryOnline"));
            File.WriteAllText(DetailPath("ready.check"),run);
            yield return Wait("restart-lobby",()=>File.Exists(DetailPath("online.check")),72);
            Require(File.ReadAllText(DetailPath("online.check"))==run,"matching-restart");
            yield return ProfileNetwork(true);
            Require(!Game&&App.PracticeOnly,"connection-not-a-launch");
            Click("RetryOnline");yield return CheckOnlineEntry("online-same-process");
            Require(App.Nick==ProbeNick&&!App.PracticeOnly&&App.Launches==4&&
                !HasButton("RetryOnline")&&!Game,"online-identity-restored-no-double-count");
            yield return Picture("01-reconnected");
            yield return ProfileExit(false);
        }
        IEnumerator ProfileOfflinePlay()
        {
            yield return ProfileSelectOffline();
            yield return Picture("01-practice");
            Click("CloseProfile");
            yield return Wait("local-title",()=>Game&&Game.ScreenPage==Page.Port&&!App,50);
            Require(Game.Options.SessionOnly&&!HasButton("Btn·联机大厅")&&HasButton("Btn·重新登录"),
                "practice-no-online-lobby");
            yield return Picture("02-practice-menu");
            yield return ProbeQuickDeployment();
            yield return Wait("practice-simulation",()=>Game&&Game.ScreenPage==Page.Board&&Game.Game?.View.tick>3,42);
            Require(!Game.Game.Network,"practice-no-network");
            Game.Port();yield return Wait("practice-ended",()=>Game&&Game.ScreenPage==Page.Port);
            Click("Btn·重新登录");
            yield return Wait("practice-return-login",()=>!Game&&View("Login")&&HasButton("Resume"),50);
            Require(!App.Authenticated&&!App.HasPicker&&App.SavedChoice,"practice-return-needs-choice");
        }
        IEnumerator ProfileRun()
        {
            string step=LauncherScope.Phase;
            Require(LauncherScope.Active&&origin==LauncherScope.Origin,"isolated-profile-root");
            yield return ProfileNetwork(!LauncherScope.Offline);
            yield return Wait("fresh-launch",()=>View("Login"));
            Require(!App.Authenticated&&!App.HasPicker&&!Game&&!App.KeepChoice&&App.IsolatedProfile,
                "manual-choice-required");
            bool empty=step=="temporary"||step=="keep"||step=="after-exit"||step=="reissue"||
                step=="no-identity"||step=="before-ban";
            Require(HasButton("Resume")==!empty&&App.SavedChoice==!empty,"resume-requires-saved-session");
            ProfileFiles(!empty,!empty&&step!="no-license"&&step!="activate");
            switch(step)
            {
                case "temporary":
                    yield return ProfileLogin(true,false);
                    Require(App.Launches==1,"first-authorized-entry");
                    ProfileFiles(false,false);
                    break;
                case "keep":
                    yield return ProfileLogin(false,true);
                    CheckLaunchCount(2);
                    App.SimulateLostPracticePermit();
                    ProfileFiles(true,false);
                    break;
                case "no-license": case "expired":
                    Click("Resume");
                    yield return Wait("practice-not-available",()=>View("Login")&&App.Rejected);
                    Require(!Game&&!App.HasPicker&&!App.Authenticated&&HasButton("Resume")&&
                        App.ProfileMessage(step=="expired"?"已过期":"暂无离线许可"),"no-expired-or-unissued-permit");
                    yield return Picture("01-license-missing");
                    break;
                case "activate":
                    yield return Picture("01-resume-choice");
                    Click("Connection");yield return Wait("switch-endpoint",()=>View("Endpoint"));
                    Type("Endpoint","http://127.0.0.1:1");Click("SaveEndpoint");
                    yield return Wait("different-endpoint",()=>View("Login"));
                    Require(!HasButton("Resume")&&!App.SavedChoice&&!Game,"no-cross-origin-restore");
                    Click("Connection");yield return Wait("original-address",()=>View("Endpoint"));
                    Type("Endpoint",origin);Click("SaveEndpoint");
                    yield return Wait("bound-profile",()=>View("Login")&&App.IsolatedProfile&&HasButton("Resume"));
                    Click("Resume");yield return CheckOnlineEntry("saved-sign-in");
                    CheckLaunchCount(3);
                    break;
                case "offline":
                    yield return ProfileOfflinePlay();
                    break;
                case "reconnect":
                    yield return ProfileReturnOnline();
                    break;
                case "after-exit": case "reissue": case "before-ban":
                    yield return ProfileLogin(false,true);
                    CheckLaunchCount(step=="after-exit"?5:step=="reissue"?7:8);
                    break;
                case "displace":
                    // A real second login invalidates the saved session. A
                    // temporary login must not silently overwrite the file.
                    yield return ProfileLogin(false,false);
                    Require(App.Launches==6,"temporary-second-session");
                    ProfileFiles(true,true);
                    break;
                case "revoked": case "banned":
                    Click("Resume");yield return Wait("rejected-after-server-change",()=>View("Login")&&App.Rejected);
                    Require(!App.HasPicker&&!App.Authenticated&&!HasButton("Resume")&&!Game,
                        "server-rejection-not-network-outage");
                    ProfileFiles(false,false);
                    if(step=="banned")yield return ProfileLogin(false,false,true);
                    yield return Picture("01-server-denial");
                    break;
                case "offline-exit":
                    yield return ProfileSelectOffline();
                    yield return ProfileExit(true);
                    break;
                case "no-identity":
                    yield return null;
                    Require(View("Login")&&!App.SavedChoice&&!Game,"offline-after-explicit-exit");
                    break;
                default:Fail("unknown-profile-check");yield break;
            }
            yield return ExitProbe();
        }
    }
}
#endif
