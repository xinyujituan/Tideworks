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
        // Optional Windows-only extension of the regular, disposable paired-player
        // test. Only the existing application's verified loopback transport is
        // interrupted. Calling the real game callbacks does not suspend the OS.
        [Serializable]
        sealed class CycleReport
        {
            public string run;
            public int worker, producer, x, z, seat, priorReturns;
            public int peerTicks, peerAcks, replayBuilds, replayTrains, replayPings;
            public CycleSample purchase, training;
            public bool passed;
        }
        [Serializable]
        sealed class CycleSample
        {
            public int cycle, seconds, before, after, ackAtCut, pendingAtCut, seqFrom, seqTo, ackAfter, ping;
            public int sentAt, lostPacket, attempts, beforeEntries, afterEntries, beforeFull, afterFull;
            public int beforeRecovery, afterRecovery, beforeEvent, afterEvent;
            public int beforeSpent, beforeBalance, beforeIncome, beforeProduced, charge, debit, balanceDebit;
            public int trained, queueAtCut, queueAfter;
            public double quiet, resumed;
            public float lensDrift, centreDrift;
            public bool firstFiltered, visible, resumedSeat, inputCancelled, held, restored;
        }

        void PairCycleOptIn()
        {
            const string key="TIDE_QA_CYCLES";
            var marker=Environment.GetEnvironmentVariable(key);
            if(string.IsNullOrEmpty(marker))return;
            Environment.SetEnvironmentVariable(key,null);
            PairRequire(Guid.TryParseExact(marker,"N",out _)&&link.IsCheck&&!link.Stored&&
                pair.weak&&!pair.social&&!pair.crash&&!pairReturning&&!PairExtended&&!PairSnow&&
                !pairTeamWatch&&string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TIDE_QA_LOAD_EIGHT")),
                "cycles-test-lobby-only");
            pair.cycles=new CycleReport{run=marker};
        }

        IEnumerator PairRepeatCycle()
        {
            var log=pair.cycles;
            PairRequire(link.IsCheck&&Game.Network&&Game.Simulation==null&&Game.View.UsesBarracks&&
                Game.View.victory==1&&Game.View.players.Length==2&&pair.sameBattle&&link.Pending==0&&
                !link.Final&&link.MatchId==pair.first,"cycles-authority-and-classic-mode");
            log.seat=Game.Self;
            log.priorReturns=link.Recoveries;
            log.worker=Game.View.Renderable().First(e=>e.kind==Kind.Harvester&&e.owner==Game.Self).id;
            Command.Cancel(true);
            Command.Select(log.worker);
            Command.Group(3,true);
            int x=Game.Map.spawnX[Game.Self],z=Game.Map.spawnZ[Game.Self];
            Rig.SetSize(8.125f,true);
            Rig.Seek(new Vector2(x,z),true);
            yield return null;
            PairRequire(Command.Primary==log.worker&&Command.Groups[3].SequenceEqual(new[]{log.worker}),
                "cycles-local-camera-and-workgroup");
            // The guest was already offline for 20 s. Alternate four more
            // cuts so each player loses one paid response and one production queue.
            for(int i=1;i<=4;i++)
            {
                string tag="cycle-"+i;
                int seconds=i==1?4:i==2?6:i==3?5:3;
                bool local=pairHost==(i%2==0);
                if(local)
                {
                    var sample=new CycleSample{cycle=i,seconds=seconds};
                    if(i<3)log.purchase=sample;else log.training=sample;
                    yield return PairCycleSubmit(log,sample);
                    yield return PairCycleReturn(log,sample,tag);
                    PairSignal(tag+"-ready");
                    yield return PairUntil(tag+"-peer-ok",()=>File.Exists(PairFile(tag+"-watched")),30);
                }
                else
                {
                    yield return PairUntil(tag+"-peer-cut",()=>File.Exists(PairFile(tag+"-offline")),84);
                    int tick=Game.View.tick;
                    var ping=new Cmd{op=Op.Ping,x=21+i,z=28};
                    PairRequire(Command.Submit(ping),tag+"-peer-sends");
                    yield return PairUntil(tag+"-ack-during-cut",()=>link.Ack>=ping.seq&&link.Pending==0,12);
                    int elapsed=Game.View.tick-tick;
                    PairRequire(elapsed>0&&link.MatchId==pair.first&&link.Room.nodeId==pair.firstNode&&
                        !File.Exists(PairFile(tag+"-ready"))&&Game.Self==pair.seat,tag+"-other-seat-live");
                    log.peerAcks++;
                    yield return PairUntil(tag+"-peer-home",()=>File.Exists(PairFile(tag+"-ready")),69);
                    int advanced=Game.View.tick-tick;
                    PairRequire(advanced>=World.Hz*(seconds-2)&&Game.Network&&PairFog(Game.View),
                        tag+"-other-seat-kept-playing");
                    log.peerTicks+=advanced;
                    PairSignal(tag+"-watched");
                }
            }
            PairRequire(log.peerAcks==2&&log.purchase!=null&&log.training!=null&&
                link.Recoveries>=log.priorReturns+2&&link.Rejected==0&&link.Pending==0,
                "cycles-four-cuts-complete");
        }

        IEnumerator PairCycleSubmit(CycleReport log,CycleSample sample)
        {
            bool build=sample.cycle<=2;
            bool Clean()=>!Game.Over&&!link.Busy&&!link.Recovering&&link.Pending==0&&link.Frame==Game.View;
            if(build)
            {
                yield return PairUntil("cycles-before-next-sampled-loss",()=>Clean()&&link.Requests%50==49,49);
            }
            else
            {
                yield return PairUntil("cycles-barracks-ready",()=>Clean()&&
                    Game.View.Find(log.producer).progress==1000,30);
            }
            var player=Game.Me;
            sample.beforeSpent=player.spent;sample.beforeBalance=player.credits;
            sample.beforeIncome=player.gathered;sample.beforeProduced=player.produced;
            sample.sentAt=Game.View.tick;
            sample.seqFrom=link.Ack+1;
            if(build)
            {
                int cx=Game.Map.spawnX[Game.Self],cz=Game.Map.spawnZ[Game.Self];
                bool found=false;
                // Prefer the rear of this player's own base. This is a normal
                // command with an ordinary, seat-filtered build preview.
                for(int a=9;a>=-8&&!found;a--)
                for(int b=7;b>=-7;b--)
                {
                    int x=cx+(pairHost?-b:b),z=cz+(pairHost?-a:a);
                    if(x<2||z<2||x>=Game.Map.width-2||z>=Game.Map.height-2||
                        Rules.CanBuild(Game.Map,Game.View,Kind.Barracks,x,z)!="")continue;
                    found=true;log.x=x;log.z=z;break;
                }
                int attempts=link.CheckBuildAttempts,lost=link.CheckBuildLost;
                sample.lostPacket=link.Requests+1;
                sample.charge=Catalog.Get(Kind.Barracks,player.faction).cost;
                var cmd=new Cmd{op=Op.Build,kind=Kind.Barracks,x=log.x,z=log.z};
                PairRequire(found&&sample.lostPacket>50&&sample.lostPacket%50==0&&
                    Command.Submit(cmd)&&cmd.seq==sample.seqFrom,"cycles-legal-barracks-issued");
                sample.seqTo=cmd.seq;
                yield return PairUntil("cycles-lost-ack",()=>link.CheckBuildLost>lost,10);
                sample.attempts=link.CheckBuildAttempts-attempts;
                PairRequire(sample.attempts==1&&link.CheckBuildSequence==sample.seqFrom&&
                    link.Requests==sample.lostPacket&&link.Pending==1&&link.Ack==sample.seqFrom-1&&
                    Game.Me.spent==sample.beforeSpent,"cycles-no-local-credit-or-retry");
            }
            else
            {
                const int count=4;
                for(int j=0;j<count;j++)
                {
                    var train=new Cmd{op=Op.Train,kind=Kind.Scout,ids=new[]{log.producer}};
                    PairRequire(Command.Submit(train)&&train.seq==sample.seqFrom+j,"cycles-queued-"+j);
                    sample.seqTo=train.seq;
                }
                yield return PairUntil("cycles-paid-queue",()=>Clean()&&link.Ack==sample.seqTo,18);
                sample.queueAtCut=Game.View.Find(log.producer).queue?.Length??0;
                int started=Game.View.UsesVeterancy?Game.Me.produced-sample.beforeProduced+1:count;
                sample.charge=started*Catalog.Get(Kind.Scout,player.faction).cost;
                PairRequire(sample.queueAtCut>1&&link.Rejected==0&&Game.Me.spent-sample.beforeSpent==sample.charge,
                    "cycles-training-underway");
            }
        }

        IEnumerator PairCycleReturn(CycleReport log,CycleSample sample,string tag)
        {
            var session=Game;var post=Command;
            var player=link.Player.id;var lens=Rig.Size;var point=Rig.Center;
            sample.before=Game.View.tick;sample.ackAtCut=link.Ack;sample.pendingAtCut=link.Pending;
            sample.beforeEntries=link.CheckedEntries;sample.beforeFull=link.FullFrames;
            sample.beforeRecovery=link.Recoveries;sample.beforeEvent=link.EventAck;
            int orders=link.Submitted;
            var pendingTouch=new Vector2(Screen.width*.48f,Screen.height*.55f);
            input.Down(pendingTouch,true);
            PairRequire(input.ActionState==BattleInput.Track.Ready,tag+"-touch-pending");
            OnApplicationFocus(false);
            OnApplicationPause(true);
            sample.inputCancelled=input.ActionState==BattleInput.Track.None&&link.Submitted==orders;
            PairRequire(sample.inputCancelled&&ScreenPage==Page.Board&&!Game.Paused,tag+"-pause-cancels-gesture");
            bool seen=false;
            void Observe(Snapshot view)
            {
                if(seen)return;
                seen=true;
                sample.firstFiltered=view.seat==log.seat&&view.tick>sample.before&&PairFog(view)&&
                    link.FullFrames>sample.beforeFull&&!view.ended&&
                    view.Renderable().All(e=>e.owner==log.seat||e.kind!=Kind.Core);
            }
            link.Received+=Observe;
            double began=Time.realtimeSinceStartupAsDouble;
            link.InterruptCheck(sample.seconds);
            PairSignal(tag+"-offline");
            sample.held=link.Outage&&link.WaitingForControl&&!post.Submit(new Cmd{op=Op.Ping,x=13,z=13})&&
                link.Submitted==orders&&link.Pending==sample.pendingAtCut&&link.Ack==sample.ackAtCut;
            PairRequire(sample.held,tag+"-network-freeze-no-command");
            yield return PairUntil(tag+"-recovering",()=>netReconnect&&netReconnect.gameObject.activeInHierarchy&&
                link.Outage&&link.QuietSeconds>=1,7);
            sample.visible=netRecoverySeat&&netRecoverySeat.text.Contains("秒后");
            PairRequire(sample.visible,tag+"-reconnect-timer");
            yield return PairPicture("08c-"+sample.cycle+"-away");
            OnApplicationPause(false);
            OnApplicationFocus(true);
            input.Up(pendingTouch);
            PairRequire(input.ActionState==BattleInput.Track.None&&link.Submitted==orders&&
                link.Pending==sample.pendingAtCut&&link.Ack==sample.ackAtCut,tag+"-late-release-did-not-order");
            yield return PairUntil(tag+"-cut-finished",()=>!link.Outage,18);
            sample.quiet=Time.realtimeSinceStartupAsDouble-began;
            yield return PairUntil(tag+"-fresh-seat",()=>seen&&!link.Recovering&&!link.WaitingForControl&&
                !link.Busy&&link.Recoveries>sample.beforeRecovery&&link.Pending==0&&
                link.Frame==Game.View&&Game.View.tick>sample.before&&link.Ack>=sample.seqTo,42);
            link.Received-=Observe;
            sample.resumed=Time.realtimeSinceStartupAsDouble-began;
            sample.afterEntries=link.CheckedEntries;sample.afterFull=link.FullFrames;
            sample.afterRecovery=link.Recoveries;sample.afterEvent=link.EventAck;
            sample.after=Game.View.tick;sample.ackAfter=link.Ack;
            sample.resumedSeat=link.Player.id==player&&Game==session&&Command==post&&
                Game.Self==pair.seat&&Game.View.seat==log.seat&&Game.Network&&Game.Player==null&&
                !Game.Reveal&&Game.Simulation==null&&link.MatchId==pair.first&&netMatch==pair.first&&
                link.Room.id==pair.room&&link.Room.nodeId==pair.firstNode&&link.Room.matchId==pair.first&&
                !link.Final&&ScreenPage==Page.Board&&!netLastRecovery&&
                (!netReconnect||!netReconnect.gameObject.activeInHierarchy);
            PairRequire(sample.quiet>=sample.seconds-.02&&sample.after-sample.before>=(sample.seconds-1)*World.Hz&&
                sample.resumedSeat&&sample.firstFiltered&&sample.afterEntries>sample.beforeEntries&&
                sample.afterRecovery==sample.beforeRecovery+1&&sample.afterFull>sample.beforeFull&&
                sample.afterEvent>=sample.beforeEvent,tag+"-same-identity-new-full-filtered-frame");
            sample.lensDrift=Mathf.Abs(lens-Rig.Size);sample.centreDrift=Vector2.Distance(point,Rig.Center);
            sample.restored=sample.centreDrift<.05f&&sample.lensDrift<.01f&&post.Primary==log.worker&&
                post.Selected.SetEquals(new[]{log.worker})&&post.Groups[3].SequenceEqual(new[]{log.worker});
            PairRequire(sample.restored&&link.Submitted==orders&&sample.ackAfter==sample.seqTo&&
                Game.Me.lastSeq==sample.seqTo&&link.Rejected==0,tag+"-selection-groups-view-sequence");
            PairHidden(false);
            sample.debit=Game.Me.spent-sample.beforeSpent;
            sample.balanceDebit=sample.beforeBalance+Game.Me.gathered-sample.beforeIncome-Game.Me.credits;
            if(sample.cycle>2&&Game.View.UsesVeterancy)
            {
                // The queue must still have a live head on return (checked below).
                int started=Game.Me.produced-sample.beforeProduced+1;
                sample.charge=started*Catalog.Get(Kind.Scout,Game.Me.faction).cost;
            }
            PairRequire(sample.debit==sample.charge&&sample.balanceDebit==sample.charge,tag+"-exact-debit");
            if(sample.cycle<=2)
            {
                var site=Game.View.Renderable().Where(e=>e.owner==Game.Self&&e.kind==Kind.Barracks&&
                    Rules.Snap(e.x)==log.x&&Rules.Snap(e.z)==log.z).ToArray();
                PairRequire(site.Length==1&&sample.pendingAtCut==1&&sample.ackAtCut+1==sample.seqFrom&&
                    link.CheckBuildSequence==sample.seqFrom,tag+"-lost-purchase-once");
                log.producer=site[0].id;
            }
            else
            {
                var site=Game.View.Find(log.producer);
                sample.queueAfter=site.queue?.Length??0;
                sample.trained=Game.Me.produced-sample.beforeProduced;
                PairRequire(site.kind==Kind.Barracks&&site.owner==log.seat&&site.progress==1000&&
                    sample.queueAfter+sample.trained==4&&sample.queueAfter>0&&
                    site.queue.All(k=>k==Kind.Scout)&&sample.ackAtCut==sample.seqTo,tag+"-production-kept");
            }
            var ok=new Cmd{op=Op.Ping,x=24+sample.cycle,z=31};
            PairRequire(Command.Submit(ok)&&ok.seq==sample.seqTo+1,tag+"-next-control");
            sample.ping=ok.seq;
            yield return PairUntil(tag+"-next-ack",()=>link.Pending==0&&link.Ack==sample.ping&&
                Game.Me.lastSeq==sample.ping&&link.Rejected==0,15);
            yield return PairPicture("08c-"+sample.cycle+"-home");
        }

        void PairCycleReplay()
        {
            var log=pair.cycles;
            var a=Game.Record.actions.Where(e=>e.seat==log.seat&&e.cmd!=null).Select(e=>e.cmd).ToArray();
            log.replayBuilds=a.Count(c=>c.seq==log.purchase.seqTo&&c.op==Op.Build&&
                c.kind==Kind.Barracks&&c.x==log.x&&c.z==log.z);
            for(int seq=log.training.seqFrom;seq<=log.training.seqTo;seq++)
            {
                int n=a.Count(c=>c.seq==seq&&c.op==Op.Train&&c.kind==Kind.Scout&&c.ids!=null&&
                    c.ids.Length==1&&c.ids[0]==log.producer);
                PairRequire(n==1,"cycles-one-training-order-"+seq);
                log.replayTrains+=n;
            }
            foreach(var sample in new[]{log.purchase,log.training})
            {
                int n=a.Count(c=>c.seq==sample.ping&&c.op==Op.Ping);
                PairRequire(n==1,"cycles-one-control-ping-"+sample.cycle);
                log.replayPings+=n;
            }
            log.passed=log.replayBuilds==1&&log.replayTrains==4&&log.replayPings==2&&
                a.Where(c=>c.seq>0).GroupBy(c=>c.seq).All(g=>g.Count()==1);
            PairRequire(log.passed,"cycles-replay-paid-actions-and-controls-once");
        }
    }
}
#endif
