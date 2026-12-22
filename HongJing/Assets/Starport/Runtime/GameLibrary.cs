using Tide.Client;
using static Tide.Client.Palette;

namespace Starport
{
    public sealed partial class StarportApp
    {
        // This scene is also the account editor. It cannot select another
        // title or instantiate a match while a credential is being changed.
        void IdentityScreen()
        {
            Backdrop();
            float x=FormX,w=FormWidth,top=(H-630)*.5f,y=top+158;
            Brand(x,top);
            if(view==ScreenKind.Connecting)return;
            if(view==ScreenKind.Lost)
            {
                Heading(Badge.Alarm,"暂时无法进入",x,y,w);
                notice=ui.Wrap("",x,y+78,w,110,18,Quiet);
                ActionButton("Retry","重试",x,y+215,w,60,ReturnToMenu,Amber,Night,20,Sign.Refresh,true,Badge.Retry);
                ActionButton("Logout","退出账号",x,y+290,w,54,()=>Show(ScreenKind.SignOut),Deck,Silver,18,Sign.Logout,badge:Badge.Exit);
                return;
            }

            bool signOut=view==ScreenKind.SignOut;
            void Close()
            {
                if(signOut)Show(cancelSignOut);
                else ReturnToMenu();
            }
            ActionButton("CancelProfile","",x+w-48,y,48,48,Close,Deck,Quiet,18,Sign.Close);
            Heading(signOut?Badge.Exit:Badge.Officer,signOut?"退出账号？":"账号管理",x,y,w-64);
            if(signOut)
            {
                ui.Wrap(localOnly?"退出会移除本机离线身份。下次需要联网登录。":
                    link.Room!=null?"对局仍会继续。重新登录后可以返回房间。":
                    link.Stored?"本机保存的登录记录将一并清除。":"下次进入游戏需要重新登录。",x,y+80,w,92,19,Silver);
                notice=Label("",x,y+168,w,48,16,Quiet);
                ActionButton("CancelLogout","取消",x,y+233,w*.44f,58,Close,Deck,White,18,Sign.Back);
                ActionButton("ConfirmLogout","退出账号",x+w*.44f+12,y+233,w*.56f-12,58,Logout,Amber,Night,18,Sign.Logout,true,Badge.Exit);
                return;
            }

            Insignia(Badge.Tags,Sign.Profile,x+5,y+64,38,Silver);
            Label(localOnly?"本机离线练习":Me.account,x+60,y+61,w-60,44,18,Silver);
            ui.Fill(x,y+119,w,1,Glint);
            Label("玩家昵称",x,y+137,w,39,17,Quiet);
            bool change=!localOnly&&link.Room==null;
            if(change)Field("Rename",rename,"新昵称",Sign.Enlist,x,y+184,w,16,s=>rename=s);
            else Label(Me.name,x,y+184,w,60,22,White,true);
            Label(change?"修改后会同步到电脑和手机":localOnly?"离线许可"+permitLabel:"离开房间后可编辑昵称",x,y+249,w,38,16,Quiet);
            notice=Label("",x,y+287,w,39,16,Quiet);
            float half=(w-12)*.5f;
            if(change)ActionButton("SaveName","保存昵称",x,y+336,half,58,SubmitAccount,Deck,White,18,Sign.Check,true,Badge.Identity);
            if(localOnly)ActionButton("RetryOnline","重新联网",x,y+336,half,58,Resume,Deck,Silver,18,Sign.Refresh,badge:Badge.Globe);
            bool pair=localOnly||change;
            ActionButton("CloseProfile","返回游戏",pair?x+half+12:x,y+336,pair?half:w,58,Close,Amber,Night,18,Sign.Play,true,Badge.Launch);
            ActionButton("Logout","退出账号",x,y+407,w,51,()=>Show(ScreenKind.SignOut),Clear,Silver,17,Sign.Logout,badge:Badge.Exit);
        }
    }
}
