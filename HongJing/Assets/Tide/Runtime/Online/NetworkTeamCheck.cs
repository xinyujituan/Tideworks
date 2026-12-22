#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Tide.Net;
using Tide.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        [Serializable]
        sealed class TeamWatchProbe
        {
            public string room,match,node,loadRun="",cancelledMatch="";
            public int seat,seats,map,heldReady,secondMinute,frames,watchingFrames,leaks,guestOut,guestBack,completed,teamPing;
            public bool cancelledClean,restartClean;
            public int firstExit,allyMark,secondExit;
            public double interruption;
            public bool atHome,locked,menuChecked,located,rejoined,activeAlly,verified;
        }

        bool pairTeamWatch;

        // Verify the filtered stream throughout the third match.
        // Allies share sight and team pings, never production queues or balances.
        void PairInspectTeam(Snapshot view)
        {
            if (view.ended) return;
            var t=pair.teamWatch;
            t.frames++;
            if (view.seat!=t.seat || view.players.Length!=t.seats || Game==null || !Game.Network ||
                Game.Reveal || Game.Perspective!=t.seat || Game.Player!=null || Game.Simulation!=null)
            { t.leaks++; return; }
            var mine=view.players[t.seat];
            if (mine.eliminated) t.watchingFrames++;
            for(int i=0;i<view.players.Length;i++)
            {
                if(i==t.seat) continue;
                var p=view.players[i];
                if (p.credits!=0 || p.power!=0 || p.used!=0 || p.tech!=0 || p.units!=0 || p.buildings!=0 ||
                    p.gathered!=0 || p.spent!=0 || p.kills!=0 || p.losses!=0 || p.produced!=0 || p.lastSeq!=0) t.leaks++;
            }
            foreach(var e in view.Renderable())
            {
                if (e.owner<0 || e.owner==t.seat) continue;
                int cell=Rules.Snap(e.z)*Game.Map.width+Rules.Snap(e.x);
                bool enemy=view.players[e.owner].team!=mine.team;
                if (enemy && ((uint)cell>=view.fog.Length || view.fog[cell]!=2) ||
                    e.order!=Op.None || e.cargo!=0 || e.queue!=null && e.queue.Length>0 ||
                    e.dx!=0 || e.dz!=0 || e.blocked || e.repairing) t.leaks++;
            }
            foreach(var e in view.events)
            {
                if(e.kind!=EventKind.Ping) continue;
                if(e.owner==0 && t.teamPing==0) t.teamPing=e.tick;
                if(e.owner<0 || e.owner>=view.players.Length || view.players[e.owner].team!=mine.team) t.leaks++;
            }
        }

        IEnumerator PairEightCancel(TeamWatchProbe t)
        {
            // Hold only this QA guest at the normal lobby entry point. The
            // server, map budget, clocks, and all seven other seats are real.
            yield return PairUntil("eight-ready-to-hold",()=>ScreenPage==Page.Room && !link.Busy && !netRepaint &&
                MySlot?.ready==false && link.Room?.id==t.room && link.Room.phase=="waiting");
            if (!pairHost) link.HoldEntryForCheck(true);
            yield return PairPress("准备");
            yield return PairUntil("eight-first-ready",()=>!link.Busy && MySlot?.ready==true);
            if (pairHost)
            {
                yield return PairUntil("eight-all-ready",()=>link.Room.slots.All(s=>s.ready));
                yield return PairPress("开始对局");
            }
            yield return PairUntil("eight-held-loading",()=>ScreenPage==Page.Load && !link.Busy &&
                link.Room?.phase=="loading" && link.Room.id==t.room && link.Room.slots.Count(s=>s.progress==100)==7 &&
                link.Room.slots[1].progress==0 && netLoadSeats==8 && netProgress[1] && netProgress[1].text=="0 %" &&
                netProgress.All(p=>p) && netProgress.Count(p=>p.text=="已就绪")==7,45);
            t.cancelledMatch=link.Room.matchId;
            t.heldReady=link.Room.slots.Count(s=>s.progress==100);
            PairRequire(!string.IsNullOrEmpty(t.cancelledMatch) && link.Frame==null && !link.Presented &&
                Fleet.LoadingProgress(t.cancelledMatch,t.map)==(pairHost?100:0),"eight-fresh-blank-scene");
            PairLoadBrief("eight-held",8);
            yield return PairPicture("13a-eight-held");
            yield return PairSync("eight-both-held");
            if (!pairHost)
            {
                yield return PairPress("取消开局");
                PairRequire(ScreenPage==Page.Confirm && netConfirmed,"eight-cancel-confirmation");
                yield return PairPicture("13b-eight-confirm");
                yield return PairPress("确认");
            }
            yield return PairUntil("eight-cancel-back",()=>ScreenPage==Page.Room && !netConfirmed &&
                !link.Busy && !netRepaint && link.Room?.id==t.room && link.Room.phase=="waiting" &&
                link.Room.slots.Length==8 && link.Room.slots.All(Taken) && link.Room.slots.All(s=>s.progress==0) &&
                link.Room.slots.Take(2).All(s=>!s.ready) && string.IsNullOrEmpty(link.Room.matchId) &&
                string.IsNullOrEmpty(link.Room.nodeId) && string.IsNullOrEmpty(link.MatchId),25);
            if (!pairHost) link.HoldEntryForCheck(false);
            t.cancelledClean=Game==null && link.Frame==null && !link.Presented && link.Progress.Length==0 &&
                link.Pending==0 && !Fleet.LoadingFailed && Fleet.LoadingProgress(t.cancelledMatch,t.map)==0 &&
                link.Player.games==2 && link.History.Length==2 && link.Room.reason.Contains("取消");
            PairRequire(t.cancelledClean,"eight-preparation-and-visibility-cleared");
            yield return PairPicture("13c-eight-returned");
            yield return PairSync("eight-retry-same-room");
        }

        IEnumerator PairTeamGame()
        {
            const string key="TIDE_QA_LOAD_EIGHT";
            string run=Environment.GetEnvironmentVariable(key);
            bool eight=!string.IsNullOrEmpty(run);
            if (eight)
            {
                Environment.SetEnvironmentVariable(key,null);
                PairRequire(Guid.TryParseExact(run,"N",out _) && !pair.weak && !pair.crash && !PairExtended,
                    "eight-dedicated-pair");
            }
            bool treaty=pair.social&&!PairSnow;
            int seats=eight?8:4, map=eight?4:PairSnow?3:2;
            PairRequire(link.IsCheck && !link.Stored && Game==null && ScreenPage==Page.Lobby && link.Room==null &&
                link.Policy.maxAi>=1 && link.Policy.maps.Contains(map),"team-isolated-lobby");
            var t=pair.teamWatch=new TeamWatchProbe {seat=pairHost?0:1,seats=seats,map=map,loadRun=run??""};
            yield return PairSync("team-both-ready");
            if(pairHost)
            {
                PairClick("创建房间");
                PairClick("公开房");
                PairClick("地图预览");
                PairClick(MapData.Names[map]);
                PairRequire(netSettings.map==map&&netSettings.hidden&&!picker,"direct-team-map");
                if(treaty)yield return PairPress("自由结盟");
                yield return PairPress("开设房间");
                yield return PairUntil("team-private-map",()=>link.Host && !link.Busy && link.Room.hidden &&
                    link.Room.map==map && link.Room.limit==seats);
                for(int i=2;i<seats;i++)
                {
                    yield return PairRoomSeat(i);
                    PairClick("空位");
                    for(int n=0;n<8 && netPosition.team!=1;n++) PairClick((netPosition.team+1)+" 队");
                    yield return PairPress("保存席位");
                    yield return PairUntil("team-computer-"+i,()=>!link.Busy && netTab==HubTab.Room &&
                        link.Room.slots[i].ai==1 && link.Room.slots[i].team==1);
                }
                PairSignal("team-room",link.Room.id);
            }
            else
            {
                yield return PairUntil("team-invited",()=>File.Exists(PairFile("team-room")),60);
                PairClick("凭码加入");
                PairSet("room",File.ReadAllText(PairFile("team-room")));
                yield return PairPress("加入房间");
            }
            if(treaty)
            {
                yield return PairUntil("team-before-treaty",()=>!link.Busy&&!netRepaint&&link.Room?.freeAlliance==true&&
                    link.Room.slots.Length==seats&&link.Room.slots.All(Taken)&&MySlot?.slot==t.seat);
                yield return PairTreaty("13-treaty",false);
            }
            yield return PairUntil("team-lineup",()=>link.Room!=null && link.Room.hidden && !link.Busy &&
                link.Room.slots.Length==seats && link.Room.map==map && link.Room.slots.All(Taken) && MySlot?.slot==t.seat &&
                link.Room.slots.Take(2).All(s=>s.team==0 && s.ai==0) &&
                link.Room.slots.Skip(2).All(s=>s.team==1 && s.ai==1));
            t.room=link.Room.id;
            PairRequire(NetMatchMode(link.Room)==(eight?"2 对 6":"2 对 2"),"team-mode-matches-seats");
            if(PairSnow) PairRequire(!eight && link.Room.victory==TideLine.Mode &&
                NetLineTeams(link.Room),"line-humans-against-two-ai");
            yield return PairPicture("13-team-lineup");
            if(eight) yield return PairEightCancel(t);
            link.Received+=PairInspectTeam;
            yield return PairPress("准备");
            yield return PairUntil("team-ready",()=>!link.Busy && MySlot?.ready==true);
            if(pairHost)
            {
                yield return PairUntil("team-ready-together",()=>link.Room.slots.All(s=>s.ready));
                yield return PairPress("开始对局");
            }
            yield return PairUntil("team-loading-progress",()=>ScreenPage==Page.Board || Fleet.LoadingFailed ||
                ScreenPage==Page.Load && Fleet.LoadingProgress(link.MatchId,link.Room.map)>=14,55);
            PairLoadBrief("team",seats);
            if(eight)
            {
                t.restartClean=link.Room.id==t.room && link.MatchId!=t.cancelledMatch &&
                    link.MatchId==link.Room.matchId && netLoadMatch==link.MatchId &&
                    !link.Presented && link.Frame==null && Game==null &&
                    Fleet.LoadingProgress(t.cancelledMatch,t.map)==0 && Fleet.LoadingProgress(link.MatchId,t.map)>=14;
                PairRequire(t.restartClean,"eight-new-load-on-same-map");
            }
            yield return PairPicture("13-team-loading");
            yield return PairUntil("team-authoritative-start",()=>ScreenPage==Page.Board && Game!=null && Game.Network &&
                Game.Self==t.seat && Game.View.players.Length==seats && Game.View.tick>2 && !link.Recovering,60);
            t.node=link.Room.nodeId;
            t.match=link.MatchId;
            var core=Game.View.Renderable().FirstOrDefault(e=>e.kind==Kind.Core && e.owner==t.seat);
            t.atHome=core.id>0 && Vector2.Distance(Rig.Center,new Vector2(core.x,core.z))<4;
            PairRequire(t.atHome && t.match!="" && t.match!=pair.first && t.match!=pair.next &&
                Game.View.Renderable().Count(e=>e.kind==Kind.Core && e.owner>=0)==2 &&
                Game.View.Renderable().All(e=>e.owner<2),"team-home-and-fog");
            PairRequire(!watchRoster && income && energy && army && income.gameObject.activeInHierarchy &&
                energy.gameObject.activeInHierarchy && army.gameObject.activeInHierarchy,"team-active-economy-visible");
            if(treaty) PairRequire(link.Room.freeAlliance&&link.Alliances.Length==0&&
                Game.View.players[0].team==Game.View.players[1].team&&Game.View.players[2].team!=Game.Me.team,
                "teams-locked-after-mutual-consent");
            yield return PairPicture("13-team-opening");
            yield return PairSync("team-started");
            if (eight)
            {
                yield return PairUntil("eight-second-minute",()=>Game.View.tick>=110*World.Hz || Game.Over,165);
                t.secondMinute=Game.View.tick;
                PairRequire(!Game.Over && !Game.Me.eliminated && t.secondMinute>=110*World.Hz && t.leaks==0 &&
                    link.MatchId==t.match && t.match!=t.cancelledMatch,"eight-same-retry-battle");
                yield return PairPicture("13d-eight-minute");
                yield return PairSync("eight-before-surrender");
            }
            if (pairHost) yield return PairTeamHost(t);
            else yield return PairTeamGuest(t);

            yield return PairUntil("team-settled",()=>link.Final && link.Room.phase=="finished" &&
                ScreenPage==Page.Result && Game!=null && Game.Over,50);
            link.Received-=PairInspectTeam;
            t.completed=Game.View.tick;
            if(PairSnow) PairLineTeamEnd();
            PairRequire(t.completed==link.Room.ticks && Game.View.winner==1 && link.Room.winner==1 &&
                t.frames>=5 && t.leaks==0 && t.teamPing>0 && link.Rejected==0 && link.Pending==0,
                "team-one-official-result");
            yield return PairPicture("15-team-settlement");
            yield return PairSync("team-result-read");
            PairClick("返回大厅");
            yield return PairUntil("team-left",()=>link.Room==null && !link.Busy && ScreenPage==Page.Lobby);
            PairClick("个人战绩");
            yield return PairUntil("team-score",()=>link.Player.games==3 && link.History.Length==3 && !link.Busy);
            pair.games=link.Player.games;
            pair.wins=link.Player.wins;
            pair.losses=link.Player.losses;
            PairRequire(pair.wins==1 && pair.losses==2 && link.History.Count(h=>h.matchId==t.match &&
                h.result=="loss" && h.team==0 && h.winner==1 && h.ticks==t.completed)==1,"team-one-loss-each");
            if(eight) PairRequire(link.History.All(h=>h.matchId!=t.cancelledMatch),"eight-no-cancelled-history");
            PairRequire(NetSend("replay",new LobbyRequest{matchId=t.match}),"team-request-replay");
            yield return PairUntil("team-replay-loaded",()=>Game?.Player!=null);
            var human=Game.Record.actions.Where(a=>a.seat<2 && a.cmd!=null).ToArray();
            if(eight) PairRequire(Game.Record.config.map==map && Game.Record.config.seats.Length==8 &&
                Game.Record.config.seats.Take(2).All(s=>s.team==0 && s.ai==0) &&
                Game.Record.config.seats.Skip(2).All(s=>s.team==1 && s.ai==1),"eight-replay-seats");
            PairRequire(human.Length==3 && human[0].seat==1 && human[0].cmd.op==Op.Surrender &&
                human[1].seat==0 && human[1].cmd.op==Op.Ping &&
                human[2].seat==0 && human[2].cmd.op==Op.Surrender,"team-order-sequence");
            t.firstExit=human[0].tick;
            t.allyMark=human[1].tick;
            t.secondExit=human[2].tick;
            PairRequire(t.firstExit<t.allyMark && t.teamPing==t.allyMark &&
                t.allyMark<t.secondExit && t.secondExit==t.completed,"team-order-times");
            Game.Speed=8;
            yield return PairUntil("team-replay-result",()=>Game.Player.Finished && ScreenPage==Page.Result,eight?80:40);
            t.verified=Game.Player.Verified && Game.View.winner==1;
            PairRequire(t.verified,"team-replay-verified");
            if(PairSnow) PairLineTeamReplay(t.match);
            yield return PairPicture("15-team-replay");
            PairClick("返回战绩");
            yield return PairUntil("team-record-closed",()=>ScreenPage==Page.Profile && Game==null && !link.Busy);
            NetShow(HubTab.Browse);
        }

        IEnumerator PairTeamHost(TeamWatchProbe t)
        {
            yield return PairUntil("team-peer-watching",()=>Game.View.players[1].eliminated &&
                !Game.Me.eliminated && !Game.Over && File.Exists(PairFile("watcher-ready")),55);
            t.guestOut=Game.View.tick;
            var ping=new Cmd{op=Op.Ping,x=24,z=24};
            PairRequire(!Game.Spectating && Command.Submit(ping),"team-remaining-player-controls");
            yield return PairUntil("team-ping-ack",()=>link.Ack==ping.seq && link.Pending==0 && t.teamPing>0);
            yield return PairPicture("14-team-active-ally");
            yield return PairUntil("team-survived-return",()=>File.Exists(PairFile("watcher-back")),65);
            t.guestBack=Game.View.tick;
            t.activeAlly=t.guestBack>t.guestOut+45 && !Game.Spectating && !Game.Over &&
                link.Room.id==t.room && link.MatchId==t.match && link.Room.nodeId==t.node;
            PairRequire(t.activeAlly && !watchRoster && income && energy && army,"team-ally-kept-control");
            PairSurrender();
        }

        IEnumerator PairTeamGuest(TeamWatchProbe t)
        {
            bool VisibleButton(string name)=>ui.Base.GetComponentsInChildren<Button>().Any(b=>b.name=="Btn·"+name);
            bool OnlyRoster()=>!income && !energy && !army && watchRoster && watchRoster.gameObject.activeInHierarchy &&
                watchRoster.text=="第 1 队   ·   1 位队友仍在场";
            var original=Game;
            var post=Command;
            Command.Troops(false);
            Command.SetMode(Op.Ping);
            PairRequire(Command.HasMode && Command.Selected.Count>0,"team-active-before-surrender");
            PairSurrender();
            yield return PairUntil("team-entered-observation",()=>Game.WatchingTeam && Game.Spectating &&
                link.Pending==0 && ScreenPage==Page.Board && VisibleButton("定位队友"));
            t.guestOut=Game.View.tick;
            PairRequire(OnlyRoster(),"team-roster-replaces-economy");
            int orders=link.Submitted,ack=link.Ack,recoveries=link.Recoveries;
            t.locked=ack==1 && !Command.HasMode && Command.Selected.Count==0 &&
                !VisibleButton("建造") && !VisibleButton("结束观看") && !VisibleButton("生产") &&
                !Command.Submit(new Cmd{op=Op.Ping,x=13,z=13}) && link.Submitted==orders && link.Pending==0;
            PairRequire(t.locked,"team-observer-command-locked");
            yield return PairPress("定位队友");
            var allied=Game.View.Renderable().First(e=>e.owner==0 && e.kind==Kind.Core);
            t.located=Vector2.Distance(Rig.Center,new Vector2(allied.x,allied.z))<.1f;
            PairRequire(t.located && Game.Perspective==1 && !Game.Reveal,"team-follow-ally-without-reveal");
            Vector2 focus=Rig.Center;
            float lens=Rig.Size;
            PairRequire(StoreViewport(true),"team-observer-viewport-written");
            var memory=WatchFiles.ReadViewport(viewportPath);
            Rig.SetSize(Rig.MinSize,true);
            Rig.Seek(new Vector2(30,30),true);
            PairRequire(memory!=null && memory.Restore(Command) && Vector2.Distance(focus,Rig.Center)<.05f &&
                Mathf.Abs(lens-Rig.Size)<.05f && !Command.HasMode && Command.Selected.Count==0 &&
                Game.Perspective==t.seat && !Game.Reveal,"team-observer-viewport-only");
            yield return PairPicture("14-team-watch");
            yield return PairPress("暂回主菜单");
            PairRequire(ScreenPage==Page.Confirm && netConfirmed && question.Contains("个人战绩") &&
                !question.Contains("120"),"team-exit-explanation");
            yield return PairPress("取消");
            Open(Page.Pause);
            // The network row is added during the next NetworkFrame.
            yield return PairUntil("team-watch-menu",()=>ScreenPage==Page.Pause && VisibleButton("暂回主菜单"),6);
            t.menuChecked=!VisibleButton("投降") && VisibleButton("暂回主菜单");
            PairRequire(t.menuChecked,"team-no-second-surrender");
            yield return PairPress("继续对局");
            PairSignal("watcher-ready");
            yield return PairUntil("team-ally-ping-seen",()=>t.teamPing>t.guestOut && toast &&
                toast.gameObject.activeInHierarchy && message && message.text=="队友已标记位置");
            yield return PairPicture("14-team-mark");
            yield return PairUntil("team-clear-to-interrupt",()=>!link.Recovering &&
                !link.Busy && (!pair.weak || link.Requests%50!=0));
            double start=Time.realtimeSinceStartupAsDouble;
            link.InterruptCheck(5);
            yield return PairUntil("team-recovery-view",()=>link.Outage && netReconnect &&
                netReconnect.gameObject.activeInHierarchy && netRecoverySeat && netRecoveryBar &&
                netRecoverySeat.text.Contains("恢复队伍视野") && netRecoveryBar.sizeDelta.x<.01f,4);
            PairRequire(OnlyRoster() && !VisibleButton("暂离对局") &&
                netReconnect.GetComponentsInChildren<Button>().Any(b=>b.name=="Btn·暂回主菜单" && b.interactable),
                "team-recovery-roster-and-exit");
            yield return PairPicture("14-team-offline");
            yield return PairUntil("team-end-outage",()=>!link.Outage,10);
            t.interruption=Time.realtimeSinceStartupAsDouble-start;
            yield return PairUntil("team-authoritative-return",()=>link.Recoveries>recoveries &&
                !link.Recovering && !link.WaitingForControl && Game.WatchingTeam &&
                (!netReconnect || !netReconnect.gameObject.activeInHierarchy) && VisibleButton("定位队友"),35);
            t.guestBack=Game.View.tick;
            t.rejoined=Game==original && Command==post && Game.Self==t.seat && Game.Perspective==t.seat &&
                t.interruption>=4.99 && t.guestBack>t.guestOut+45 && ack==link.Ack && link.Submitted==orders &&
                link.Pending==0 && link.Room.id==t.room && link.Room.nodeId==t.node && link.MatchId==t.match &&
                !Command.Submit(new Cmd{op=Op.Surrender}) && link.Submitted==orders && t.watchingFrames>=2;
            PairRequire(t.rejoined,"team-still-watching-after-recovery");
            PairRequire(OnlyRoster(),"team-roster-after-recovery");
            if(PairSnow) PairLineTeamWatching();
            yield return PairPicture("14-team-resumed");
            PairSignal("watcher-back");
        }
    }
}
#endif
