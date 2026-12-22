using System;
using Starport;
using UnityEngine;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        Crossing platformPass;
        internal void CheckPlatformBack()
        {
            if(platformPass!=null&&link.IsCheck&&ScreenPage==Page.Lobby)NetworkBack();
        }
        bool returningToPlatform;
        void EnterFromPlatform()
        {
            Titles.WindowTitle();
            if(platformPass.Title!=Titles.Tide||string.IsNullOrEmpty(platformPass.Owner)||
                (!platformPass.Local&&(!link.SignedIn||link.Player.id!=platformPass.Owner)))
            {
                BackToPlatform("请重新登录");return;
            }
            if(!platformPass.Local&&link.Room!=null){NetLogin();return;}
            if(platformPass.Mode=="airRaid"){AirRaidStart();return;}
            if(platformPass.Mode=="district"){DistrictStart();return;}
            if(platformPass.Mode=="column"){ColumnStart();return;}
            if(platformPass.Mode=="harbor"){HarborStart();return;}
            if(platformPass.Mode=="skirmish"){LaunchCouncil(true);return;}
            if(!FirstCampaignVisit())Open(Page.Port);
            if(!string.IsNullOrEmpty(platformPass.Notice))Note(platformPass.Notice,true);
        }
        void PlatformBadge()
        {
            ui.Button("账号管理",W-212,29,178,53,()=>BackToPlatform(account:true),Fade(Ink,.94f),Text,Mark.Group,17,true);
            if(platformPass.Local)
            {
                ui.Fill(W-379,29,161,53,Fade(Ink,.948f));
                ui.Mid("离线练习",W-379,29,161,53,18,Amber,true);
                return;
            }
            if(link.Player!=null)
            {
                float width=221;
                ui.Fill(W-width-218,29,width,53,Fade(Ink,.91f));
                NetBadge(link.Player.id,W-width-206,37,36);
                NetName(link.Player.name,W-width-160,30,width-66,51,17,Text);
            }
        }
        internal void BackToPlatform(string reason="",bool account=false)
        {
            if(returningToPlatform||platformPass==null||Game!=null)return;
            platformPass.Notice=reason;
            platformPass.Mode=account?"account":"";
            var next=platformPass.Go(Titles.Lobby);
            if(next==null){Note("未能打开账号页面，请重试",true);return;}
            returningToPlatform=true;
            link.UnbindTitle();
            ui.MutedGesture=true;
            ui.Shade(.7f);
            ui.Mid(account?"正在打开账号管理":"正在返回登录",W*.5f-240,H*.5f-28,480,56,22,White,true);
        }
    }
}
