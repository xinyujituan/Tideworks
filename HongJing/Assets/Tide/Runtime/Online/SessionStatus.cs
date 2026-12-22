using System;

namespace Tide.Client
{
    internal sealed partial class SessionLink
    {
        // A successful lobby read or a renewed ticket does not prove that the
        // client's view is current. Keep the last applied snapshot as the clock
        // until a new, validated baseline has actually reached the battlefield.
        double viewAt, manualAfter, rateAfter;
        bool awaitingFrame;
        string blockedMatch = "";
        public string VersionNotice { get; private set; } = "";
        public string ConnectionIssue { get; private set; } = "";
        public string Operation => waiting?.operation ?? (current != null && !current.automatic ? current.operation : "");
        public bool VersionRefused => blockedMatch != "" && blockedMatch == Room?.matchId;
        public bool WaitingForFrame => awaitingFrame && !string.IsNullOrEmpty(control);
        public int QuietSeconds => Frame == null ? 0 : (int)Math.Max(0, Math.Floor(Now - viewAt));
        bool FrameLate => Frame != null && Stage == "running" && Now - viewAt > 2.5;
        public int RetrySeconds => (int)Math.Ceiling(Math.Max(0, Math.Max(retryAt,
            Joinable && NeedsTicket ? nextEntry : 0) - Now));
        public bool Checking => current != null && current.automatic;
        public bool CanRefresh => !Busy && !RulesBlocked && HasToken && Now >= Math.Max(manualAfter, rateAfter);

        void ClearConnectionState()
        {
            viewAt = manualAfter = 0;
            awaitingFrame = false;
            ConnectionIssue = "";
            if (Room == null || !VersionRefused || Final || Room.phase == "waiting")
                blockedMatch = VersionNotice = "";
            if (!HasToken) rateAfter = 0;
        }

        void WrongVersion(string reason)
        {
            blockedMatch = Room?.matchId ?? "";
            VersionNotice = string.IsNullOrWhiteSpace(reason) ? "请使用开局时的客户端版本" : reason;
            AddressBlocked = true;
        }

        void ExplainRetry(string code)
        {
            switch (code)
            {
                case "RATE":
                    rateAfter = Now + 1.2;
                    ConnectionIssue = "请求较频繁，稍后自动重试";
                    break;
                case "LEASE": ConnectionIssue = "节点正在恢复与大厅的连接"; break;
                case "TICKET": case "CONTROL": ConnectionIssue = "正在确认本机的席位"; break;
                case "NODE": case "MATCH": ConnectionIssue = "正在查询原对局节点"; break;
                case "BUSY": ConnectionIssue = "节点响应较慢，正在重试"; break;
                case "FRAME": ConnectionIssue = "正在重新同步完整战场"; break;
                default: ConnectionIssue = "正在恢复与对局节点的连接"; break;
            }
        }

        void AppliedView()
        {
            if (awaitingFrame) Recoveries++;
            viewAt = Now;
            awaitingFrame = false;
            ConnectionIssue = "";
        }

        // Manual refresh is a read. Never replay a lobby mutation or interrupt
        // a healthy control connection just because the lobby was slow.
        public bool RefreshConnection()
        {
            if (!CanRefresh) return false;
            manualAfter = Now + 2;
            bool joining = current?.operation == "enter" || play != null && Now - lastSend < 2.5;
            if (!Outage && !joining && Joinable && (WaitingForControl || AddressBlocked || Recovering))
            {
                RetryNode();
                nextEntry = 0;
            }
            retryAt = nextRoom = nextIdentity = 0;
            recheck = Room != null;
            return true;
        }
    }
}
