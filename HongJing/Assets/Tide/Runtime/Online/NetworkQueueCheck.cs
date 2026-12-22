#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Tide.Client
{
    internal sealed partial class SessionLink
    {
        // Keep reading real room updates while this QA guest emulates a client
        // whose scene is not ready. No timer or rule on the server is changed.
        public void HoldEntryForCheck(bool hold)
        {
            if (!IsCheck || Host || Room?.phase != "waiting" || !SignedIn || MatchId != "" || Busy)
                throw new InvalidOperationException("只在隔离等待房中延后验收客端入场");
            nextEntry = hold ? Now + 150 : 0;
        }
    }

    public sealed partial class TideGame
    {
        [Serializable]
        sealed class OpeningCheck
        {
            public string client, room, cancelledMatch, expiredMatch, node, reason;
            public int queueBeforeCancel, queueBeforeServer, readyPlayers, idlePlayers, games, history;
            public double observedSeconds;
            public bool refreshKeptMatch, returnedAfterCancel, returnedAfterTimeout;
        }

        static void WriteQueueSignal(string location, string content)
        {
            File.WriteAllText(location + ".tmp", content);
            File.Move(location + ".tmp",location);
        }

        bool PairInWaitingRoom() =>
            ScreenPage == Page.Room && !link.Busy && !netRepaint && Game == null && link.Room?.id == pair.room &&
            link.Room.phase == "waiting" && string.IsNullOrEmpty(link.Room.matchId) &&
            string.IsNullOrEmpty(link.Room.nodeId) && link.Room.slots.Count(Taken) == 2 &&
            link.Room.slots.Where(Taken).All(s=>!s.ready && s.progress == 0);

        IEnumerator PairWaitForCapacity(int pass)
        {
            yield return PairUntil("queue-room-ready-"+pass, ()=>ScreenPage==Page.Room && !link.Busy &&
                !netRepaint && link.Room?.phase=="waiting" && MySlot?.ready==false, 18);
            yield return PairPress("准备");
            yield return PairUntil("queue-prepared-"+pass, ()=>!link.Busy && MySlot?.ready == true);
            if (!pairHost && pass == 2) link.HoldEntryForCheck(true);
            yield return PairSync("queue-ready-"+pass);
            if (pairHost)
            {
                yield return PairUntil("queue-both-ready-"+pass, ()=>link.Room.slots.Where(Taken).All(s=>s.ready));
                yield return PairPress("开始对局");
            }
            yield return PairUntil("queue-no-server-"+pass, ()=>ScreenPage == Page.Load && !link.Busy &&
                link.Room?.phase == "queued" && link.Room.queue == 1 && string.IsNullOrEmpty(link.Room.nodeId) &&
                !string.IsNullOrEmpty(link.Room.matchId) && !string.IsNullOrEmpty(link.Room.reason) &&
                netLoadMessage && netLoadMessage.text.Contains("队列第 1 位") &&
                netLoadHint && netLoadHint.text == link.Room.reason, 18);
        }

        // Called by the existing -tidePair flow after both players have joined.
        // This optional path is reachable only after the ordinary loopback-only
        // /health test check. The per-run directory is created by Test-Queue.
        IEnumerator PairQueuedOpening()
        {
            const string key = "TIDE_QA_QUEUE_ID";
            string id = Environment.GetEnvironmentVariable(key);
            if (string.IsNullOrEmpty(id)) yield break;
            Environment.SetEnvironmentVariable(key,null);
            PairRequire(Guid.TryParseExact(id,"N",out _) && link.IsCheck && !pair.crash && !pair.weak && !pair.social,
                "queue-isolated-mode");
            string gate=Path.Combine(Application.persistentDataPath,"Reports","queue-"+id);
            PairRequire(Directory.Exists(gate),"queue-private-run");
            var q = new OpeningCheck { client=pair.client, room=pair.room };
            yield return PairWaitForCapacity(1);
            q.queueBeforeCancel=link.Room.queue;
            q.cancelledMatch=link.Room.matchId;
            yield return PairPress("刷新状态");
            yield return null;
            yield return PairUntil("queue-refresh-observed", ()=>!link.Checking && link.Room?.phase=="queued");
            q.refreshKeptMatch=link.Room.matchId==q.cancelledMatch && link.Room.id==pair.room &&
                string.IsNullOrEmpty(link.Room.nodeId) && link.Room.queue==1;
            PairRequire(q.refreshKeptMatch,"queue-refresh-no-new-match");
            yield return PairPicture("04a-no-capacity");
            yield return PairSync("queue-read-before-cancel");
            if (!pairHost)
            {
                yield return PairPress("取消开局");
                yield return PairPicture("04b-cancel-confirm");
                yield return PairPress("确认");
            }
            yield return PairUntil("queue-cancel-returned", PairInWaitingRoom, 20);
            q.returnedAfterCancel=link.Room.reason.Contains("取消") && link.Player.games==0;
            PairRequire(q.returnedAfterCancel,"queue-cancel-no-score");
            yield return PairPicture("04c-back-in-room");
            yield return PairSync("queue-cancel-returned-both");
            yield return PairWaitForCapacity(2);
            q.queueBeforeServer=link.Room.queue;
            q.expiredMatch=link.Room.matchId;
            PairRequire(q.expiredMatch!=q.cancelledMatch,"queue-distinct-opening");
            WriteQueueSignal(Path.Combine(gate,pair.client+".ready"),pairRun);
            yield return PairUntil("queue-assigned-on-node-start", ()=>ScreenPage==Page.Load &&
                link.Room?.phase=="loading" && link.Room.nodeId=="A", 70);
            q.node=link.Room.nodeId;
            double entered=Time.realtimeSinceStartupAsDouble;
            PairRequire(link.Room.matchId==q.expiredMatch,"queue-same-match-after-assignment");
            yield return PairUntil("queue-one-player-ready", ()=>link.Room?.phase=="loading" &&
                link.Room.slots.Count(s=>Taken(s) && s.progress==100)==1 &&
                link.Room.slots.Count(s=>Taken(s) && s.progress==0)==1 &&
                netProgress[0] && netProgress[1] && netProgress[0].text=="已就绪" && netProgress[1].text=="0 %", 20);
            q.readyPlayers=link.Room.slots.Count(s=>Taken(s) && s.progress==100);
            q.idlePlayers=link.Room.slots.Count(s=>Taken(s) && s.progress==0);
            yield return PairPicture("04d-peer-loading");
            yield return PairUntil("queue-loading-hint", ()=>netLoadHint && netLoadHint.text.Contains("加载超时"), 20);
            yield return PairPicture("04e-loading-wait");
            yield return PairUntil("queue-server-returned-room", PairInWaitingRoom, 65);
            q.observedSeconds=Time.realtimeSinceStartupAsDouble-entered;
            q.reason=link.Room.reason;
            PairRequire(link.Room.slots.Where(s=>Taken(s)&&s.ai==0).All(s=>s.online),
                "queue-online-immediately-after-timeout");
            q.returnedAfterTimeout=q.reason.Contains("加载超时") && q.observedSeconds>=45 &&
                link.MatchId=="" && link.Pending==0 && link.Frame==null;
            PairRequire(q.returnedAfterTimeout,"queue-real-loading-timeout");
            if (!pairHost) link.HoldEntryForCheck(false);
            yield return PairPicture("04f-timeout-return");
            PairRequire(NetSend("me"),"queue-reread-account");
            yield return PairUntil("queue-account-response",()=>!link.Busy && !link.LobbyDelayed);
            PairRequire(NetSend("history"),"queue-read-history");
            yield return PairUntil("queue-history-response",()=>!link.Busy && !link.LobbyDelayed);
            q.games=link.Player.games;
            q.history=link.History.Length;
            PairRequire(q.games==0 && q.history==0 && !netDanger && PairInWaitingRoom(),"queue-no-result-or-reservation");
            WriteQueueSignal(Path.Combine(gate,pair.client+".json"),JsonUtility.ToJson(q,true));
            yield return PairSync("queue-both-verified");
        }
    }
}
#endif
