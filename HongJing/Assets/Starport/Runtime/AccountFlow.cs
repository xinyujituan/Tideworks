using System;
using System.Linq;
using Tide.Client;
using Tide.Net;
using UnityEngine;

namespace Starport
{
    public sealed partial class StarportApp
    {
        void Send(string operation,LobbyRequest body=null)
        {
            if(Locked)return;
            if(!link.Submit(operation,body))
            {
                if(view==ScreenKind.Connecting)Show(ScreenKind.Lost);
                Status("连接未建立，请检查服务器地址",true);
                return;
            }
            Status("");
            LockScreen(operation switch {
                "login"=>"正在登录", "register"=>"正在创建账号", "library"=>"正在确认游戏状态",
                "launch"=>Returning?"正在恢复房间":"正在进入潮界工事",
                "logout"=>"正在退出账号","me"=>"正在恢复登录",
                "rename"=>"正在更新昵称",_=>"正在提交"
            });
        }
        void SubmitAccount()
        {
            if(Locked)return;
            if(view==ScreenKind.Endpoint)
            {
                if(!SessionTransport.Origin(editUrl,link.IsCheck,out string origin)){Status("请输入 HTTPS 根地址，本机可用回环 HTTP",true);return;}
                if(url!=origin){link.Forget(false);account=nickname=appeal="";}
                url=origin;
                stored=link.Contact(url,true,true)&&link.Stored;
                remember=false;
                Show(ScreenKind.Login);Status("已切换服务器地址");return;
            }
            if(view==ScreenKind.Profile)
            {
                if(string.IsNullOrWhiteSpace(rename)){Status("请填写昵称",true);return;}
                if(localOnly||link.Room!=null)return;
                if(Me?.name==rename.Trim()){Status("昵称没有变化");return;}
                Send("rename",new LobbyRequest{name=rename.Trim()});return;
            }
            if(view!=ScreenKind.Login&&view!=ScreenKind.Register&&view!=ScreenKind.Appeal)return;
            account=account.Trim();
            if(account.Length<3||account.Length>32||account.Any(c=>!(c>='0'&&c<='9'||c>='a'&&c<='z'||c>='A'&&c<='Z'||c=='_')))
            {Status("账号需用 3 至 32 位英文、数字或下划线",true);return;}
            if(password.Length<8||string.IsNullOrWhiteSpace(password)){Status("请填写至少 8 位密码",true);return;}
            if(view==ScreenKind.Register&&string.IsNullOrWhiteSpace(nickname)){Status("请填写玩家昵称",true);return;}
            if(view==ScreenKind.Appeal&&string.IsNullOrWhiteSpace(appeal)){Status("请说明申诉原因",true);return;}
            if(!link.Contact(url,false,remember)){Status("请在连接设置中检查服务器地址",true);return;}
            var data=new LobbyRequest{account=account,password=password,name=nickname.Trim(),
                text=view==ScreenKind.Appeal?appeal.Trim():Application.platform.ToString()};
            Send(view==ScreenKind.Login?"login":view==ScreenKind.Register?"register":"appeal",data);
        }
        void Resume()
        {
            if(Locked||!link.CanPersist)return;
            if(!link.Contact(url,true,true)||!link.HasToken)
            {
                ResetLogin("本机没有可用的登录记录",true);return;
            }
            Send("me");
        }
        bool Returning=>!localOnly&&link.Room!=null;
        void ReturnToMenu()
        {
            if(Locked)return;
            if(localOnly)
            {
                if(!LocalValid()){ResetLogin(permitProblem,true);return;}
                Transfer();return;
            }
            Show(ScreenKind.Connecting);
            // A return from account settings only refreshes access and room state.
            // A new sign-in must be authorized by launch once before entering.
            if(entered)Send("library");
            else Send("launch",new LobbyRequest{target=Titles.Tide});
        }
        void ResetLogin(string text,bool danger=false)
        {
            link.Forget(false);
            localOnly=false;localProfile=null;
            entered=false;
#if !TIDE_PUBLIC
            Launches=-1;
#endif
            remember=showPassword=false;
            stored=link.Contact(url,true,true)&&link.Stored;
            account=password=nickname=rename=appeal="";
            Show(ScreenKind.Login);Status(text,danger);
        }
        void Reply(string op,LobbyReply reply,bool automatic)
        {
            if(leaving)return;
            Unlock();
            if(!reply.ok)
            {
                string reason=string.IsNullOrWhiteSpace(reply.error)?"请求未完成，请重试":reply.error;
                if(reply.code=="SESSION"||reply.code=="BANNED")
                {
                    link.Forget(true);
                    ResetLogin(reason,true);
                    if(reply.code=="BANNED"){Show(ScreenKind.Appeal);Status(reason,true);}
                    return;
                }
                if(op=="launch"||op=="library")
                {
                    if(reply.code=="GAME_UNAVAILABLE"||reply.code=="GAME_UNKNOWN")link.RemovePractice();
                    // An already assigned room can remain available during an
                    // entry closure. Re-read its server-side membership first.
                    if(op=="launch"&&reply.code=="GAME_UNAVAILABLE"&&Returning){Send("launch",new LobbyRequest{target=Titles.Tide});return;}
                    Show(ScreenKind.Lost);Status(reason,true);return;
                }
                else if(op=="logout"&&link.NoPlatformResponse)
                {
                    link.Forget(true);
                    ResetLogin("本机登录已清除，未能确认服务器退出",true);
                    return;
                }
                else if(op=="me"&&stored&&reply.code=="TEMP"&&link.NoPlatformResponse)
                {
                    if(!OpenLocal())ResetLogin(permitProblem,true);
                    return;
                }
                else if(op=="me"&&localOnly)
                {
                    ResetLogin(reason,true);
                    return;
                }
                if(op=="login"||op=="register"||op=="appeal")
                {
                    password="";showPassword=false;Refresh();
                }
                Status(reason,true);return;
            }
            switch(op)
            {
                case "register":case "login":case "me":
                    if(!link.SignedIn){ResetLogin("未能确认登录身份",true);return;}
                    localOnly=entered=false;
                    localProfile=null;permitLabel="";
                    account=password=appeal=nickname="";
                    if(!link.IsCheck&&options.lobby!=link.Origin){options.lobby=link.Origin;options.Save();}
                    stored=link.Stored;
                    ReturnToMenu();
                    return;
                case "appeal":ResetLogin("申诉已提交，恢复登录后可查阅回复");return;
                case "logout":ResetLogin("已退出账号");return;
                case "rename":Show(ScreenKind.Profile);Status("昵称已更新");return;
                case "library":
                case "launch":
                    var title=Array.Find(reply.games??Array.Empty<PlatformGame>(),g=>g!=null&&g.id==Titles.Tide);
                    if(!link.SignedIn){ResetLogin("请重新登录",true);return;}
                    if(title==null||!title.available)link.RemovePractice();
                    bool approved=title!=null&&title.available&&(op=="launch"||entered);
                    bool rejoin=title!=null&&op=="launch"&&Returning;
                    if(!approved&&!rejoin)
                    {
                        Show(ScreenKind.Lost);Status("暂未开放，请稍后重试",true);return;
                    }
                    if(!Titles.Installed(title))
                    {
                        Show(ScreenKind.Lost);Status("缺少游戏场景，请检查本机安装",true);return;
                    }
                    entered=true;
#if !TIDE_PUBLIC
                    Launches=title.launches;
#endif
                    if(approved&&op=="launch")RememberLocal();
                    Transfer();return;
            }
        }
        void Transfer()
        {
            if(!Signed||leaving||(!localOnly&&!entered))return;
            var pass=new Crossing
            {
                // Only the namespace crosses into an offline game.
                Link=localOnly?new SessionLink(link.IsCheck):link,Title=Titles.Tide,Owner=Me.id,Origin=url,Local=localOnly,
                Mode=startMode,Notice=remember&&!stored?"未能保留登录状态，下次请重新登录":""
            };
#if !TIDE_PUBLIC
            pass.ApprovedCount=Launches;
#endif
            if(pass.Go(Titles.Game)==null)
            {
                if(localOnly)pass.Link.Dispose();
                Show(ScreenKind.Lost);
                Status("无法加载游戏，请检查本机安装",true);return;
            }
            if(localOnly)link.Dispose();
            leaving=true;
            LockScreen(Returning?"正在返回房间":localOnly?"正在进入离线练习":"正在进入潮界工事");
        }
        void Logout()
        {
            if(Locked)return;
            if(localOnly){link.Forget(true);ResetLogin("已移除本机登录记录");}
            else Send("logout");
        }
    }
}
