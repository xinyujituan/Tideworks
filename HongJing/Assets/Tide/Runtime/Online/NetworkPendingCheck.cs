#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.Linq;
using Tide.Sim;
using UnityEngine;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Optional guest-only check. The process must use the ordinary loopback
        // QA lobby, normal SessionLink queue and the existing 1-in-50 fault.
        [Serializable]
        sealed class PendingIssue
        {
            public int packet, seq, x, z, price, spentBefore, gatheredBefore, balanceBefore;
            public int pendingAtExit, attempts, ackAtExit, sentAtTick, lostAtTick;
            public int ackAfterLogin, pendingAfterLogin, authoritativeTick, authoritativeCount;
            public int spentDelta, balanceDelta, replayCount, replayAtPosition, replaySequences;
            public long lostUtcMs;
        }

        bool PairPendingEnabled => !pairHost &&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-tidePendingCrash")>=0;

        // Executed only after the regular outage, the clean queue checkpoint and
        // the ordinary keyframe restoration. Unlike the first dropped build this
        // command must not be retried by the departing Unity process.
        IEnumerator PairPendingFlight()
        {
            if (!PairPendingEnabled) yield break;
            PairRequire(pair.crash && pair.weak && !pairReturning && link.IsCheck && !link.Stored &&
                Game.Network && link.MatchId==pair.first && link.Ack==pair.coldBeforeAck && link.Pending==0 &&
                pair.buildRepeated>0 && pair.buildLost==1,"pending-only-after-valid-weak-run");

            // Include a worker who stays at the base when the two armies meet.
            // The original camera and the selected alive members must survive.
            var worker=Game.View.Renderable().First(e=>e.owner==Game.Self && e.kind==Kind.Harvester);
            Command.Select(worker.id,true);
            Command.Group(2,true);
            PairRequire(Command.Selected.Contains(worker.id) && Command.Selected.SetEquals(Command.Groups[2]) &&
                StoreViewport(true),"pending-selection-and-view-saved");
            yield return PairUntil("pending-target-request",()=>link.Requests%50==49 &&
                !link.Recovering && !link.Busy && link.Pending==0 && !Game.Over,40);

            var before=Game.Me;
            var q=new PendingIssue {
                packet=link.Requests+1, spentBefore=before.spent, gatheredBefore=before.gathered,
                balanceBefore=before.credits, price=Catalog.Get(Kind.Turbine,before.faction).cost,
                sentAtTick=Game.View.tick
            };
            pair.pendingIssue=q;
            int cx=Game.Map.spawnX[Game.Self], cz=Game.Map.spawnZ[Game.Self];
            // Prefer the quiet side behind the guest base. Validate against this
            // seat's live view. No fixed map edit or unfiltered state is used.
            bool found=false;
            for (int z=Math.Min(Game.Map.height-3,cz+10);z>=Math.Max(2,cz-10) && !found;z--)
            for (int x=Math.Min(Game.Map.width-3,cx+10);x>=Math.Max(2,cx-10);x--)
            {
                if (Rules.CanBuild(Game.Map,Game.View,Kind.Turbine,x,z)!="") continue;
                q.x=x; q.z=z; found=true; break;
            }
            var cmd=new Cmd {op=Op.Build,kind=Kind.Turbine,x=q.x,z=q.z};
            int attempts=link.CheckBuildAttempts, lost=link.CheckBuildLost;
            PairRequire(found && q.packet>50 && q.packet%50==0 && q.price>0 &&
                Command.Submit(cmd) && cmd.seq==pair.coldBeforeAck+1,"pending-real-build-issued");
            q.seq=cmd.seq;
            yield return PairUntil("pending-build-response-discarded",()=>link.CheckBuildLost>lost,8);

            // Stop the transport in this frame before the ordinary backoff can
            // expire. The external launcher kills only this guest after it sees
            // the atomic restart marker. A late launcher cannot permit a retry.
            q.lostUtcMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            link.InterruptCheck(45);
            q.pendingAtExit=link.Pending;
            q.ackAtExit=link.Ack;
            q.lostAtTick=Game.View.tick;
            q.attempts=link.CheckBuildAttempts-attempts;
            pair.coldBeforeTick=q.lostAtTick;
            PairRequire(q.attempts==1 && link.CheckBuildSequence==q.seq &&
                link.Requests==q.packet && link.CheckBuildLost==lost+1 && link.Outage &&
                q.pendingAtExit==1 && q.ackAtExit==pair.coldBeforeAck && q.seq==q.ackAtExit+1 &&
                q.lostAtTick>=q.sentAtTick && Game.Me.spent==q.spentBefore,
                "pending-no-local-ack-no-retry-before-kill");
        }

        IEnumerator PairPendingArrival()
        {
            if (!PairPendingEnabled) yield break;
            var q=pair.pendingIssue;
            PairRequire(pairReturning && link.IsCheck && !link.Stored && pair.coldLogin && pair.coldSeat &&
                q!=null && q.pendingAtExit==1 && q.attempts==1 && q.seq==pair.coldBeforeAck+1 &&
                q.packet==pair.checkpointPackets && q.packet%50==0 && q.lostUtcMs>0,
                "pending-checkpoint-is-original-guest");
            q.ackAfterLogin=link.Ack;
            q.pendingAfterLogin=link.Pending;
            q.authoritativeTick=Game.View.tick;
            q.authoritativeCount=Game.View.Renderable().Count(e=>e.owner==Game.Self && e.kind==Kind.Turbine &&
                Rules.Snap(e.x)==q.x && Rules.Snap(e.z)==q.z);
            q.spentDelta=Game.Me.spent-q.spentBefore;
            q.balanceDelta=q.balanceBefore+(Game.Me.gathered-q.gatheredBefore)-Game.Me.credits;
            PairRequire(q.ackAfterLogin==q.seq && Game.Me.lastSeq==q.seq && q.pendingAfterLogin==0 &&
                q.authoritativeTick>q.lostAtTick && link.Submitted==0 && link.CheckBuildAttempts==0 &&
                q.authoritativeCount==1 && q.spentDelta==q.price && q.balanceDelta==q.price,
                "pending-authoritative-recovery-one-charge-no-replay");
            var previous=Rig.Center;
            Rig.Seek(new Vector2(q.x,q.z),true);
            yield return PairPicture("08a-pending-applied");
            Rig.Seek(previous,true);
        }

        void PairPendingReplay()
        {
            if (!PairPendingEnabled) return;
            var q=pair.pendingIssue;
            var actions=Game.Record.actions.Where(a=>a.seat==pair.seat && a.cmd!=null);
            q.replaySequences=actions.Count(a=>a.cmd.seq==q.seq);
            var positions=actions.Where(a=>a.cmd.op==Op.Build && a.cmd.kind==Kind.Turbine &&
                Rules.Snap(a.cmd.x)==q.x && Rules.Snap(a.cmd.z)==q.z);
            q.replayAtPosition=positions.Count();
            q.replayCount=positions.Count(a=>a.cmd.seq==q.seq);
            PairRequire(q.replayCount==1 && q.replayAtPosition==1 && q.replaySequences==1 &&
                pair.coldAfterAck==q.seq+1,"pending-one-authoritative-command-and-next-sequence");
        }
    }
}
#endif
