using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        RectTransform netReconnect, netRecoveryBar, netPausePanel;
        TextMeshProUGUI netRecoveryState, netRecoverySeat, netRecoveryOrders, netSettlement;
        Button netRecoveryRetry, netSettleRetry, netLoadRetry;
        double netFreshUntil, netRefreshAt, netSettlingAt;
        string netSettlingMatch = "";
        bool netTransient;

        static string NetWorkLabel(string op)
        {
            switch (op)
            {
                case "login": case "register": return "正在验证账号…";
                case "me": return "正在恢复登录…";
                case "leave": return "正在离开房间…";
                case "create": return "正在创建房间…";
                case "quick": return "正在查找对手…";
                case "join": return "正在加入房间…";
                case "start": return "正在申请对局服务器…";
                case "cancel": return "正在取消开局…";
                case "ready": return "正在更新准备状态…";
                case "replay": return "正在下载回放…";
                case "history": return "正在查询战绩…";
                case "list": return "正在查找房间…";
                default: return "正在提交…";
            }
        }

        static void NetFit(TextMeshProUGUI label, float minimum)
        {
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = minimum;
            label.enableAutoSizing = true;
        }

        string NetRetryTime()
        {
            int seconds = link.RetrySeconds;
            if (link.Checking) return "正在重试";
            return seconds > 0 ? seconds + " 秒后重试" : "正在重试";
        }

        void NetUpdateNotice()
        {
            bool delayed = link.LobbyDelayed && ScreenPage != Page.Login && !link.RulesBlocked;
            if (netTransient && !delayed && !link.Busy && !link.AddressBlocked)
            {
                netTransient = netDanger = false;
                netStatus = "";
            }
            if (!netDanger && Time.realtimeSinceStartupAsDouble > netFreshUntil) netStatus = "";
            netStatusText.text = link.Busy ? NetWorkLabel(link.Operation) :
                delayed ? "大厅暂时中断    ·    " + NetRetryTime() : netStatus;
            netStatusText.color = link.Busy ? Mint : netDanger || delayed ? Danger : Mint;
        }

        void NetRefreshNow()
        {
            if (!link.RefreshConnection()) return;
            netRefreshAt = Time.realtimeSinceStartupAsDouble;
            if (NetScreen)
            {
                NetNotice("正在核对房间状态…");
                netFreshUntil = netRefreshAt + 1;
            }
            NetRetryButton(netRecoveryRetry);
            NetRetryButton(netSettleRetry);
            NetRetryButton(netLoadRetry);
        }

        void NetRetryButton(Button control)
        {
            if (control && control.gameObject.activeInHierarchy)
                control.interactable = link.CanRefresh;
        }

        void NetStepAway()
        {
            if (Game == null || !Game.Network || Game.Over || link.Final) return;
            string match = link.MatchId;
            string expiry = link.Room?.takeover == true
                ? "掉线满 120 秒由电脑暂管，对局结束前可用原账号重进。"
                : "掉线满 120 秒将自动投降，请在时限内用原账号重进。";
            NetAsk(Game.WatchingTeam ? "暂回主菜单？比赛仍会继续，结束后可到个人战绩查看结果。" :
                "暂离后对局继续。"+expiry+"确认暂离？", ()=>
            {
                if (Game != null && Game.Network && !Game.Over && !link.Final && link.MatchId == match)
                    NetCloseToPort();
            });
        }

        void NetPauseControl()
        {
            if (netPausePanel == ui.Base || Game.Over || link.Final) return;
            netPausePanel = ui.Base;
            // Match the free bottom row of the live game's 526 × 505 menu.
            ui.Button(Game.WatchingTeam?"暂回主菜单":"暂离对局", (W-462)/2, (H-505)/2+420, 462, 53, NetStepAway, Deck, Palette.Text, Mark.Exit);
        }

        void NetRecoveryControls()
        {
            float left = W - (Desktop ? 14 : 18) - 344;
            netReconnect = ui.Area("Reconnect", left, Desktop ? 94 : 108, 344, 174);
            var prior = ui.In(netReconnect);
            ui.Panel(0,0,344,174,Fade(Navy,.98f));
            ui.Fill(0,0,4,174,Amber);
            ui.Icon(Mark.Network,17,16,22,Amber);
            netRecoveryState = ui.Label("",50,8,282,39,18,Palette.Text,TextAlignmentOptions.MidlineLeft,true);
            netRecoverySeat = ui.Label("",18,44,310,30,16,Amber);
            netRecoveryOrders = ui.Label("",18,75,310,29,15,Muted);
            NetFit(netRecoveryState,15);
            NetFit(netRecoverySeat,14);
            NetFit(netRecoveryOrders,13);
            ui.Fill(18,106,308,3,Steel);
            netRecoveryBar = ui.Fill(18,106,308,3,Amber).rectTransform;
            netRecoveryRetry = ui.Button("立即重试",18,118,150,45,NetRefreshNow,Steel,Mint,Mark.Loop,16,true);
            ui.Button(Game.WatchingTeam?"暂回主菜单":"暂离对局",176,118,150,45,NetStepAway,Deck,Palette.Text,Mark.Exit,16);
            ui.In(prior);
        }

        void NetRecoveryView(bool waiting)
        {
            if (netLastRecovery != waiting)
            {
                // A pointer that went down before the message appeared must not
                // become an order when the fresh authoritative frame arrives.
                input?.DisableUntilRelease();
                if (!waiting && !Game.Over && !link.Final && (!toast || !toast.gameObject.activeSelf))
                    Note(Game.WatchingTeam ? "已接回原对局，继续观看本队视野" :
                        link.Pending == 0 ? "已恢复原对局，可以继续指挥" : "已恢复原对局，正在核对未确认指令");
                netLastRecovery = waiting;
            }
            if (!waiting)
            {
                if (netReconnect && netReconnect.gameObject.activeSelf) netReconnect.gameObject.SetActive(false);
                return;
            }
            if (!netReconnect || netReconnect.parent != ui.Base) NetRecoveryControls();
            if (!netReconnect.gameObject.activeSelf) netReconnect.gameObject.SetActive(true);
            if(link.ReadingResult)
            {
                netRecoveryState.text="对局已结束，正在同步战报";
                netRecoverySeat.text="服务器已确认本局结果";
                netRecoverySeat.color=Mint;
                netRecoveryOrders.text="无需重新入座，也可稍后查看个人战绩";
                netRecoveryBar.sizeDelta=new Vector2(0,3);
                NetRetryButton(netRecoveryRetry);
                return;
            }
            int left = Math.Max(0, 120 - link.QuietSeconds);
            netRecoveryState.text = link.AddressBlocked ? "请核对节点连接配置" :
                link.LobbyDelayed ? "大厅暂时中断  ·  " + NetRetryTime() :
                link.WaitingForFrame ? "正在同步完整战场" :
                string.IsNullOrEmpty(link.ConnectionIssue) ? "正在接回原对局" : link.ConnectionIssue;
            netRecoverySeat.text = Game.WatchingTeam ? "席位已出局，正在恢复队伍视野" :
                left == 0 ? "已过默认保留期，正在核对席位" :
                "约 " + left + " 秒后" + (link.Room?.takeover == true ? "由电脑暂管" : "按房规自动投降");
            netRecoverySeat.color = !Game.WatchingTeam && left <= 20 ? Danger : Amber;
            netRecoveryOrders.text = Game.WatchingTeam ? "比赛仍在继续，结束后按队伍结算" :
                link.Pending == 0 ? "暂时不能下令，仍可移动镜头" :
                "有 " + link.Pending + " 条指令待确认，请勿重复下令";
            netRecoveryBar.sizeDelta = new Vector2(Game.WatchingTeam ? 0 : 308*left/120f,3);
            NetRetryButton(netRecoveryRetry);
        }

        void NetSettlePanel(float x,float y)
        {
            if (netSettlingMatch != link.MatchId)
            {
                netSettlingAt = Time.realtimeSinceStartupAsDouble;
                netSettlingMatch = link.MatchId;
            }
            netSettlement = ui.Label("",x,y,432,58,18,Mint);
            NetFit(netSettlement,15);
            netSettleRetry = ui.Button("刷新结果",x+445,y,190,58,NetRefreshNow,Deck,Palette.Text,Mark.Loop,17);
            ui.Button("暂回主菜单",x+660,y,265,58,NetCloseToPort,Deck,Palette.Text,Mark.Home);
            NetSettleStatus();
        }

        void NetSettleStatus()
        {
            if (!netSettlement || link.Final || netSettlement.transform.parent != ui.Base) return;
            int seconds = (int)(Time.realtimeSinceStartupAsDouble-netSettlingAt);
            netSettlement.text = link.LobbyDelayed ? "大厅暂时中断  ·  " + NetRetryTime() :
                Time.realtimeSinceStartupAsDouble < netRefreshAt+2 ? "正在查询结算结果…" :
                seconds >= 10 ? "已等 " + seconds + " 秒，可稍后到个人战绩查询" :
                "正在确认服务器结算  ·  " + seconds + " 秒";
            netSettlement.color = link.LobbyDelayed || seconds >= 10 ? Amber : Mint;
            NetRetryButton(netSettleRetry);
        }
    }
}
