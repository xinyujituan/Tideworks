using System;
using Tide.Net;
using Tide.Sim;
using UnityEngine;

namespace Tide.Client
{
    // The lobby is the only authority for identity, rooms and node selection.
    // A node never sees the player's lobby credential. One small read can be in
    // flight while a user action waits. A dropped write is never replayed.
    // An explicitly refused exit can be confirmed against a fresh roster.
    internal sealed partial class SessionLink : IDisposable
    {
        sealed class Call
        {
            public string operation;
            public LobbyRequest body;
            public bool automatic,receipt;
            public Room exitRoom;
            public int exitAttempts;
        }

        public readonly bool IsCheck;
        SessionTransport lobby;
        Call current, waiting;
        string token = "";
        double nextLookup, nextRoom, nextIdentity, retryAt;
        int failures;
        bool recheck;
        bool cache;
        static double Now => Time.realtimeSinceStartupAsDouble;
        public string Origin { get; private set; }
        public bool SignedIn => Player != null && !string.IsNullOrEmpty(token);
        public bool HasToken => !string.IsNullOrEmpty(token);
        public bool Busy => waiting != null || current != null && !current.automatic;
        public bool Stored { get; private set; }
        // The platform startup UI can offer offline practice after a connection
        // failure, never after an HTTP rejection or an incompatible reply.
        internal bool NoPlatformResponse { get; private set; }
        internal bool CanPersist => SessionVault.CanPersist(IsCheck,Origin);
        public bool Browse;
        public string Search = "";
        public int MapFilter = -1;
        public Profile Player { get; private set; }
        public LobbyReply Policy { get; private set; } = new LobbyReply();
        public Room Room { get; private set; }
        public AllianceOffer[] Alliances { get; private set; }=Array.Empty<AllianceOffer>();
        public Room[] Available { get; private set; } = Array.Empty<Room>();
        public Friend[] Friends { get; private set; } = Array.Empty<Friend>();
        public Notice[] Notices { get; private set; } = Array.Empty<Notice>();
        public History[] History { get; private set; } = Array.Empty<History>();
        public bool Host => Room != null && Player != null && Room.host == Player.id;
        public bool Final => Room != null && (Room.phase == "finished" || Room.phase == "void");
        public bool RulesBlocked => Room != null && !Final && Room.phase != "waiting" &&
            (VersionRefused || !string.IsNullOrEmpty(Room.rules) && Room.rules != World.RulesVersion);
        public bool Joinable => Room != null && !RulesBlocked &&
            (Room.phase == "loading" || Room.phase == "countdown" || Room.phase == "running");
        public bool LobbyDelayed => failures > 0;
        public bool AddressBlocked { get; private set; }
        public event Action<string, LobbyReply, bool> Reply;
        public event Action<string, bool> Message;
        public event Action<Snapshot> Received;

        public SessionLink(bool check = false) { IsCheck = check; }

        public static bool ValidToken(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 44) return false;
            try { return Convert.FromBase64String(value).Length == 32 && value.IndexOfAny(new[] {'\r','\n','\t',' '}) < 0; }
            catch (FormatException) { return false; }
        }

        public bool Contact(string raw, bool restore, bool remember)
        {
            if (!SessionTransport.Origin(raw, IsCheck, out string url)) return false;
            if (url != Origin || !restore) Forget(false);
            Origin = url;
            cache = remember && CanPersist;
            if (restore && cache && !HasToken)
            {
                token = SessionVault.Read(url);
                Stored = HasToken;
            }
            return true;
        }

        public void Forget(bool clear)
        {
            if (clear && CanPersist && HasToken && Stored) SessionVault.Clear(Origin, token);
            lobby?.Dispose();
            lobby = null;
            current = waiting = null;
            token = "";
            Stored = cache = false;
            NoPlatformResponse = false;
            nextLookup = nextRoom = nextIdentity = retryAt = 0;
            AddressBlocked = recheck = Browse = false;
            failures = 0;
            Search = "";
            MapFilter = -1;
            Player = null;
            Policy = new LobbyReply();
            Room = null;
            Alliances=Array.Empty<AllianceOffer>();
            Friends = Array.Empty<Friend>();
            History = Array.Empty<History>();
            Notices = Array.Empty<Notice>();
            Available = Array.Empty<Room>();
            ResetMatch();
        }

        public bool Submit(string operation, LobbyRequest body = null)
        {
            if (string.IsNullOrEmpty(Origin) || Busy) return false;
            var call = new Call { operation = operation, body = body ?? new LobbyRequest() };
            if (operation == "leave" && Room != null && Room.id == call.body.room &&
                Room.revision == call.body.revision && (Room.phase == "waiting" || Final))
                call.exitRoom = Room;
            if (current == null) Start(call);
            else waiting = call;
            return true;
        }

        public void RefreshList()
        {
            nextLookup = 0;
        }

        public void RetryNode()
        {
            slowFirstViews = 0;
            AddressBlocked = false;
            Recover();
            retryAt = nextRoom = 0;
        }

        void Start(Call call)
        {
            string op = call.operation;
            bool auth = op != "register" && op != "login" && op != "appeal" && op != "info";
            current = call;
            call.body.version = Online.Version;
            call.body.rules = World.RulesVersion;
            bool large = op == "replay";
            lobby = new SessionTransport(Origin, Online.Api + op, call.body, auth ? token : "",
                large ? 64 * 1024 * 1024 : 2 * 1024 * 1024, large ? 30 : 7);
            call.body = null;
        }

        void Read(string op, LobbyRequest body = null)
        {
            Start(new Call { operation = op, body = body ?? new LobbyRequest(), automatic = true });
        }

        static LobbyReply Failure(string code, string text) => new LobbyReply { code=code, error=text };
        static bool HasRoom(string op)
        {
            switch (op)
            {
                case "library": case "launch": case "register": case "login": case "room": case "me": case "list": case "create": case "join":
                case "quick": case "config": case "slot": case "kick": case "ready": case "start": case "cancel":
                case "nation": case "ally": case "allyAccept": case "allyDecline": case "allyWithdraw": case "allyLeave":
                case "leave": case "enter": case "rematch": return true;
                default: return false;
            }
        }

        bool SameExitSeat(Room before, Room after)
        {
            if (before == null || after == null || Player == null ||
                before.id != after.id || before.matchId != after.matchId || before.phase != after.phase ||
                before.rules != after.rules || string.IsNullOrEmpty(after.revision) ||
                before.slots == null || after.slots == null) return false;
            foreach (var mine in before.slots)
            {
                if (mine == null || mine.ai != 0 || mine.id != Player.id) continue;
                return (uint)mine.slot < (uint)after.slots.Length && after.slots[mine.slot]?.id == Player.id &&
                    after.slots[mine.slot].ai == 0;
            }
            return false;
        }

        void ProcessLobby()
        {
            if (lobby == null || !lobby.Complete()) return;
            var call = current;
            string op = call.operation;
            long status = lobby.Status;
            var reply = lobby.Read<LobbyReply>();
            NoPlatformResponse = lobby.ConnectionUnavailable;
            lobby.Dispose();
            lobby = null;
            current = null;
            if (reply == null || status != 200 && reply.ok || !reply.ok && string.IsNullOrEmpty(reply.code))
            {
                reply = status == 429 ? Failure("RATE", "操作太快，请稍后重试") :
                    Failure("TEMP", "大厅暂时无法连接，请检查地址与网络");
            }
            if (call.receipt && reply.code!="SESSION" && reply.code!="BANNED")
            {
                ReceiveReceipt(reply);
                return;
            }
            // Another player leaving in the same tick advances the roster.
            // Only STALE is proof the server *declined* the original write.
            // Do not retry a timeout, a roster edit or a change of match.
            if (op == "leave" && !reply.ok && reply.code == "STALE" && call.exitRoom != null &&
                call.exitAttempts < 2 && waiting == null && SameExitSeat(call.exitRoom, Room))
            {
                Start(new Call {operation="room",body=new LobbyRequest(),exitRoom=call.exitRoom,
                    exitAttempts=call.exitAttempts+1});
                return;
            }
            if (op == "room" && call.exitRoom != null)
            {
                if (reply.ok && SameExitSeat(call.exitRoom,reply.room) && waiting == null)
                {
                    Start(new Call {operation="leave",exitRoom=call.exitRoom,exitAttempts=call.exitAttempts,
                        body=new LobbyRequest{room=reply.room.id,revision=reply.room.revision}});
                    return;
                }
                if (!reply.ok || string.IsNullOrEmpty(reply.room?.id)) op = "leave";
            }
            if (reply.ok && (op == "register" || op == "login"))
            {
                if (!ValidToken(reply.token) || string.IsNullOrEmpty(reply.me?.id))
                    reply = Failure("TEMP", "未能确认登录状态，请重试");
                else
                {
                    token = reply.token;
                    reply.token = "";
                    Stored = cache && SessionVault.Write(Origin, token);
                }
            }
            if (!reply.ok)
            {
                if (op == "enter")
                {
                    nextEntry = Now + 1.3;
                    if (reply.code == "VERSION") WrongVersion(reply.error);
                    else ExplainRetry(reply.code);
                }
                if (reply.code == "SESSION") Forget(true);
                else if (reply.code == "TEMP" || reply.code == "RATE" || reply.code == "BUSY")
                {
                    failures++;
                    retryAt = Now + Math.Min(6, .55 * (1 << Math.Min(4, failures)));
                    if (reply.code == "RATE") rateAfter = retryAt;
                    if (Room != null) recheck = true;
                    if (HasToken) nextIdentity = 0;
                }
                else if (reply.code == "IN_ROOM" || reply.code == "PHASE" || reply.code == "ROOM" ||
                         reply.code == "STALE" || reply.code == "ALLY_EXPIRED" || reply.code == "SLOT" || reply.code == "HOST" || reply.code == "NODE" || reply.code == "OCCUPIED" ||
                         reply.code == "READY" || reply.code == "LINEUP" || reply.code == "RUNNING" || reply.code == "QUICK")
                {
                    nextRoom = nextIdentity = 0;
                    recheck = true;
                }
                if (reply.code == "FULL") nextLookup = 0;
                Reply?.Invoke(op, reply, call.automatic);
                return;
            }

            failures = 0;
            retryAt = 0;
            if (op == "logout") Forget(true);
            else
            {
                if (!string.IsNullOrEmpty(reply.me?.id)) Player = reply.me;
                if (reply.maps != null && reply.maps.Length > 0)
                {
                    Policy = new LobbyReply { serverVersion=reply.serverVersion, rules=reply.rules, minVersion=reply.minVersion,
                        announcement=reply.announcement, maps=reply.maps, maxAi=reply.maxAi, maxSeats=reply.maxSeats,
                        defaultCredits=reply.defaultCredits, message=reply.message };
                }
                if (HasRoom(op))
                {
                    recheck = false;
                    Room = string.IsNullOrEmpty(reply.room?.id) ? null : reply.room;
                    if (Room != null && Room.slots == null) Room.slots = Array.Empty<Slot>();
                    Alliances=Room?.freeAlliance==true && Room.phase=="waiting" && reply.alliances!=null ?
                        reply.alliances:Array.Empty<AllianceOffer>();
                    if (Room == null || RulesBlocked || Room.phase == "waiting" || Room.phase == "queued" ||
                        Room.phase == "reserved" || Room.phase == "void" || Room.matchId != MatchId && MatchId != "")
                    {
                        if (MatchId != "") ResetMatch();
                        AddressBlocked = false;
                    }
                    nextRoom = Now + (Room != null && Room.phase == "waiting" ? 1.1 : .8);
                }
                if (op == "enter" && RulesBlocked)
                {
                    reply.ticket = "";
                    reply = Failure("VERSION", "请使用原版本客户端完成旧对局");
                }
                else if (op == "enter" && !Enter(reply))
                {
                    AddressBlocked = true;
                    reply = Failure("NODE", "对局地址或席位不符合要求，请核对服务配置");
                }
                if (op == "me")
                {
                    nextIdentity = Now + (Stage == "running" ? 7.0 : 3.5);
                    Friends = reply.friends ?? Array.Empty<Friend>();
                    Notices = reply.notices ?? Array.Empty<Notice>();
                }
                if (op == "read") Notices = reply.notices ?? Array.Empty<Notice>();
                if (op == "friend" || op == "unfriend") Friends = reply.friends ?? Array.Empty<Friend>();
                if (op == "list")
                {
                    Available = reply.rooms ?? Array.Empty<Room>();
                    nextLookup = Now + 4;
                }
                if (op == "history") History = reply.history ?? Array.Empty<History>();
                if (op == "leave" || op == "register" || op == "login") nextLookup = nextIdentity = 0;
            }
            Reply?.Invoke(op, reply, call.automatic);
        }

        // The platform and non-rendering consumers have no input phase.
        public void Pump(bool visible)=>PumpFrame(visible,false);
        bool inputWindow,readDue,firstControl;
        internal void PumpFrame(bool visible,bool receiveInput)
        {
            inputWindow=false;
            if (Outage) return;
            firstControl=!Presented||WaitingForControl;
            ProcessLobby();
            ProcessPlay();
            if (current == null && waiting != null)
            {
                var next = waiting;
                waiting = null;
                Start(next);
            }
            if (!visible || !HasToken) return;
            if (ReadMissingResult()) return;
            // Never hold a write, recovery, full refresh or handshake. Only
            // a healthy idle poll can race an order on this same frame.
            inputWindow=receiveInput&&play==null&&pending.Count==0&&Presented&&Stage=="running"&&
                !WaitingForControl&&!Final&&!AddressBlocked&&faults==0&&!forceFull&&ticket=="";
            readDue=Now>=nextPlay;
            if(!inputWindow)SendPlay();
            if (current != null || Now < retryAt) return;
            if (recheck || Player == null)
            {
                Read(Room == null ? "me" : "room");
                return;
            }
            if (Joinable && !AddressBlocked && !FirstViewPaused && NeedsTicket && Now >= nextEntry)
            {
                Read("enter", new LobbyRequest { room=Room.id });
                return;
            }
            if (Now >= nextIdentity) { Read("me"); return; }
            if (Room != null && Now >= nextRoom && (Stage != "running" || NeedsTicket || Final))
            {
                Read("room");
                return;
            }
            if (Room == null && Browse && Now >= nextLookup)
                Read("list", new LobbyRequest { query=Search, map=MapFilter });
        }

        internal void FlushInput(bool endOfInput)
        {
            if(!inputWindow)return;
            // Input.Poll can issue multi-unit batches. Send them before scene
            // work. On the first controllable frame let UI / coroutine input
            // run too, before opening an empty poll. No extra Update is needed.
            if(!endOfInput&&pending.Count==0&&(firstControl||!readDue))return;
            inputWindow=false;
            if((readDue||pending.Count!=0)&&HasToken&&!Outage&&Presented&&Stage=="running"&&
               !ReadingResult&&ticket=="")SendPlay();
        }

        public void Dispose()
        {
            Forget(false);
            Reply = null;
            Received = null;
            Displayed = null;
            LocalProgress=null;
            Message = null;
        }
    }
}
