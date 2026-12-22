#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Tide.Sim;
using UnityEngine;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Only called by the ordinary, loopback-only pair harness after both
        // players successfully resume a first 20 second outage. The server
        // clock, simulation rate, player accounts and replay are untouched.
        [Serializable]
        sealed class LongDisconnectProbe
        {
            public string policy;
            public double outageSeconds, peerPolicySeconds;
            public int beforeTick, afterTick, quietAtExpiry, beforeAck, afterAck;
            public int firstPeerBotTick, firstPeerHumanTick, firstRestoredTick;
            public int replayBotTick, replayHumanTick, replayForfeitTick;
            public bool timerVisible, expiredVisible, inputHeld, stayedInRoom;
            public bool firstRestoredFrameValid, reclaimed, expiredToResult, verified;
        }

        string pairLongMode="";
        bool PairExtended => pairLongMode=="takeover" || pairLongMode=="surrender";
        bool PairForfeit => pairLongMode=="surrender";

        IEnumerator PairExtendedDisconnect()
        {
            yield return PairUntil("long-ready",()=>!link.Busy && !link.Recovering && link.Pending==0 &&
                link.Stage=="running" && Game!=null && Game.Network && !Game.Over && ScreenPage==Page.Board);
            PairRequire(link.IsCheck && !link.Stored && link.Room?.id==pair.room && link.MatchId==pair.first &&
                link.Room.takeover!=PairForfeit && link.Room.nodeId==pair.firstNode &&
                Game.View.players.Length==2 && Game.View.players[1].ai==0,"long-same-human-lineup");
            var q=new LongDisconnectProbe{policy=pairLongMode,beforeTick=Game.View.tick,beforeAck=link.Ack};
            pair.extended=q;
            if(pairHost) yield return PairObservePeer(q);
            else yield return PairLateReturn(q);
            q.stayedInRoom=link.Room?.id==pair.room && link.Room.matchId==pair.first &&
                link.Room.nodeId==pair.firstNode && link.Room.takeover!=PairForfeit;
            PairRequire(q.stayedInRoom && q.afterTick>q.beforeTick+300,"long-original-match-progress");
            PairSignal(pairHost?"long-host-done":"long-guest-done");
            yield return PairUntil("long-both-confirmed",()=>File.Exists(PairFile(pairHost?"long-guest-done":"long-host-done")),50);
        }

        IEnumerator PairObservePeer(LongDisconnectProbe q)
        {
            PairSignal("long-host-ready");
            yield return PairUntil("long-start-observed",()=>File.Exists(PairFile("long-guest-away")),20);
            double started=Time.realtimeSinceStartupAsDouble;
            yield return PairUntil("peer-policy-visible",()=>Game!=null &&
                (Game.Over || Game.View.players[1].ai!=0),155);
            q.peerPolicySeconds=Time.realtimeSinceStartupAsDouble-started;
            // Last successful server request and the local barrier are not
            // simultaneous. Reject reduced test timers, allow scheduling jitter.
            PairRequire(q.peerPolicySeconds>=115 && q.peerPolicySeconds<=150,"peer-real-120-second-window");
            if(PairForfeit)
            {
                yield return PairUntil("host-saw-final",()=>link.Final && ScreenPage==Page.Result &&
                    Game!=null && Game.Over && Game.View.winner==0 && Game.View.players[1].eliminated,30);
                q.expiredToResult=link.Room.phase=="finished" && link.Room.winner==0 &&
                    Game.View.tick==link.Room.ticks;
                q.afterTick=Game.View.tick;
                PairRequire(q.expiredToResult,"host-saw-auto-forfeit");
                yield return PairPicture("08c-long-result");
            }
            else
            {
                PairRequire(!Game.Over && !link.Final && Game.View.players[1].ai==2 &&
                    !Game.View.players[1].eliminated,"host-saw-peer-bot");
                q.firstPeerBotTick=Game.View.tick;
                yield return PairPicture("08c-long-bot");
                yield return PairUntil("peer-control-returned",()=>!Game.Over && Game.View.players[1].ai==0,45);
                q.firstPeerHumanTick=Game.View.tick;
                q.reclaimed=q.firstPeerHumanTick>q.firstPeerBotTick && !Game.View.players[1].eliminated;
                q.afterTick=Game.View.tick;
                PairRequire(q.reclaimed,"host-saw-seat-returned");
            }
            q.afterAck=link.Ack;
        }

        IEnumerator PairLateReturn(LongDisconnectProbe q)
        {
            yield return PairUntil("long-host-active",()=>File.Exists(PairFile("long-host-ready")),20);
            // Do not cancel a request whose response is meant to count as a
            // deliberate drop. Wait until it is consumed by the existing link.
            yield return PairUntil("long-no-crossing-loss",()=>!link.Busy && !link.Recovering &&
                link.Pending==0 && (!pair.weak || link.Requests%50!=0),12);
            var original=Game;
            var originalPost=Command;
            int recovered=link.Recoveries,full=link.FullFrames,submitted=link.Submitted,requests=link.Requests;
            void FirstFrame(Snapshot frame)
            {
                if(q.firstRestoredTick!=0 || link.Recoveries<=recovered || link.MatchId!=pair.first) return;
                q.firstRestoredTick=frame.tick;
                q.firstRestoredFrameValid=!frame.ended && frame.seat==pair.seat && link.FullFrames>full &&
                    frame.players[frame.seat].ai==0 && !frame.players[frame.seat].eliminated && PairFog(frame);
            }
            if(!PairForfeit)link.Received+=FirstFrame;
            double started=Time.realtimeSinceStartupAsDouble;
            link.InterruptCheck(130);
            PairSignal("long-guest-away");
            yield return PairUntil("long-last-seconds",()=>link.Outage && link.QuietSeconds>=110 &&
                netReconnect && netReconnect.gameObject.activeInHierarchy && netRecoverySeat &&
                netRecoverySeat.text.Contains(PairForfeit?"自动投降":"电脑暂管") &&
                netRecoveryBar && netRecoveryBar.sizeDelta.x>0 && netRecoveryBar.sizeDelta.x<=31,119);
            q.timerVisible=netRecoveryBar && netRecoveryBar.sizeDelta.x>0 && netRecoveryBar.sizeDelta.x<=31;
            PairRequire(q.timerVisible,"long-last-ten-seconds");
            yield return PairPicture("08b-long-warning");
            yield return PairUntil("long-window-expired",()=>link.Outage && link.QuietSeconds>=120 &&
                netRecoverySeat && netRecoverySeat.text.Contains("核对席位") &&
                netRecoveryBar && netRecoveryBar.sizeDelta.x<=.01f,18);
            q.quietAtExpiry=link.QuietSeconds;
            q.expiredVisible=netReconnect && netReconnect.gameObject.activeInHierarchy && link.WaitingForControl;
            q.inputHeld=!Command.Submit(new Cmd{op=Op.Ping,x=17,z=17}) && link.Submitted==submitted &&
                link.Pending==0 && link.Ack==q.beforeAck && link.Requests==requests;
            PairRequire(q.expiredVisible && q.inputHeld,"long-no-local-control-after-deadline");
            yield return PairPicture("08c-long-expired");
            yield return PairUntil("long-transport-restored",()=>!link.Outage,25);
            q.outageSeconds=Time.realtimeSinceStartupAsDouble-started;
            PairRequire(q.outageSeconds>=129.99,"long-real-time-measured");
            if(PairForfeit)
            {
                yield return PairUntil("guest-returned-to-ended-room",()=>link.Final && link.Room.phase=="finished" &&
                    ScreenPage==Page.Result && !link.Busy && Game==original && Game.Over,45);
                q.afterTick=link.Room.ticks;
                q.afterAck=link.Ack;
                q.expiredToResult=link.RestoredResult && Game.View.tick==link.Room.ticks &&
                    Game.View.winner==link.Room.winner && link.Room.winner==0 && link.Submitted==submitted &&
                    link.Pending==0 && (!netReconnect || !netReconnect.gameObject.activeInHierarchy);
                PairRequire(q.expiredToResult,"guest-cannot-control-after-surrender");
                yield return PairPicture("08d-long-finished");
                yield break;
            }
            yield return PairUntil("long-authoritative-baseline",()=>link.Recoveries>recovered &&
                !link.WaitingForControl && !link.Recovering && Game==original && Command==originalPost &&
                !Game.Over && Game.View.tick>=q.firstRestoredTick && q.firstRestoredTick>q.beforeTick,45);
            link.Received-=FirstFrame;
            PairRequire(q.firstRestoredFrameValid && Game.Self==pair.seat && Game.Me.ai==0 &&
                link.Ack==q.beforeAck && !netLastRecovery && (!netReconnect || !netReconnect.gameObject.activeInHierarchy),
                "long-filtered-first-frame-manual-again");
            var command=new Cmd{op=Op.Ping,x=27,z=29};
            PairRequire(Command.Submit(command) && command.seq==q.beforeAck+1,"long-next-sequence-submitted");
            yield return PairUntil("long-next-sequence-confirmed",()=>link.Ack==command.seq &&
                link.Pending==0 && Game.Me.lastSeq==command.seq);
            q.afterAck=link.Ack;
            q.afterTick=Game.View.tick;
            q.reclaimed=Game.Me.ai==0 && !Game.Me.eliminated && !Game.Over && link.Rejected==0;
            PairRequire(q.reclaimed,"long-original-guest-controlling");
            yield return PairPicture("08d-long-return");
        }

        void PairExtendedReplay()
        {
            var q=pair.extended;
            PairRequire(q!=null && q.policy==pairLongMode && q.stayedInRoom && Game.Record.tick==pair.firstTick,
                "long-replay-is-first-match");
            var guest=Game.Record.actions.Where(a=>a.seat==1).ToArray();
            var ai=guest.Where(a=>a.level>=0).ToArray();
            var surrender=guest.Where(a=>a.cmd?.op==Op.Surrender).ToArray();
            if(PairForfeit)
            {
                PairRequire(q.expiredToResult && ai.Length==0 && surrender.Length==1 &&
                    surrender[0].cmd.seq==0 && surrender[0].tick>=q.beforeTick &&
                    surrender[0].tick==pair.firstTick,"long-only-server-forfeit");
                q.replayForfeitTick=surrender[0].tick;
            }
            else
            {
                PairRequire(q.reclaimed && ai.Length==2 && ai[0].level==2 && ai[1].level==0 &&
                    ai[0].tick>q.beforeTick && ai[1].tick>ai[0].tick && ai[1].tick<=q.afterTick &&
                    surrender.Length==1 && surrender[0].cmd.seq>0 && surrender[0].tick>=ai[1].tick,
                    "long-one-bot-period-before-manual-surrender");
                q.replayBotTick=ai[0].tick;
                q.replayHumanTick=ai[1].tick;
                if(!pairHost)
                    PairRequire(guest.Count(a=>a.tick>=q.replayHumanTick && a.cmd?.seq==q.afterAck &&
                        a.cmd.op==Op.Ping)==1,"long-one-confirmed-post-return-ping");
            }
            q.verified=true;
        }
    }
}
#endif
