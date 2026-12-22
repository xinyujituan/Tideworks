using System;
using System.Collections.Generic;
using Tide.Net;
using Tide.Sim;
using UnityEngine;

namespace Tide.Client
{
    internal sealed partial class SessionLink
    {
        readonly List<Cmd> pending = new List<Cmd>(32);
        SessionTransport play;
        internal readonly SeatFrames Views = new SeatFrames();
        internal ExchangeTrace Trace;
        internal Func<Snapshot> Displayed;
        internal Func<string,int,int> LocalProgress;
        string endpoint = "", control = "", ticket = "";
        double nextEntry, nextPlay, lastGood, stalledUntil, countdownEnd, lastSend;
        bool forceFull, handshake, polling;
        internal int SupersededReads {get;private set;}
        int faults, lastRefusal, sequence, latestEvent;
        int seat = -1;
        public string MatchId { get; private set; } = "";
        public string Stage { get; private set; } = "";
        public Snapshot Frame { get; private set; }
        // The transport can have a baseline before the local map is ready.
        // Keep physical controls disabled until a fresh seat view is displayed.
        internal bool Presented {get;private set;}
        internal int HeldFrames {get;private set;}
        int slowFirstViews;
        BattleCadence cadence;
        readonly SendWindow packets=new SendWindow(28),orders=new SendWindow(32);
        static bool Cellular
        {
            get
            {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
                return Application.internetReachability==NetworkReachability.ReachableViaCarrierDataNetwork;
#else
                return false;
#endif
            }
        }
        internal bool FirstViewPaused=>slowFirstViews>=3&&!Presented;
        int BoardProgress=>Presented?100:LocalProgress?.Invoke(MatchId,Room.map)??0;
        public int[] Progress { get; private set; } = Array.Empty<int>();
        public int Milliseconds { get; private set; }
        public int Ack { get; private set; }
        public int Pending => pending.Count;
        internal IReadOnlyList<Cmd> Outstanding => pending;
        public int EventAck => latestEvent;
        public int Seconds => Math.Max(0, (int)Math.Ceiling(countdownEnd - Now));
        public bool Outage => Now < stalledUntil;
        public bool Recovering => Outage || awaitingFrame || FrameLate || faults > 0 || MatchId != "" && Stage != "finished" &&
            (NeedsTicket || Now - lastGood > 2.5);
        // A short retry still owns the seat. Only indicate a reconnect while
        // waiting for a control lease or after the command timeout.
        public bool WaitingForControl => ReadingResult || Outage || Stage == "running" &&
            (awaitingFrame || FrameLate || string.IsNullOrEmpty(control) || Now - lastGood > 2.5);
        bool NeedsTicket => string.IsNullOrEmpty(control) && string.IsNullOrEmpty(ticket) && play == null && Stage != "finished";

        public int Requests, FullFrames, DeltaFrames, Recoveries, Discarded, Dropped, Rejected, Submitted, Repeats;
        public long SentBytes, ReceivedBytes;
        int highestSent;
        public event Action<int> OrderRefused;

#if !TIDE_PUBLIC
        public int CheckBuildAttempts, CheckBuildSequence, CheckBuildLost, CheckBuildRepeated;
        int probeBuildSeq, lostBuildSeq;
        public bool WeakCheck;
        readonly System.Random jitter = new System.Random(202612);
        public readonly List<int> Latencies = new List<int>();

        // Sole QA fault source, enabled only by a verified loopback Test instance.
        public void InterruptCheck(double seconds)
        {
            // A fixed second outage covers the real 120-second takeover window.
            // All callers still require an active isolated QA match.
            if (!IsCheck || Stage != "running" || Busy || seconds < 1 ||
                (seconds > 60 && seconds != 130))
                throw new InvalidOperationException("验收中断条件未满足");
            lobby?.Dispose();
            lobby = null;
            current = null;
            stalledUntil = Now + seconds;
            Recover();
        }
#endif

        void ResetMatch()
        {
            ResetReceipt();
            Trace?.StartRound();
            play?.Dispose();
            play = null;
            MatchId = Stage = "";
            endpoint = control = ticket = "";
            pending.Clear();
            packets.Reset();orders.Reset();
            Frame = null;
            Presented=false;HeldFrames=0;slowFirstViews=0;cadence=default;
            Views.Release();
            Progress = Array.Empty<int>();
            latestEvent = sequence = Ack = highestSent = lastRefusal = 0;
            seat = -1;
            faults = 0;
            forceFull = true;
            handshake = false;
            nextPlay = nextEntry = lastSend = lastGood = stalledUntil = countdownEnd = 0;
            ClearConnectionState();
        }

        void Recover()
        {
            play?.Dispose();
            play = null;
            control = ticket = "";
            forceFull = true;
            awaitingFrame = Frame != null && !Frame.ended;
            recheck = true;
            nextRoom = 0;
            nextEntry = Now + Math.Min(4, .2 * (1 << Math.Min(4, faults)));
        }

        bool Enter(LobbyReply r)
        {
            if (!Joinable || string.IsNullOrEmpty(r.ticket) || string.IsNullOrEmpty(Room.matchId) ||
                r.seat < 0 || r.seat >= 8 || Player == null ||
                !Array.Exists(Room.slots, s => s.id == Player.id && s.seat == r.seat && s.ai == 0) ||
                !SessionTransport.Origin(r.node, IsCheck, out string url)) return false;
            var host = new Uri(Origin);
            var node = new Uri(url);
            if (!host.IsLoopback && node.IsLoopback || host.Scheme == "https" && node.Scheme != "https") return false;
            if (MatchId != Room.matchId || seat != r.seat) ResetMatch();
            if (endpoint != "" && url != endpoint) return false;
            endpoint = url;
            MatchId = Room.matchId;
            seat = r.seat;
            BindReceiptSeat();
            ticket = r.ticket;
            r.ticket = "";
            control = "";
            forceFull = true;
            lastGood = Now;
            nextPlay = 0;
            return true;
        }

        public string Dispatch(Cmd command)
        {
            if (command == null || !Presented || Frame == null || Stage != "running" || Frame.ended || Final)
                return "等待服务器确认对局";
            if (WaitingForControl) return "正在恢复连接，暂时不能下令";
            if (pending.Count >= 64) return "同步中的指令较多，请稍后继续";
            if (command.ids != null && command.ids.Length > 2048) return "请分批选择单位";
            command.seq = ++sequence;
            Trace?.Queued(command.seq);
            command.tick = Frame.tick;
            pending.Add(new Cmd { seq=command.seq, tick=command.tick, op=command.op,
                kind=command.kind, target=command.target, index=command.index,
                append=command.append, x=command.x, z=command.z,
                ids=command.ids == null ? Array.Empty<int>() : (int[])command.ids.Clone() });
            Submitted++;
            if(faults==0&&orders.Available(Now)>0)nextPlay=0;
            return "";
        }

        void SendPlay()
        {
            if (Final || play != null || string.IsNullOrEmpty(MatchId) || Stage == "finished" ||
                NeedsTicket || Now < nextPlay || AddressBlocked || Room == null || Room.matchId != MatchId) return;
            double now=Now;
            if(packets.Available(now)==0)return;
            handshake = ticket != "";
            int count = Presented && !handshake && !awaitingFrame && Stage == "running"
                ? Math.Min(16, Math.Min(orders.Available(now),pending.Count)) : 0;
            polling = count==0 && !handshake && !awaitingFrame && Presented && Stage=="running";
            var commands = count > 0 ? new Cmd[count] : Array.Empty<Cmd>();
#if !TIDE_PUBLIC
            probeBuildSeq = 0;
#endif
            if (count > 0)
            {
                pending.CopyTo(0, commands, 0, count);
#if !TIDE_PUBLIC
                if (IsCheck) foreach (var c in commands)
                {
                    if (c.op != Op.Build) continue;
                    probeBuildSeq = c.seq;
                    CheckBuildAttempts++;
                    CheckBuildSequence = c.seq;
                    if (c.seq == lostBuildSeq) CheckBuildRepeated++;
                }
#endif
                if (commands[0].seq <= highestSent) Repeats++;
                highestSent = Math.Max(highestSent, commands[count - 1].seq);
            }
            int loaded=BoardProgress;
            if(loaded==100&&Frame!=null&&!Presented)forceFull=true;
            var body = new PlayRequest { matchId=MatchId, ticket=ticket, control=control, progress=loaded,
                commands=commands, ack=forceFull || Frame == null || handshake ? -1 : Frame.tick, eventAck=latestEvent };
            lastSend = Now;
            packets.Commit(lastSend,1);
            Requests++;
#if TIDE_PUBLIC
            const int requestedRtt=0;
            const bool lose=false;
#else
            bool weak = IsCheck && WeakCheck;
            // Application-level conditioning. A discarded response has still been
            // processed on the node. This exercises command idempotence and deltas.
            int requestedRtt = weak ? 150 + jitter.Next(-30,31) : 0;
            bool lose = weak && Requests % 50 == 0;
#endif
            var sample=Trace?.Open(Requests,body.ack,commands,requestedRtt,lose);
            play = new SessionTransport(endpoint, Online.Play, body, "", 3 * 1024 * 1024, 5, requestedRtt, lose,sample);
            ticket = "";
        }

        void ProcessPlay()
        {
            if(play==null)return;
            if(!play.Complete())
            {
                // A delayed read can otherwise consume the entire command
                // lifetime. Never drop a write or rotate a control lease here.
                if(polling&&pending.Count>0&&Now-lastSend>=.55&&orders.Available(Now)>0)
                {
                    var interrupted=play.Trace;
                    if(interrupted!=null)
                    {
                        interrupted.Poll();
                        interrupted.Response(0,0,0,null);
                        Trace.Parsed(interrupted,null);
                    }
                    play.Dispose();play=null;
                    polling=false;SupersededReads++;
                    forceFull=true;nextPlay=0;
                }
                return;
            }
            var sample=play.Trace;
            var p = play.Read<PlayReply>();
            if(sample!=null)Trace.Parsed(sample,p);
            Milliseconds = play.Milliseconds;
            SentBytes += play.Uploaded;
            long received=play.Downloaded;
            ReceivedBytes += received;
#if !TIDE_PUBLIC
            if (IsCheck && !play.Dropped && play.Status == 200) Latencies.Add(Milliseconds);
            if (play.Dropped)
            {
                Dropped++;
                if (IsCheck && probeBuildSeq != 0)
                {
                    CheckBuildLost++;
                    lostBuildSeq = probeBuildSeq;
                }
            }
#endif
            if (play.Status != 200 && p != null && p.ok) p = null;
            play.Dispose();
            play = null;

            // On resume a suspended app can deliver a completed, stale HTTP
            // response. Re-read the current seat and its acknowledgement in a
            // fresh handshake rather than reopening input on that old view.
            // The first reply after a process replacement has no Frame yet.
            // Never apply its stale lease, command receipt, events or view.
            // A missing reply after the control timeout also counts. An
            // immediate packet loss still follows the normal retry path.
            // Allow two automatic re-signs, then keep polling the room but
            // wait for an explicit reconnect instead of looping on slow RTT.
            if (!Presented && (p != null && p.ok && p.phase == "running" && Now - lastSend > 5 ||
                p == null && Room?.phase == "running" && Now - lastSend >= 2.5))
            {
                slowFirstViews++;
                ExplainRetry("FRAME");
                Recover();
                nextEntry = Now + (slowFirstViews == 1 ? .5 : 1);
                return;
            }
            if (p != null && p.ok && Frame != null && !Frame.ended && Now - lastSend > 5)
            {
                ExplainRetry("FRAME");
                Recover();
                return;
            }
            if (p == null || !p.ok || p.seat != seat || handshake && !ValidToken(p.control))
            {
                string code = p?.code ?? "";
                faults++;
                if (code == "VERSION")
                {
                    Recover();
                    WrongVersion(p.error);
                    Reply?.Invoke("enter", Failure("VERSION", VersionNotice), true);
                    return;
                }
                ExplainRetry(code);
                if (handshake || code == "TICKET" || code == "CONTROL" || code == "MATCH" ||
                    code == "LEASE" || faults >= 3 || Now - lastGood > 3.5)
                {
                    Recover();
                    return;
                }
                nextPlay = Now + (code == "RATE" ? 1.2 : faults * .14);
                return;
            }

            if (handshake) control = p.control;
            faults = 0;
            lastGood = Now;
            // Consume only acknowledged commands. A lost response does not consume a sequence.
            if (p.seq < Ack)
            {
                Recover();
                return;
            }
            Ack = p.seq;
            sequence = Math.Max(sequence, Ack);
            int done = 0;
            while (done < pending.Count && pending[done].seq <= Ack) done++;
            if (done!=0)
            {
                orders.Commit(Now,done);
                pending.RemoveRange(0,done);
            }
            if (p.refusals != null) foreach (var refusal in p.refusals)
            {
                if (refusal == null || refusal.seq <= lastRefusal || refusal.seq > Ack) continue;
                lastRefusal = refusal.seq;
                Rejected++;
                OrderRefused?.Invoke(refusal.seq);
                Message?.Invoke(string.IsNullOrEmpty(refusal.reason) ? "服务器未接受本次指令" : refusal.reason, true);
            }
            Progress = p.progress ?? Array.Empty<int>();
            countdownEnd = lastGood + Math.Max(p.remainingMs,0) * .001;
            if (p.phase == "loading" || p.phase == "countdown")
            {
                Stage = p.phase;
                nextPlay = lastSend + .23;
                return;
            }

            if(polling&&p.baseline>=0&&!string.IsNullOrEmpty(p.frame))
                cadence.Sample(received,Milliseconds,Cellular);
            // Continue to receive snapshots while a large burst drains. A
            // normal click with quota available is eligible on this very frame.
            nextPlay = pending.Count>0 ? Math.Min(orders.Ready(Now),lastSend+cadence.Interval) : lastSend+cadence.Interval;
            if (string.IsNullOrEmpty(p.frame))
            {
                if (Frame == null || Frame.tick != p.tick || p.phase == "finished") forceFull = true;
                return;
            }
            // A cold rejoin may receive state while scenery is still uploading.
            // Keep only the latest filtered baseline for deltas. Do not advance
            // eventAck or present stale actions. At 100%, ask for a fresh full
            // frame and the matching event journal. An ended room goes straight
            // to its result, even when the map was not yet prepared.
            bool buffering=!Presented&&p.phase!="finished"&&(BoardProgress<100||HeldFrames!=0&&p.baseline>=0);
            int through=latestEvent;
            Snapshot incoming;
            try
            {
                if(buffering)p.recent=null;
                sample?.DecodeStart(p.baseline<0);
                incoming = Views.Decode(p,seat,Room.map,Room.seed,forceFull,Frame,Displayed?.Invoke(),ref through);
                sample?.Decoded();
            }
            catch (Exception)
            {
                Discarded++;
                ExplainRetry("FRAME");
                forceFull = true;
                if (Discarded % 3 == 0) Recover();
                return;
            }
            if (p.baseline < 0) FullFrames++;
            else DeltaFrames++;
            forceFull = false;
            Stage = incoming.ended ? "finished" : "running";
            Frame = incoming;
            AppliedView();
            if(buffering&&!incoming.ended)
            {
                HeldFrames++;
                if(sample!=null)sample.held=true;
                nextPlay=BoardProgress==100?0:lastSend+.155;
                return;
            }
            latestEvent=through;
            Presented=true;slowFirstViews=0;
            if (incoming.ended) { nextRoom=0; pending.Clear(); }
            Received?.Invoke(incoming);
            if(sample!=null)Trace.Applied(sample);
            if (p.eventsTruncated) Message?.Invoke("战况记录较长，已恢复近期事件与最新战场", false);
        }
    }
}
