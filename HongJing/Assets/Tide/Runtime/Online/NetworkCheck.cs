#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tide.Net;
using Tide.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        [Serializable]
        sealed class PairHealth { public bool ok=false, test=false; public string role=""; }
        [Serializable]
        sealed class PairSummary
        {
            public bool passed, weak, sameBattle, verified, openingHidden, afterHidden, firstReturnFrameHidden;
            public string client, room, first, next, firstNode, returnNode, secondNode, version, rules;
            public bool nicknamePointer, nicknameSaved, crash, coldLogin, coldSeat, coldFog;
            public string longNamesRun;
            public bool longNamesShown;
            public bool social, friendAccepted, invitationJoined, roomAdjusted, hostTransferred, publicRoom, quickCancelled;
            public bool recoveryBanner, retryGuard, exitCancelled, orderHeld, recoveryCleared;
            public int quietAtCapture, recoveryAck, recoveryPending;
            public int coldBeforeTick, coldAfterTick, coldBeforeAck, coldAfterAck, checkpointPackets;
            public float savedViewSize, returnedViewSize, returnedViewLimit;
            public int[] savedSelection;
            public int returnedSelection;
            public bool survivingSelectionRestored;
            public int seat, games, wins, losses, firstWinner, nextWinner, firstTick, nextTick, beforeOutage, afterOutage;
            public int submitted, denied, recoveries, fullFrames, deltas, retries, discarded, drops, packets;
            public long uploaded, downloaded;
            public double interruptionSeconds, elapsed;
            public int p50, p95, max, truncatedLabels;
            public bool firstFrameAtHome;
            public int viewBuffers, viewsReused, viewCapacityPeak, journalPrefix, staleTail;
            public int checkedFrames, fogErrors, opponentEvents, openingEnemyCount, afterEnemyCount;
            public CycleReport cycles;
            public BatchCase production;
            public PendingIssue pendingIssue;
            public LongDisconnectProbe extended;
            public TeamWatchProbe teamWatch;
            public SnowTrial snow;
            public int buildSeq, buildAttempts, buildLost, buildRepeated, buildCost, spentDelta, balanceDelta, builtCount, replayBuilds;
            public int[] samples;
        }

        PairSummary pair;
        string pairRoot, pairPhase, pairRun;
        bool pairHost;
        double pairStart;
        int pairErrors;
        bool observedRecovery;

        // Inspect decoded authoritative data before it is used by map, effects,
        // sound and HUD. Visible opponents are legal during an engagement.
        // Their private statistics, queues and team-only pings are never legal.
        bool PairFog(Snapshot state)
        {
            if (state.players.Length!=2 || state.seat<0 || state.seat>1) return false;
            int opponent=1-state.seat;
            var p=state.players[opponent];
            if (p.credits!=0 || p.power!=0 || p.used!=0 || p.tech!=0 || p.units!=0 || p.buildings!=0 ||
                p.gathered!=0 || p.spent!=0 || p.kills!=0 || p.losses!=0 || p.produced!=0 || p.lastSeq!=0) return false;
            int width=MapData.Widths[state.map];
            foreach(var e in state.Renderable())
            {
                if(e.owner!=opponent)continue;
                int index=Rules.Snap(e.z)*width+Rules.Snap(e.x);
                if (index<0 || index>=state.fog.Length || state.fog[index]!=2 || e.order!=Op.None ||
                    e.cargo!=0 || e.queue!=null && e.queue.Length!=0 || e.dx!=0 || e.dz!=0) return false;
            }
            foreach(var entry in state.events)
            {
                if (entry.owner==opponent && entry.kind==EventKind.Ping) {pair.opponentEvents++;return false;}
            }
            return true;
        }

        void PairInspect(Snapshot state)
        {
            if(pair.checkedFrames==0&&!pairReturning&&Game!=null&&Game.Network&&Game.Self==state.seat)
            {
                var core=state.Renderable().FirstOrDefault(e=>e.kind==Kind.Core&&e.owner==state.seat);
                var centre=new Vector2(core.x,core.z);
                pair.firstFrameAtHome=core.id>0&&Vector2.Distance(Rig.Center,centre)<4&&
                    Vector2.Distance(Rig.Desired,centre)<4&&Rig.Size<=Rig.MaxSize+.001f;
            }
            for(int i=state.EntityCount;i<state.entities.Length;i++)
                if(state.entities[i].id!=0||state.entities[i].queue!=null)pair.staleTail++;
            if(state.ended)return;
            pair.checkedFrames++;
            bool valid=PairFog(state);
            if (!valid) pair.fogErrors++;
            if (pairReturning && !pairInspectedCold)
            {
                pairInspectedCold=true;
                pair.coldFog=valid && state.Renderable().All(e=>e.owner==state.seat || e.kind!=Kind.Core);
            }
            if (!pairHost && !observedRecovery && link.Recoveries>0 && link.MatchId==pair.first)
            {
                observedRecovery=true;
                pair.firstReturnFrameHidden=valid && state.Renderable().All(e=>e.owner==state.seat || e.kind!=Kind.Core);
            }
        }

        void PairHidden(bool opening)
        {
            var s=Game.View;
            int other=1-s.seat;
            int count=s.Renderable().Count(e=>e.owner==other);
            int x=Game.Map.spawnX[other], z=Game.Map.spawnZ[other];
            int cell=z*Game.Map.width+x;
            bool secret=PairFog(s) && s.fog[cell]==0 && s.Renderable().All(e=>e.owner!=other || e.kind!=Kind.Core);
            // Check actual minimap pixels, not just the input to the renderer.
            chart.Update(s,s.seat,Rig,Options.accessible,true);
            Color32 pixel=chart.Image.GetPixels32()[(2*z+1)*chart.Image.width+2*x+1];
            Color32 fog=Color.Lerp(Palette.Ink,Palette.Terrain(Game.Map.cells[cell],s.tideOpen),.19f);
            secret &= Math.Abs(pixel.r-fog.r)<=2 && Math.Abs(pixel.g-fog.g)<=2 && Math.Abs(pixel.b-fog.b)<=2;
            if (opening)
            {
                PairRequire(pair.firstFrameAtHome,"first-view-at-local-base");
                pair.openingEnemyCount=count;
                pair.openingHidden=secret && count==0;
                PairRequire(pair.openingHidden,"opening-fog-and-minimap");
            }
            else
            {
                pair.afterEnemyCount=count;
                pair.afterHidden=secret;
                PairRequire(secret && (pairHost || pair.firstReturnFrameHidden),"post-return-fog-and-minimap");
            }
        }

        IEnumerator PairBuildOnce()
        {
            // Ensure the command actually enters the request whose response is
            // dropped, even on a slow renderer. A single node request is in flight.
            if(pair.weak) yield return PairUntil("before-response-50",()=>link.Requests==49,35);
            var before=Game.Me;
            float x=pairHost?16:Game.Map.width-1-16;
            float z=pairHost?10:Game.Map.height-1-10;
            var cmd=new Cmd{op=Op.Build,kind=Kind.Turbine,x=x,z=z};
            PairRequire(Rules.CanBuild(Game.Map,Game.View,cmd.kind,x,z)=="" && Command.Submit(cmd),"real-build-issued");
            pair.buildSeq=cmd.seq;
            pair.buildCost=Catalog.Get(cmd.kind,before.faction).cost;
            yield return PairUntil("build-ack",()=>link.Pending==0 && link.Ack>=cmd.seq && Game.Me.lastSeq>=cmd.seq);
            var after=Game.Me;
            pair.spentDelta=after.spent-before.spent;
            pair.balanceDelta=before.credits+(after.gathered-before.gathered)-after.credits;
            pair.builtCount=Game.View.Renderable().Count(e=>e.owner==Game.Self && e.kind==Kind.Turbine &&
                Rules.Snap(e.x)==x && Rules.Snap(e.z)==z);
            pair.buildAttempts=link.CheckBuildAttempts;
            pair.buildLost=link.CheckBuildLost;
            pair.buildRepeated=link.CheckBuildRepeated;
            PairRequire(pair.buildSeq==link.CheckBuildSequence && pair.builtCount==1 &&
                pair.spentDelta==pair.buildCost && pair.balanceDelta==pair.buildCost && link.Rejected==0,
                "one-structure-one-charge");
            if (pair.weak) PairRequire(pair.buildLost==1 && pair.buildAttempts>=2 && pair.buildRepeated>=1,
                "same-build-sequence-retried");
            yield return PairPicture("05-build");
        }
        static string PairOption(string[] args,string key)
        {
            int index=Array.IndexOf(args,key);
            return index<0 || index+1==args.Length ? "" : args[index+1];
        }

        partial void LaunchNetworkCheck(ref bool began)
        {
            var args=Environment.GetCommandLineArgs();
            // A platform regression also uses a disposable loopback session,
            // but it owns the game scene until it returns to the library.
            if (link==null || !link.IsCheck || Array.IndexOf(args,"-tidePair")<0) return;
            began=true;
            string role=PairOption(args,"-tidePair");
            pairRun=PairOption(args,"-tidePairId");
            string raw=PairOption(args,"-tideLobby");
            if ((role!="host" && role!="guest") || !Guid.TryParseExact(pairRun,"N",out _) ||
                !SessionTransport.Origin(raw,true,out string local) || !link.Contact(local,false,false))
            {
                Debug.LogWarning("[TIDE-PAIR] 只支持隔离回环测试大厅、指定角色和本次验收编号。");
                Application.Quit(5);return;
            }
            pairRoot=Path.Combine(Application.persistentDataPath,"Reports","pair-"+pairRun);
            report=Path.Combine(pairRoot,role);
            bool crash=Array.IndexOf(args,"-tideCrash")>=0;
            bool weak=Array.IndexOf(args,"-tideWeak")>=0;
            batchScenario=Array.IndexOf(args,"-tideProduction")>=0;
            pairReturning=Array.IndexOf(args,"-tideRejoin")>=0;
            if (pairReturning != Directory.Exists(report) || pairReturning && (!crash || role!="guest" ||
                !File.Exists(PairFile("restart")) || File.Exists(Path.Combine(report,"pair.json"))))
            {Application.Quit(5);return;}
            Directory.CreateDirectory(report);
            link.Trace=new ExchangeTrace();
            pairHost=role=="host";
            pairStart=Time.realtimeSinceStartupAsDouble;
            netUrl=local;
            pair=new PairSummary {client=role,weak=weak,crash=crash,version=Online.Version,rules=World.RulesVersion};
            pair.social=Array.IndexOf(args,"-tideSocial")>=0;
            pairLongMode=PairOption(args,"-tideLongDisconnect");
            if (Array.IndexOf(args,"-tideLongDisconnect")>=0 &&
                (pairLongMode!="takeover" && pairLongMode!="surrender" || pairLongMode=="surrender" && crash))
            { Application.Quit(5); return; }
            pairPhase="health";
            pairTeamWatch=Array.IndexOf(args,"-tideTeamWatch")>=0;
            deadline=Time.realtimeSinceStartup+(PairExtended?535:340)+(pairTeamWatch?170:0);
            checking=true;
            // Opt-in hidden captures still run actual gameplay, real rendering and all HTTP code.
            Application.targetFrameRate=30;
            Application.logMessageReceived+=PairLogged;
            Debug.Log("[TIDE-PAIR] "+report);
            StartCoroutine(PairDrive(PairFlow()));
        }

        void PairLogged(string message,string stack,LogType type)
        {
            if (type==LogType.Exception || type==LogType.Error || type==LogType.Assert) pairErrors++;
        }

        IEnumerator PairDrive(IEnumerator flow)
        {
            var steps=new Stack<IEnumerator>();
            steps.Push(flow);
            bool valid=true;
            while(steps.Count>0)
            {
                bool more=false;
                object item=null;
                try
                {
                    var step=steps.Peek();
                    more=step.MoveNext();
                    if(more)item=step.Current;
                }
                catch(Exception) {valid=false;}
                if(!valid) break;
                if(!more) {steps.Pop();continue;}
                if(item is IEnumerator sub) {steps.Push(sub);continue;}
                yield return item;
            }
            checking=false;
            Application.logMessageReceived-=PairLogged;
            pair.passed=valid && pairErrors==0;
            PairCollect();
            File.WriteAllText(Path.Combine(report,"pair.json"),JsonUtility.ToJson(pair,true));
            PairLine((pair.passed?"PASS":"FAIL")+" stage="+pairPhase+" errors="+pairErrors+" screen="+ScreenPage+" ticks="+Game?.View.tick);
            Debug.Log("[TIDE-PAIR-END] "+(pair.passed?"PASS":"FAIL")+" "+pairPhase);
            yield return ExitCheck(pair.passed?0:2);
        }

        void PairLine(string s)
        {
            File.AppendAllText(Path.Combine(report,"events.log"),
                (Time.realtimeSinceStartupAsDouble-pairStart).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+"s "+s+"\n");
        }
        void PairRequire(bool value,string label)
        {
            pairPhase=label;
            if (!value) throw new InvalidOperationException();
            PairLine("OK "+label);
        }

        string PairFile(string name)=>Path.Combine(pairRoot,name+".txt");

        void PairSignal(string name,string value="ok")
        {
            var file=PairFile(name);
            File.WriteAllText(file+".tmp",value);
            File.Move(file+".tmp",file);
        }

        IEnumerator PairUntil(string stage,Func<bool> test,double timeout=38)
        {
            pairPhase=stage;
            double until=Time.realtimeSinceStartupAsDouble+timeout;
            while(!test())
            {
                if(Time.realtimeSinceStartupAsDouble>until) throw new TimeoutException();
                yield return null;
            }
            PairLine("OK "+stage);
        }

        void PairClick(string title)
        {
            pairPhase="button-"+title;
            var control=ui.Base.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name=="Btn·"+title && b.interactable);
            if(!control)throw new InvalidOperationException();
            control.onClick.Invoke();
        }
        void PairSet(string key,string value)
        {
            pairPhase="field-"+key;
            var inputField=ui.Base.GetComponentsInChildren<TMP_InputField>().First(f=>f.name=="Net·"+key);
            inputField.text=value;
        }

        IEnumerator PairPicture(string label)
        {
            pairPhase=label;
            yield return null;
            yield return new WaitForEndOfFrame();
            var image=CaptureFrame();
            if (!image) throw new InvalidOperationException();
            try
            {
                float lo=1,hi=0;
                for(int i=1;i<24;i++)for(int j=1;j<30;j++)
                {
                    float l=image.GetPixel(image.width*j/30,image.height*i/24).grayscale;
                    lo=Mathf.Min(l,lo);
                    hi=Mathf.Max(l,hi);
                }
                if(hi-lo<.16f)throw new InvalidOperationException();
                File.WriteAllBytes(Path.Combine(report,label+".png"),image.EncodeToPNG());
                int clipped=ui.Base.GetComponentsInChildren<TextMeshProUGUI>().Count(t=>t.isTextTruncated);
                pair.truncatedLabels+=clipped;
                PairLine("CAPTURE "+label+" truncated="+clipped);
            }
            finally {Destroy(image);}
        }

        IEnumerator PairFlow()
        {
            using (var probe=new SessionTransport(link.Origin,"/health",null,"",8192,12))
            {
                yield return PairUntil("test-lobby-only",()=>probe.Complete(),17);
                var state=probe.Read<PairHealth>();
                PairRequire(probe.Status==200 && state!=null && state.ok && state.test && state.role=="lobby","test-mode");
            }
            PairReadSnowOption();
            PairCycleOptIn();
            link.WeakCheck=pair.weak;
            link.Received+=PairInspect;
            Open(Page.Port);
            PairClick("联机大厅");
            if (pairReturning) yield return PairColdLogin();
            else yield return PairInitialMatch();
            yield return PairFinalRounds();
        }

        IEnumerator PairInitialMatch()
        {
            if (pair.social) yield return PairAccountFields();
            PairClick("新建账号");
            yield return PairPicture("01-register");
            PairSet("account",PairAccount);
            yield return PairType("nickname",pairHost?"甲队学员":"乙队学员");
            pair.nicknamePointer=true;
            PairSet("password",PairPassword());
            yield return PairPress("创建并登录");
            yield return PairUntil("registered",()=>link.SignedIn && ScreenPage==Page.Lobby && !link.Busy);
            PairRequire(!link.Stored && link.Player.games==0 && link.Player.name==(pairHost?"甲队学员":"乙队学员"),"new-isolated-player");
            PairRequire(link.Policy.serverVersion==Online.Version && link.Policy.rules==World.RulesVersion,"protocol-and-rules-handshake");
            yield return PairProfile();
            yield return PairPicture("02-lobby");
            if(pair.social)
            {
                yield return PairLobbyChecks();
                PairRequire(netFaction==(pairHost?4:11),"lobby-remembers-explicit-nation");
            }

            if (pairHost)
            {
                PairClick("创建房间");
                PairClick("公开房");
                int original=netSettings.map;
                if(!pair.social)
                {
                    const string title="北岸联合演习";
                    yield return PairType("title",title);
                    PairClick("选择地图");
                    yield return PairPicture("03-maps");
                    int alternative=link.Policy.maps.First(id=>id!=original&&NetKnownMap(id));
                    PairClick(MapData.Names[alternative]);
                    PairRequire(netSettings.map==alternative&&netSettings.hidden&&!picker,"private-map-choice");
                    PairClick("地图预览");
                    PairClick(MapData.Names[original]);
                    PairRequire(netSettings.name==title&&netSettings.hidden&&netSettings.map==original,"room-name-after-map-change");
                }
                if(PairExtended && netSettings.takeover==PairForfeit)
                    PairClick(netSettings.takeover?"电脑托管":"自动投降");
                yield return PairPicture("03-create");
                PairClick("开设房间");
                yield return PairUntil("private-room",()=>link.Room!=null && link.Room.hidden && link.Host && !link.Busy);
                PairSignal("room",link.Room.id);
            }
            else
            {
                yield return PairUntil("room-number",()=>File.Exists(PairFile("room")),65);
                string code=File.ReadAllText(PairFile("room"));
                PairRequire(code.Length==10 && code.All(Uri.IsHexDigit),"private-code");
                PairClick("凭码加入");
                PairSet("room",code);
                PairClick("加入房间");
            }
            yield return PairUntil("same-room",()=>link.Room!=null && link.Room.slots.Count(Taken)==2 && !link.Busy,65);
            pair.room=link.Room.id;
            if(PairSnow) PairSnowRoom(false);
            if(PairExtended) PairRequire(link.Room.takeover!=PairForfeit,"long-disconnect-agreed-policy");
            yield return PairPicture("04-room");
            yield return PairQueuedOpening();
            yield return PairStartGame(1);
            var match=Game;
            pair.first=link.MatchId;
            pair.firstNode=link.Room.nodeId;
            pair.seat=Game.Self;
            PairRequire(pair.seat==(pairHost?0:1) && Game.Simulation==null && link.Room.rules==pair.rules,"authoritative-seat");
            PairHidden(true);
            if(pair.social)
            {
                PairRequire(match.View.players[0].faction==4&&match.View.players[1].faction==11,"nation-authority");
                NetMyNation();
                PairRequire(ScreenPage==Page.Board&&previewCountry==null&&match==Game,"no-live-country-edit");
            }
            yield return PairBuildOnce();
            if(batchScenario)yield return PairProduction();
            var post=Command;
            post.Troops(false);
            PairRequire(post.Selected.Count>0,"troops-selected");
            post.Group(0,true);
            int moveTick=Game.View.tick;
            if(PairSnow) PairOccupySnow();
            else post.Order(Op.AttackMove,new Vector2(32,32));
            yield return PairUntil("move-ack",()=>link.Ack>pair.buildSeq && link.Pending==0 && Game.View.tick>=moveTick+60);
            PairRequire(link.Rejected==0 && link.DeltaFrames>0,"command-ack-and-delta");
            yield return PairPicture("06-field");
            PairSignal(pairHost?"host-ready":"guest-ready");
            yield return PairUntil("peer-ready",()=>File.Exists(PairFile(pairHost?"guest-ready":"host-ready")));
            int before=Game.View.tick;
            int ack=link.Ack;
            int recovered=link.Recoveries;
            pair.beforeOutage=before;
            if(!pairHost)
            {
                double start=Time.realtimeSinceStartupAsDouble;
                link.InterruptCheck(20);
                yield return PairUntil("reconnect-visible",()=>netSignal && netSignal.text.Contains("正在恢复")
                    && netReconnect && netReconnect.gameObject.activeInHierarchy && link.QuietSeconds>=2,6);
                pair.quietAtCapture=link.QuietSeconds;
                pair.recoveryAck=link.Ack;
                pair.recoveryPending=link.Pending;
                pair.recoveryBanner=netRecoverySeat && netRecoverySeat.text.Contains("秒后")
                    && netRecoveryBar && netRecoveryBar.sizeDelta.x>0 && netRecoveryBar.sizeDelta.x<308;
                PairRequire(pair.recoveryBanner,"seat-time-and-policy");
                yield return PairPicture("07-reconnecting");
                yield return PairPress("立即重试");
                pair.retryGuard=link.Outage && !netRecoveryRetry.interactable && link.WaitingForControl;
                PairRequire(pair.retryGuard,"no-bypass-or-double-refresh");
                yield return PairPress("暂离对局");
                PairRequire(ScreenPage==Page.Confirm && netConfirmed,"departure-confirm");
                yield return PairPicture("07-leave-check");
                yield return PairPress("取消");
                yield return PairUntil("departure-cancel",()=>ScreenPage==Page.Board &&
                    netReconnect && netReconnect.gameObject.activeInHierarchy,5);
                pair.exitCancelled=Game==match && Command==post && link.Outage && !netConfirmed;
                PairRequire(pair.exitCancelled,"cancel-retains-session");
                int sent=link.Submitted;
                pair.orderHeld=!Command.Submit(new Cmd{op=Op.Ping,x=22,z=23}) && link.Submitted==sent &&
                    link.Pending==pair.recoveryPending && link.Ack==pair.recoveryAck;
                PairRequire(pair.orderHeld,"no-order-while-offline");
                yield return PairUntil("outage-20-seconds",()=>!link.Outage,30);
                pair.interruptionSeconds=Time.realtimeSinceStartupAsDouble-start;
                yield return PairUntil("full-snapshot-resumed",()=>link.Recoveries>recovered && !link.Recovering && Game.View.tick>before+260,45);
                pair.recoveryCleared=!link.WaitingForControl && !netLastRecovery &&
                    (!netReconnect || !netReconnect.gameObject.activeInHierarchy);
                PairRequire(pair.recoveryCleared,"recovery-dismissed-after-frame");
                PairRequire(pair.interruptionSeconds>=19.99,"outage-measured");
                PairSignal("returned");
            }
            else
            {
                double giveUp=Time.realtimeSinceStartupAsDouble+78;
                int bursts=0;
                while(!File.Exists(PairFile("returned")))
                {
                    pairPhase="host-continued";
                    if(Time.realtimeSinceStartupAsDouble>giveUp)throw new TimeoutException();
                    // Measure an actual discarded response. Queuing a test ping before
                    // a scheduled drop can instead supersede the slow read.
                    bool sampledRead=pair.weak && link.Requests%50==0 &&
                        link.Dropped<link.Requests/50;
                    if(!sampledRead && !link.Recovering && !Game.Over)
                    {
                        Command.Order(Op.Ping,new Vector2(23+bursts%4,27));
                        bursts++;
                    }
                    if (bursts==6)
                    {
                        Rig.Seek(new Vector2(30,30),true);
                        yield return PairPicture("07-engagement");
                    }
                    yield return new WaitForSecondsRealtime(1f);
                }
                PairRequire(bursts>=6 && Game.View.tick>before+240,"host-advanced-while-peer-away");
            }

            pair.afterOutage=Game.View.tick;
            pair.returnNode=link.Room.nodeId;
            pair.sameBattle=Game==match && Command==post && link.MatchId==pair.first && Game.Self==pair.seat &&
                link.Room.nodeId==pair.firstNode && link.Room.id==pair.room;
            PairRequire(pair.sameBattle && link.Ack>=ack,"identity-and-sequence-retained");
            PairHidden(false);
            if(PairSnow) yield return PairSnowResume();
            Command.Order(Op.Ping,new Vector2(31,32));
            yield return PairUntil("post-rejoin-ack",()=>link.Pending==0 && link.Ack>ack);
            yield return PairPicture("08-resumed");
            PairSignal(pairHost?"host-synced":"guest-synced");
            yield return PairUntil("peer-resumed",()=>File.Exists(PairFile(pairHost?"guest-synced":"host-synced")));
            if(pair.cycles!=null)yield return PairRepeatCycle();
            if(PairExtended) yield return PairExtendedDisconnect();
            if (pair.crash) yield return PairCrashPoint();
        }

        IEnumerator PairFinalRounds()
        {
            if(!pairHost && !PairForfeit)PairSurrender();
            yield return PairUntil("first-receipt",()=>link.Final && ScreenPage==Page.Result && Game?.Over==true,45);
            pair.firstWinner=Game.View.winner;
            pair.firstTick=Game.View.tick;
            PairRequire(pair.firstWinner==0 && link.Room.phase=="finished","first-result");
            if(PairSnow) PairSnowResult(true);
            yield return PairPicture("09-settlement");
            PairSignal(pairHost?"host-first":"guest-first");
            yield return PairUntil("peer-settled",()=>File.Exists(PairFile(pairHost?"guest-first":"host-first")));
            if (pairHost) PairClick("原班再战");
            yield return PairUntil("same-lineup",()=>link.Room!=null && link.Room.id==pair.room &&
                link.Room.phase=="waiting" && ScreenPage==Page.Room && Game==null && !link.Busy);
            if(PairSnow) PairSnowClean("rematch");
            yield return PairPicture("10-rematch");
            yield return PairStartGame(2);
            pair.next=link.MatchId;
            pair.secondNode=link.Room.nodeId;
            PairRequire(pair.next!=pair.first && pair.next.Length>0 && Game.View.tick<200,"new-match");
            if(PairSnow) PairSnowZero();
            Command.Order(Op.Ping,new Vector2(16,19));
            yield return PairUntil("next-sequence",()=>link.Ack>=1 && link.Pending==0 && Game.View.tick>60);
            if (pair.weak)
                yield return PairUntil("lost-command-retried",()=>link.Repeats+pair.retries>0 && link.Dropped+pair.drops>0 && link.Pending==0,32);
            PairSignal(pairHost?"host-replayed":"guest-replayed");
            yield return PairUntil("peer-second-command",()=>File.Exists(PairFile(pairHost?"guest-replayed":"host-replayed")));
            if(PairLostResult)yield return PairLoseLastFrame();
            if(pairHost) PairSurrender();
            yield return PairUntil("second-receipt",()=>link.Final && ScreenPage==Page.Result && Game?.Over==true,65);
            pair.nextWinner=Game.View.winner;
            pair.nextTick=Game.View.tick;
            PairRequire(pair.nextWinner==1 && link.Room.phase=="finished","second-result");
            if(PairSnow) PairSnowResult(false);
            if(PairLostResult)yield return PairConfirmLastFrame();
            PairSignal(pairHost?"host-second":"guest-second");
            yield return PairUntil("peer-second-settled",()=>File.Exists(PairFile(pairHost?"guest-second":"host-second")));
            PairClick("返回大厅");
            yield return PairUntil("lobby-restored",()=>link.Room==null && ScreenPage==Page.Lobby && !link.Busy);
            PairClick("个人战绩");
            yield return PairUntil("two-results",()=>link.History.Length==2 && link.Player.games==2 && !link.Busy);
            if(pair.social)PairRequire(link.History.All(h=>h.faction==(pairHost?4:11)&&!h.freeAlliance),"history-nations");
            pair.games=link.Player.games;
            pair.wins=link.Player.wins;
            pair.losses=link.Player.losses;
            PairRequire(pair.wins==1 && pair.losses==1 && link.History.Count(h=>h.matchId==pair.first)==1 &&
                link.History.Count(h=>h.matchId==pair.next)==1,"one-score-each");
            if(PairSnow) yield return PairSnowHistory();
            yield return PairPicture("11-history");
            NetSend("replay",new LobbyRequest {matchId=pair.first});
            yield return PairUntil("first-replay-download",()=>Game!=null && Game.Player!=null);
            if(pair.social)PairRequire(Game.Record.config.seats[0].faction==4&&Game.Record.config.seats[1].faction==11,"replay-nations");
            pair.replayBuilds=Game.Record.actions.Count(a=>a.seat==pair.seat && a.cmd!=null &&
                a.cmd.seq==pair.buildSeq && a.cmd.op==Op.Build && a.cmd.kind==Kind.Turbine);
            PairRequire(pair.replayBuilds==1,"exactly-one-authoritative-build-action");
            // JsonUtility creates a zeroed inline BatchCase on a process restart.
            // The scenario is selected by the test driver, not by that object's presence.
            if(batchScenario)
            {
                PairRequire(pair.production!=null&&pair.production.orders==10,"batch-was-exercised");
                PairProductionReplay();
            }
            PairPendingReplay();
            if(pair.cycles!=null)PairCycleReplay();
            if(PairExtended) PairExtendedReplay();
            PairRequire(pair.checkedFrames>4 && pair.fogErrors==0 && pair.opponentEvents==0,"all-live-frames-filtered");
            PairRequire(link.Views.Reused>0 && pair.staleTail==0 &&
                link.Views.Created+link.Views.Reused>=link.FullFrames+link.DeltaFrames,"receive-buffers-reused-without-stale-tail");
            link.Received-=PairInspect;
            Game.Speed=8;
            yield return PairUntil("first-replay-finished",()=>Game.Player.Finished && ScreenPage==Page.Result,PairExtended?95:40);
            pair.verified=Game.Player.Verified && Game.View.winner==pair.firstWinner;
            PairRequire(pair.verified,"server-replay-verified");
            if(PairSnow) PairSnowReplay();
            yield return PairPicture("12-replay");
            PairRequire(link.Rejected==0 && link.FullFrames>=2 && link.DeltaFrames>0,"authoritative-exchange");
            PairRequire(!pair.weak || link.Dropped+pair.drops>=1 && link.Dropped==link.Requests/50,"response-loss-sampled");
            // Explicit logout of the temporary account. No session is persisted.
            PairClick("返回战绩");
            yield return PairUntil("online-replay-returned",()=>ScreenPage==Page.Profile&&Game==null&&!link.Busy&&link.History.Length==2);
            NetShow(HubTab.Browse);
            if (pairTeamWatch)
            {
                yield return PairSetLongNames();
                yield return PairTeamGame();
            }
            if(pair.social)
            {
                yield return PairPress("退出登录");
                yield return PairPress("确认");
            }
            else NetSend("logout");
            yield return PairUntil("logged-out",()=>!link.HasToken && ScreenPage==Page.Login);
            pairPhase="completed";
        }

        // Inspect the real controls used for this round. Never move focus, force
        // readiness, change the room or load a second texture for a QA capture.
        void PairLoadBrief(string key,int seats)
        {
            var room=link.Room;
            PairRequire(ScreenPage==Page.Load && room!=null && !link.RulesBlocked && !Fleet.LoadingFailed &&
                (room.phase=="loading" || room.phase=="countdown") && room.matchId==netLoadMatch &&
                room.slots.Count(Taken)==seats && netLoadSeats==seats,"brief-current-"+key);
            var captions=ui.Base.GetComponentsInChildren<TextMeshProUGUI>();
            bool Says(string value)=>captions.Any(c=>c.text==value);
            if(!string.IsNullOrEmpty(pair.longNamesRun)&&(key=="team"||key=="eight-held"))
            {
                pair.longNamesShown=room.slots[0].name==PairLongHost&&room.slots[1].name==PairLongGuest&&
                    Says(PairLongHost)&&Says(PairLongGuest)&&
                    captions.Any(c=>c.text.Contains(pairHost?"我 · 房主":"房主"));
                PairRequire(pair.longNamesShown,"long-real-names-and-roles-"+key);
            }
            var picture=ui.Base.GetComponentsInChildren<RawImage>()
                .FirstOrDefault(c=>c.texture && c.texture.name=="Survey"+room.map);
            PairRequire(picture && Says(MapData.Names[room.map]) && Says(Passage(room.map)) &&
                Says(NetMatchMode(room)) && Says(NetObjective(room)) &&
                Says("初始 "+room.credits+" 潮晶"),"brief-map-mode-rules-"+key);
            Rect Box(RectTransform t)=>new Rect(t.anchoredPosition.x,-t.anchoredPosition.y,t.sizeDelta.x,t.sizeDelta.y);
            bool Within(Rect bounds,Rect rect)=>rect.xMin>=bounds.xMin-.1f && rect.yMin>=bounds.yMin-.1f &&
                rect.xMax<=bounds.xMax+.1f && rect.yMax<=bounds.yMax+.1f;
            var safe=new Rect(0,0,W,H);
            var map=Box(picture.rectTransform);
            var blocks=ui.Base.GetComponentsInChildren<UnityEngine.UI.Image>().Where(g=>g.name=="LoadSeat")
                .Select(g=>Box(g.rectTransform)).ToArray();
            var buttons=ui.Base.GetComponentsInChildren<Button>();
            var refresh=buttons.FirstOrDefault(b=>b.name=="Btn·刷新状态");
            var cancel=buttons.FirstOrDefault(b=>b.name=="Btn·取消开局");
            PairRequire(blocks.Length==seats && Within(safe,map) && Mathf.Abs(map.width-map.height)<.1f &&
                refresh && cancel && cancel.interactable,"brief-map-buttons-"+key);
            var refreshBox=Box((RectTransform)refresh.transform);
            var cancelBox=Box((RectTransform)cancel.transform);
            var hint=Box(netLoadHint.rectTransform);
            var status=Box(netStatusText.rectTransform);
            bool clear=Within(safe,refreshBox) && Within(safe,cancelBox) && Within(safe,hint) && Within(safe,status) &&
                !refreshBox.Overlaps(cancelBox) && !map.Overlaps(refreshBox) && !map.Overlaps(cancelBox) &&
                !status.Overlaps(hint) && status.yMax<=refreshBox.yMin && status.yMax<=cancelBox.yMin && !ui.Split;
            int ready=0,local=-1;
            var slots=room.slots.Where(Taken).ToArray();
            for(int i=0;i<blocks.Length;i++)
            {
                Rect row=blocks[i],bar=Box(netBars[i]);
                var labels=captions.Where(c=>c.rectTransform.parent==ui.Base && !string.IsNullOrEmpty(c.text))
                    .Select(c=>Box(c.rectTransform)).Where(rect=>rect.Overlaps(row)).ToArray();
                clear &= Within(safe,row) && Within(row,bar) && Within(row,Box(netProgress[i].rectTransform)) &&
                    !row.Overlaps(map) && row.yMax<=hint.yMin && (i==0 || blocks[i-1].yMax<=row.yMin);
                for (int j=0;j<labels.Length;j++)
                {
                    clear &= Within(row,labels[j]) && (bar.width<.01f || !labels[j].Overlaps(bar));
                    for(int k=0;k<j;k++) clear &= !labels[k].Overlaps(labels[j]);
                }
                if (slots[i].ai==0 && slots[i].id==link.Player.id) local=i;
                if (netProgress[i].text=="已就绪") ready++;
            }
            PairRequire(clear && local>=0,"brief-safe-area-and-roster-"+key);
            int value=Fleet.LoadingProgress(link.MatchId,room.map);
            PairRequire(netProgress[local].text==(value==100?"已就绪":value+" %") &&
                Mathf.Abs(netBars[local].sizeDelta.x-netTrackWidth[local]*value/100f)<.05f &&
                netLoadCount.text=="已就绪  "+ready+" / "+seats,"brief-live-progress-"+key);
            PairLine("LOAD "+key+" map="+room.map+" seats="+seats+" ready="+ready+" local="+value+
                " layout="+(map.yMax<=blocks[0].yMin?"stacked":"columns"));
        }

        IEnumerator PairStartGame(int round)
        {
            PairClick("准备");
            yield return PairUntil("ready-"+round,()=>MySlot?.ready==true && !link.Busy);
            if(pairHost)
            {
                yield return PairUntil("all-ready-"+round,()=>link.Room.slots.Where(Taken).All(s=>s.ready));
                PairClick("开始对局");
            }
            yield return PairUntil("allocated-"+round,()=>ScreenPage==Page.Load || ScreenPage==Page.Board);
            if(ScreenPage==Page.Load) yield return PairPicture(round==1?"05-loading":"10-loading");
            if(round==1 && ScreenPage==Page.Load)
            {
                int Local()=>Fleet.LoadingProgress(link.MatchId,link.Room?.map??-1);
                yield return PairUntil("map-progress-"+round,()=>Local()>=14||ScreenPage==Page.Board||Fleet.LoadingFailed,38);
                PairRequire(!Fleet.LoadingFailed&&ScreenPage==Page.Load&&Local()>0,"map-generated-before-board");
                PairLoadBrief("first",2);
                if(Local()<100)yield return PairPicture("05-building-map");
                yield return PairUntil("countdown-"+round,()=>ScreenPage==Page.Board ||
                    netLoadMessage && netLoadMessage.text.Contains("即将开局"),45);
                if(ScreenPage==Page.Load)
                {
                    PairRequire(Local()==100,"countdown-requires-complete-map");
                    PairLoadBrief("countdown",2);
                    yield return PairPicture("05-countdown");
                }
            }
            yield return PairUntil("board-"+round,()=>ScreenPage==Page.Board && Game!=null && Game.Network && Game.View.tick>1,55);
        }

        void PairSurrender()
        {
            Open(Page.Pause);
            PairClick("投降");
            PairClick("确认");
        }
    }
}
#endif
