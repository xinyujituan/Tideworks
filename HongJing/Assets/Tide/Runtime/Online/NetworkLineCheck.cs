#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Tide.Net;
using Tide.Sim;
using TMPro;
using UnityEngine;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        [Serializable]
        sealed class SnowTrial
        {
            public string run;
            public bool privateRoom,quick,rejectedMap,clean,empty,history,replay,watch,resumed,teamReplay;
            public int[] first,second,team;
            public int localScoreAtResume,hostScoreAtResume;
            public string lostRun;
            public int resultQueries,entryBefore,entryAfter,lastSeen,terminalTick;
            public bool isolatedReceipt,finalRecovered,retainedFog;
            public string firstCaption;
        }
        bool PairSnow => pair?.snow!=null;

        const string PairLongHost="雪汀镇北岸守备队第一海湾巡航小队";
        const string PairLongGuest="雪汀镇南岸守备队第二海湾巡航小队";
        IEnumerator PairSetLongNames()
        {
            const string flag="TIDE_QA_LONG_SEATS";
            var run=Environment.GetEnvironmentVariable(flag);
            if(string.IsNullOrEmpty(run))yield break;
            Environment.SetEnvironmentVariable(flag,null);
            PairRequire(link.IsCheck&&!link.Stored&&pairTeamWatch&&!pair.weak&&!pair.crash&&
                !PairExtended&&!pairReturning&&Guid.TryParseExact(run,"N",out _),"long-isolated-roster");
            pair.longNamesRun=run;
            string value=pairHost?PairLongHost:PairLongGuest;
            yield return PairUntil("long-outside-room",()=>!link.Busy&&link.Room==null&&ScreenPage==Page.Lobby);
            PairRequire(value.Length==16&&NetSend("rename",new LobbyRequest{name=value}),"long-real-profile");
            yield return PairUntil("long-name-confirmed",()=>!link.Busy&&link.Player.name==value);
        }

        void PairReadSnowOption()
        {
            // Only reached from the normal disposable pair harness, after
            // checking that the origin is loopback and /health reports test.
            const string key="TIDE_QA_LINE";
            string run=Environment.GetEnvironmentVariable(key);
            if(string.IsNullOrEmpty(run)) return;
            Environment.SetEnvironmentVariable(key,null);
            PairRequire(link.IsCheck && !link.Stored && Guid.TryParseExact(run,"N",out _) &&
                pair.social && !pair.crash && !PairExtended && !pairReturning &&
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TIDE_QA_LOAD_EIGHT")),
                "line-dedicated-test");
            pair.snow=new SnowTrial{run=run};
            string fault=Environment.GetEnvironmentVariable("TIDE_QA_LAST_FRAME");
            if(!string.IsNullOrEmpty(fault))
            {
                Environment.SetEnvironmentVariable("TIDE_QA_LAST_FRAME",null);
                PairRequire(Guid.TryParseExact(fault,"N",out _)&&fault!=run,"line-loss-test-only");
                pair.snow.lostRun=fault;
            }
        }

        bool PairLostResult=>PairSnow&&!string.IsNullOrEmpty(pair.snow.lostRun);
        Snapshot beforeReceipt;

        IEnumerator PairLoseLastFrame()
        {
            if(pairHost)
            {
                yield return PairUntil("peer-offline-before-end",()=>File.Exists(PairFile("terminal-offline")),30);
                yield break;
            }
            yield return PairUntil("last-exchange-ready",()=>!link.Busy&&link.Pending==0&&link.Stage=="running"&&
                Game?.Network==true&&!Game.Over&&Game.View==link.Frame);
            var trial=pair.snow;
            beforeReceipt=Game.View;
            trial.lastSeen=beforeReceipt.tick;
            trial.entryBefore=link.CheckedEntries;
            // Only copies are mutated. Exercises the client validator without
            // applying fabricated results or making any request to the server.
            bool Check(Action<Room> mutation)
            {
                var probe=JsonUtility.FromJson<Room>(JsonUtility.ToJson(link.Room));
                probe.phase="finished";probe.ticks=beforeReceipt.tick;
                mutation?.Invoke(probe);
                return link.SameResult(probe,pair.next,Game.Self,beforeReceipt);
            }
            trial.isolatedReceipt=Check(null)&&!Check(r=>r.id="")&&!Check(r=>r.matchId=pair.first)&&
                !Check(r=>r.phase="void")&&!Check(r=>r.phase="settling")&&!Check(r=>r.phase="waiting")&&
                !Check(r=>r.seed^=1)&&!Check(r=>r.map=0)&&!Check(r=>r.victory=0)&&
                !Check(r=>r.rules="1.0.0")&&!Check(r=>r.ticks--)&&
                !Check(r=>Array.Find(r.slots,s=>s.id==link.Player.id).id="")&&
                !Check(r=>Array.Find(r.slots,s=>s.id==link.Player.id).seat=0);
            PairRequire(trial.isolatedReceipt,"last-frame-refuses-unrelated-room-seat-and-rule");
            link.InterruptCheck(8);
            PairRequire(link.Outage&&link.MatchId==pair.next,"last-frame-offline");
            PairSignal("terminal-offline");
        }

        IEnumerator PairConfirmLastFrame()
        {
            var trial=pair.snow;
            trial.resultQueries=link.CheckedReceipts;
            trial.entryAfter=link.CheckedEntries;
            trial.terminalTick=Game.View.tick;
            trial.finalRecovered=link.RestoredResult;
            PairRequire(Game.Network&&Game.Player==null&&!Game.Reveal&&link.Room.id==pair.room&&
                link.MatchId==pair.next&&netMatch==pair.next&&Game.View.seat==pair.seat&&
                Game.View.tick==link.Room.ticks&&Game.View.winner==link.Room.winner,"last-frame-same-result");
            if(!pairHost)
            {
                trial.retainedFog=beforeReceipt.fog.SequenceEqual(Game.View.fog)&&
                    beforeReceipt.Renderable().Select(e=>e.id).SequenceEqual(Game.View.Renderable().Select(e=>e.id));
                PairRequire(trial.retainedFog&&trial.finalRecovered&&trial.resultQueries==1&&
                    trial.entryBefore==trial.entryAfter&&trial.terminalTick>=trial.lastSeen&&link.Pending==0&&
                    !link.Recovering,"last-frame-keeps-seat-fog-and-one-read");
            }
            yield return PairPicture("10b-final-receipt");
        }

        IEnumerator PairChooseSnow()
        {
            PairRequire(link.Room==null && !link.Stored && link.Policy.maxSeats>=4 &&
                link.Policy.maps.Contains(6) && NetKnownMap(6) && MapData.Names[6]=="雪汀镇" &&
                NetMaxSeats(6,TideLine.Mode,null)==2,"line-lobby-pool");
            // Press the same controls a player sees. Try an unsupported map
            // first and check for a local explanation before changing to snow.
            for(int i=0;i<3&&netNewVictory!=TideLine.Mode;i++)yield return PairPress(NetRuleCaption);
            PairRequire(netNewVictory==TideLine.Mode,"line-matching-goal");
            foreach(int i in new[]{1,6})
            {
                int before=netMapFilter;
                yield return PairPress(before<0?"全部地图":NetMapName(before));
                yield return PairPress(NetMapName(i));
                yield return PairUntil("line-map-filter-"+i,()=>!link.Busy && netMapFilter!=before &&
                    link.MapFilter==netMapFilter && netTab==HubTab.Browse);
                if(netMapFilter==1)
                {
                    yield return PairPress("快速匹配");
                    pair.snow.rejectedMap=netDanger && netStatus.Contains("不支持潮线争夺") &&
                        link.Room==null && ScreenPage==Page.Lobby;
                    PairRequire(pair.snow.rejectedMap,"line-no-silent-fallback");
                    yield return PairPicture("02g-unsupported-map");
                }
            }
            PairRequire(pair.snow.rejectedMap && netMapFilter==6 && link.MapFilter==6,"line-snow-selected");
            yield return PairPicture("02g-snow-map");
            yield return PairSync("line-both-snow");
        }

        void PairSnowRoom(bool quick)
        {
            var r=link.Room;
            PairRequire(r!=null && r.map==6 && r.limit==2 && r.victory==TideLine.Mode &&
                r.quick==quick && (quick || r.hidden) && r.slots.Length==2 && NetLineTeams(r) &&
                NetFrozen(r) && r.maps.SequenceEqual(link.Policy.maps) &&
                r.maxSeats==link.Policy.maxSeats && r.maxAi==link.Policy.maxAi &&
                NetMaxSeats(r.map,r.victory,r)==2 && NetAiLimit(r)==r.maxAi,
                quick ? "line-quick-room" : "line-private-room");
            if(quick) pair.snow.quick=true;
            else pair.snow.privateRoom=true;
        }

        void PairSnowClean(string key)
        {
            var r=link.Room;
            PairRequire(r.map==6 && r.victory==TideLine.Mode && string.IsNullOrEmpty(r.matchId) &&
                (r.scores==null || r.scores.Length==0) && r.slots.All(s=>s.progress==0) &&
                NetFinalScore(r)=="" && !link.Presented && link.Frame==null,"line-no-stale-"+key);
            pair.snow.clean=true;
        }

        static bool PairLineView(Snapshot v,int map) => v!=null && v.map==map && v.victory==TideLine.Mode &&
            v.scores?.Length==8 && v.nodes?.Length==TideLine.Count &&
            v.scores.All(n=>n>=0 && n<=TideLine.Goal);

        void PairSnowZero()
        {
            PairRequire(PairLineView(Game.View,6) && Game.View.scores.All(n=>n==0),"line-fresh-rematch");
            pair.snow.empty=true;
        }

        void PairOccupySnow()
        {
            var v=Game.View;
            PairRequire(PairLineView(v,6) && v.scores.All(n=>n==0),"line-public-initial-points");
            if(!pairHost)
            {
                Command.Order(Op.Ping,new Vector2(51,46));
                return;
            }
            // No world reference or hidden units. Use only the received view
            // and the public pump and beacon coordinates in that view.
            void Capture(Kind kind,int index)
            {
                var troop=v.Renderable().First(e=>e.owner==v.seat && e.kind==kind);
                var site=v.nodes[index];
                PairRequire(Command.Submit(new Cmd {op=Op.Move,ids=new[]{troop.id},x=site.x,z=site.z}),
                    "line-issue-"+index);
            }
            Capture(Kind.Guard,0);
            Capture(Kind.Scout,3);
        }

        IEnumerator PairSnowResume()
        {
            yield return PairUntil("line-reattached-to-scoring",()=>PairLineView(Game.View,6) &&
                Game.View.scores[0]>0 && Game.View.nodes[3].owner==0 && Game.View.nodes[3].linked,18);
            var trial=pair.snow;
            trial.hostScoreAtResume=Game.View.scores[0];
            trial.localScoreAtResume=Game.View.scores[MySlot.team];
            trial.resumed=Game.View.scores[1]==0 && link.MatchId==pair.first;
            PairRequire(trial.resumed,"line-resumed-same-objectives");
        }

        void PairSnowResult(bool first)
        {
            var v=Game.View;
            var r=link.Room;
            PairRequire(PairLineView(v,6) && v.ended && r.victory==TideLine.Mode &&
                r.scores!=null && r.scores.SequenceEqual(v.scores) &&
                NetFinalScore(r)==LineScore(v.scores,pair.seat,1-pair.seat) &&
                (first ? v.scores[0]>=pair.snow.hostScoreAtResume && v.scores[1]==0 :
                    v.scores.All(n=>n==0)),"line-score-in-settlement");
            if(first) pair.snow.first=v.scores.ToArray();
            else pair.snow.second=v.scores.ToArray();
        }

        IEnumerator PairSnowHistory()
        {
            yield return null;
            var captions=ui.Base.GetComponentsInChildren<TextMeshProUGUI>();
            foreach(var h in link.History)
            {
                var expected=h.matchId==pair.first ? pair.snow.first : pair.snow.second;
                string caption=LineScore(expected,pair.seat,1-pair.seat);
                PairRequire(h.victory==TideLine.Mode && h.map==6 && h.rules==pair.rules &&
                    h.team==pair.seat && h.teams.SequenceEqual(new[]{0,1}) && h.scores.SequenceEqual(expected) &&
                    !string.IsNullOrEmpty(caption) && NetRecordScore(h)==caption &&
                    captions.Any(c=>c.text==caption),"line-record-own-team-first");
                if(h.matchId==pair.first) pair.snow.firstCaption=caption;
            }
            pair.snow.history=captions.Count(c=>c.text==VictoryName(TideLine.Mode))==2 &&
                captions.Count(c=>c.text==NetMapName(6))==2;
            PairRequire(pair.snow.history,"line-wins-have-map-and-mode");
        }

        void PairSnowReplay()
        {
            pair.snow.replay=PairLineView(Game.View,6) && Game.View.scores.SequenceEqual(pair.snow.first) &&
                Game.Record.config.victory==TideLine.Mode && Game.Record.config.map==6;
            PairRequire(pair.snow.replay,"line-replay-same-public-score");
        }

        void PairLineTeamWatching()
        {
            pair.snow.watch=Game.WatchingTeam && !Game.Reveal && PairLineView(Game.View,3);
            PairRequire(pair.snow.watch,"line-observer-has-public-score");
        }

        void PairLineTeamEnd()
        {
            PairRequire(PairLineView(Game.View,3) && link.Room.scores.SequenceEqual(Game.View.scores),
                "line-team-terminal-score");
            pair.snow.team=Game.View.scores.ToArray();
        }

        void PairLineTeamReplay(string id)
        {
            var h=link.History.Single(entry=>entry.matchId==id);
            pair.snow.teamReplay=PairLineView(Game.View,3) && Game.View.scores.SequenceEqual(pair.snow.team) &&
                h.victory==TideLine.Mode && h.scores.SequenceEqual(pair.snow.team) &&
                h.map==3 && h.team==0 && h.teams.SequenceEqual(new[]{0,1});
            PairRequire(pair.snow.teamReplay,"line-team-history-and-replay");
        }
    }
}
#endif
