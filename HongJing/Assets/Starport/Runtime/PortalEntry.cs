using Tide.Client;
using TMPro;
using UnityEngine;
using static Tide.Client.Palette;

namespace Starport
{
    public sealed partial class StarportApp
    {
        void AccountScreen()
        {
            Backdrop();
            float x=FormX,width=FormWidth,top=(H-630)*.5f;
            Brand(x,top);
            const float inset=34;
            if(!Application.isMobilePlatform)
                ActionButton("Exit","",W-inset-48,inset,48,48,Quit,Fade(Night,.76f),Silver,20,Sign.Close);
            bool settings=view==ScreenKind.Endpoint,login=view==ScreenKind.Login,register=view==ScreenKind.Register;
            float tabs=top+157;
            if(login||register)
            {
                float half=width*.5f;
                ActionButton("AuthBack","账号登录",x,tabs,half,54,
                    ()=>{if(!login)Show(ScreenKind.Login);},login?Steel:Fade(Ink,.85f),login?White:Quiet,19,Sign.Profile,true,Badge.Officer);
                ActionButton("Register","注册账号",x+half,tabs,half,54,
                    ()=>{if(!register)Show(ScreenKind.Register);},register?Steel:Fade(Ink,.85f),register?White:Quiet,19,Sign.Enlist,true,Badge.Identity);
                ui.Fill(x+(register?half:0),tabs+51,half,3,Amber);
            }
            else
            {
                Heading(settings?Badge.Dish:Badge.Radio,settings?"连接设置":"账号申诉",x,tabs+3,width-148);
                Small("AuthBack","返回登录",x+width-135,tabs+3,135,()=>Show(ScreenKind.Login),Sign.Back);
            }

            float y=top+233;
            if(settings)
            {
                Label("服务器地址",x,y,width,36,17,Quiet);
                Field("Endpoint",editUrl,"HTTPS 根地址",Sign.Connection,x,y+44,width,240,v=>editUrl=v);
                Small("UseDefault","恢复默认地址",x-7,y+115,161,()=>{
                    editUrl=ClientOptions.DefaultLobby;Refresh();
                },Sign.Refresh,Badge.Retry);
                notice=Label("",x,y+169,width,44,16,Quiet);
                ActionButton("SaveEndpoint","保存地址",x,y+224,width,60,SubmitAccount,Amber,Night,20,Sign.Check,true,Badge.Link);
                return;
            }
            Field("Account",account,register?"账号   3 至 32 位英文、数字或下划线":"账号",Sign.Profile,
                x,y,width,32,s=>account=s);
            if(register)Field("Nickname",nickname,"昵称   最多 16 个字符",Sign.Enlist,x,y+76,width,16,s=>nickname=s);
            Field("Password",password,register?"密码   至少 8 位":"密码",Sign.Lock,x,y+(register?152:76),width,128,s=>password=s,true);
            if(view==ScreenKind.Appeal)
                Field("Appeal",appeal,"请简述需要申诉的问题",Sign.Connection,x,y+152,width,160,s=>appeal=s);

            y+=login?143:219;
            if(link.CanPersist&&view!=ScreenKind.Appeal)
            {
                ActionButton("KeepSession","",x-6,y+4,187,47,()=>{
                    remember=!remember;Refresh();
                },Clear,Quiet);
                float at=y+14;
                Shell(x,at,26,26,3,remember?Amber:Quiet);
                if(remember)Icon(Sign.Check,x+1,at+1,24,Night);
                else Shell(x+2,at+2,22,22,2,Night);
                Label("保留登录状态",x+37,y+3,144,48,16,Silver);
            }
            else if(view!=ScreenKind.Appeal)
                Label("仅在本次使用期间保持登录",x,y+3,width-110,48,15,Quiet);
            if(login)ActionButton("AppealLink","账号申诉",x+width-129,y+3,129,48,
                ()=>Show(ScreenKind.Appeal),Clear,Silver,16,Sign.Lock,badge:Badge.Shield);
            else if(register)Label("电脑和手机通用",x+width-135,y+3,135,48,16,Quiet);
            else Label("申诉前需要核实账号和密码",x,y+3,width,48,16,Quiet);
            notice=Label("",x,y+52,width,39,16,Quiet);
            ActionButton("Submit",login?"登录游戏":register?"注册并登录":"提交申诉",x,y+96,width,62,
                SubmitAccount,Amber,Night,22,login?Sign.Play:Sign.Arrow,true,
                login?Badge.Launch:register?Badge.Squad:Badge.Radio);
            if(login&&stored)
                ActionButton("Resume","继续上次登录",x,y+172,width,56,Resume,Deck,Silver,18,Sign.Refresh,badge:Badge.Resume);
            ActionButton("Connection","连接设置",x,H-72,150,48,
                ()=>{editUrl=url;Show(ScreenKind.Endpoint);},Fade(Deck,.90f),Silver,16,Sign.Connection,badge:Badge.Dish);
            var version=Label("v"+Application.version,x+width-138,H-72,138,48,15,Quiet);
            version.alignment=TextAlignmentOptions.MidlineRight;
        }
    }
}
