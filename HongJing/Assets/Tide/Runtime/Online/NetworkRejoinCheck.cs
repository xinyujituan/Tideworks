#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Tide.Client
{
    // Packaged-player checks only. Nothing in the report can authenticate a user.
    public sealed partial class TideGame
    {
        bool pairReturning, pairInspectedCold, pairCollected;
        string PairAccount => "qa_pair_"+pairRun.Substring(0,13)+(pairHost?"a":"b");
        string PairAlias => pairHost ? "验收甲队" : "验收乙队";

        string PairPassword()
        {
            if (pairHost || !pair.crash) return Guid.NewGuid().ToString("N");
            const string name="TIDE_QA_GUEST_PASS";
            string value=Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name,null);
            PairRequire(value!=null && value.Length==48 && value.All(Uri.IsHexDigit),"isolated-guest");
            return value;
        }

        // Exercise actual canvas ordering and active raycasters. The hidden
        // capture surface uses a world camera, the interactive player overlay
        // instead projects directly to screen coordinates.
        void PairPointer(GameObject control,string key)
        {
            var system=EventSystem.current;
            Canvas.ForceUpdateCanvases();
            var rect=(RectTransform)control.transform;
            Camera camera=bridge.renderMode==RenderMode.ScreenSpaceOverlay ? null : bridge.worldCamera;
            var pixel=RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center));
            var e=new PointerEventData(system) {button=PointerEventData.InputButton.Left,
                position=pixel,pressPosition=pixel,clickCount=1,eligibleForClick=true};
            var hits=new List<RaycastResult>();
            system.RaycastAll(e,hits);
            if (hits.Count==0 || ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject)!=control)
                PairLine("HIT "+key+" frame="+Time.frameCount+" depth="+control.GetComponent<Graphic>().depth+
                    " count="+hits.Count+" top="+(hits.Count>0?hits[0].gameObject.name:"none"));
            PairRequire(hits.Count>0 && ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject)==control,
                "pointer-hit-"+key);
            e.pointerCurrentRaycast=e.pointerPressRaycast=hits[0];
            // Match the input module's deselect-before-press sequence. Buttons
            // deliberately have keyboard navigation disabled on the game HUD.
            if (ExecuteEvents.GetEventHandler<ISelectHandler>(hits[0].gameObject)!=system.currentSelectedGameObject)
                system.SetSelectedGameObject(null,e);
            e.pointerPress=ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,e,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(e.pointerPress,e,ExecuteEvents.pointerUpHandler);
            PairRequire(ExecuteEvents.Execute(e.pointerPress,e,ExecuteEvents.pointerClickHandler),"left-click-"+key);
        }

        IEnumerator PairPress(string caption)
        {
            // A canvas just rebuilt by a lobby response has no draw depth
            // until the camera renders it. Pick the live object after layout.
            yield return null;
            yield return new WaitForEndOfFrame();
            var button=ui.Base.GetComponentsInChildren<Button>().First(b=>b.name=="Btn·"+caption && b.interactable);
            PairPointer(button.gameObject,caption);
        }

        IEnumerator PairType(string key,string value)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            var field=ui.Base.GetComponentsInChildren<TMP_InputField>().First(f=>f.name=="Net·"+key);
            PairPointer(field.gameObject,key);
            yield return PairUntil("focused-"+key,()=>field && field.isFocused &&
                EventSystem.current.currentSelectedGameObject==field.gameObject,5);
            if(field.text.Length!=0)
                field.ProcessEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.A,modifiers=EventModifiers.Control});
            // Send committed Unicode characters through TMP's keyboard path.
            // This does not alter the system clipboard, IME or physical mouse.
            foreach(char c in value)
                field.ProcessEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.None,character=c});
            field.ForceLabelUpdate();
            yield return null;
            PairRequire(field && field.text==value && field.isFocused,"keyboard-"+key);
        }

        IEnumerator PairProfile()
        {
            yield return PairPress("个人战绩");
            yield return PairUntil("profile-loaded",()=>ScreenPage==Page.Profile && !link.Busy && !netRepaint);
            yield return PairType("alias",PairAlias);
            yield return PairPicture("01-nickname");
            yield return PairPress("保存昵称");
            yield return PairUntil("rename-accepted",()=>link.Player?.name==PairAlias && !link.Busy && !netRepaint,10);
            PairRequire(NetSend("me"),"reread-player");
            yield return PairUntil("nickname-persisted",()=>!link.Busy && link.Player?.name==PairAlias,10);
            pair.nicknameSaved=true;
            yield return PairPress("返回大厅");
        }

        void PairCollect()
        {
            if(pairCollected)return;
            pairCollected=true;
            link.Trace?.Save(report,pairReturning);
            pair.submitted+=link.Submitted;
            pair.denied+=link.Rejected;
            pair.recoveries+=link.Recoveries;
            pair.fullFrames+=link.FullFrames;
            pair.deltas+=link.DeltaFrames;
            pair.retries+=link.Repeats;
            pair.discarded+=link.Discarded;
            pair.drops+=link.Dropped;
            pair.packets+=link.Requests;
            pair.viewBuffers+=link.Views.Created;
            pair.viewsReused+=link.Views.Reused;
            pair.viewCapacityPeak=Math.Max(pair.viewCapacityPeak,link.Views.CapacityPeak);
            pair.journalPrefix+=link.Views.JournalAdded;
            pair.uploaded+=link.SentBytes;
            pair.downloaded+=link.ReceivedBytes;
            pair.elapsed+=Time.realtimeSinceStartupAsDouble-pairStart;
            pair.samples=(pair.samples??Array.Empty<int>()).Concat(link.Latencies).ToArray();
            var sorted=pair.samples.OrderBy(n=>n).ToArray();
            if(sorted.Length==0)return;
            pair.p50=sorted[(sorted.Length-1)/2];
            pair.p95=sorted[(int)Math.Ceiling(sorted.Length*.95)-1];
            pair.max=sorted[sorted.Length-1];
        }

        IEnumerator PairCrashPoint()
        {
            if(pairHost)
            {
                yield return PairUntil("replacement-in-battle",()=>File.Exists(PairFile("reentered")),90);
                PairRequire(link.MatchId==pair.first && Game.Network && !Game.Over && Game.View.tick>pair.afterOutage,
                    "host-still-playing");
                PairSignal("peer-confirmed");
                yield break;
            }
            Command.Troops(false);
            // Combat units can perish during the outage. Include a live
            // harvester so selection restoration still has an observable survivor.
            var anchor=Game.View.Renderable().FirstOrDefault(e=>e.owner==Game.Self&&e.kind==Tide.Sim.Kind.Harvester);
            if(anchor.id>0)Command.Select(anchor.id,true);
            Command.Group(2,true);
            PairLine("checkpoint members="+Command.Selected.Count+" anchor="+anchor.id);
            Rig.SetSize(7.125f,true);
            Rig.Seek(new Vector2(42.75f,49.25f),true);
            PairRequire(Command.Selected.Count>0&&Command.Groups[2].Count==Command.Selected.Count&&StoreViewport(true),
                "checkpoint-camera-and-group");
            pair.coldBeforeTick=Game.View.tick;
            pair.coldBeforeAck=link.Ack;
            PairRequire(pairErrors==0 && pair.coldBeforeAck>0 && !link.Busy && link.Pending==0 &&
                !link.Stored && !Game.Over,"crash-point");
            yield return PairPendingFlight();
            pair.savedViewSize=Rig.Size;
            pair.savedSelection=Command.Selected.OrderBy(id=>id).ToArray();
            PairCollect();
            pair.checkpointPackets=pair.packets;
            // Only public IDs, counters and latency samples. Neither the session
            // nor any gameplay state crosses the process boundary.
            PairSignal("restart",JsonUtility.ToJson(pair));
            pairPhase="waiting-for-launcher-stop";
            yield return new WaitForSecondsRealtime(45);
            throw new TimeoutException();
        }

        IEnumerator PairColdLogin()
        {
            var previous=JsonUtility.FromJson<PairSummary>(File.ReadAllText(PairFile("restart")));
            PairRequire(previous!=null && previous.client=="guest" && previous.crash && previous.weak==pair.weak && previous.social==pair.social &&
                previous.version==pair.version && previous.rules==pair.rules && previous.sameBattle &&
                previous.coldBeforeTick>0 && previous.coldBeforeAck>0 && previous.seat==1 &&
                previous.fogErrors==0 && !previous.passed && !link.HasToken && Game==null,"fresh-process");
            // Unity inline JSON turns null nested reports into empty objects.
            // Both optional trials explicitly forbid a process replacement.
            // Reject a real conflicting marker, then discard only the empty
            // placeholders. Keep the paid order and the saved camera untouched.
            PairRequire(string.IsNullOrEmpty(previous.snow?.run)&&
                string.IsNullOrEmpty(previous.cycles?.run),"cold-exclusive-probes");
            previous.snow=null;
            previous.cycles=null;
            pair=previous;
            PairSet("account",PairAccount);
            PairSet("password",PairPassword());
            yield return PairPress("进入大厅");
            yield return PairUntil("new-login",()=>link.SignedIn && !link.Busy && link.Room!=null,20);
            pair.coldLogin=link.Player.account==PairAccount && link.Player.name==PairAlias &&
                !link.Stored && link.Room.id==pair.room && link.Room.matchId==pair.first &&
                link.Room.nodeId==pair.firstNode && link.Room.rules==pair.rules && MySlot?.seat==pair.seat;
            PairRequire(pair.coldLogin,"login-original-account-room-and-node");
            yield return PairUntil("cold-snapshot",()=>Game!=null && Game.Network && ScreenPage==Page.Board &&
                link.FullFrames>=1 && Game.View.tick>pair.coldBeforeTick,25);
            pair.coldAfterTick=Game.View.tick;
            pair.coldSeat=pair.coldFog && link.Ack>=pair.coldBeforeAck && Game.Self==pair.seat &&
                Game.Simulation==null && link.MatchId==pair.first && !link.Recovering;
            PairRequire(pair.coldSeat,"cold-seat-first-frame-and-sequence");
            // Older builds used a fixed 7.125 checkpoint without serializing
            // the size. The current camera may be narrower on an ultrawide display.
            float expectedSize=Mathf.Clamp(pair.savedViewSize>0 ? pair.savedViewSize : 7.125f,Rig.MinSize,Rig.MaxSize);
            pair.returnedViewLimit=Rig.MaxSize;
            pair.returnedViewSize=Rig.Size;
            pair.returnedSelection=Command.Selected.Count;
            if(pair.savedSelection!=null && pair.savedSelection.Length>0)
            {
                var live=pair.savedSelection.Where(id=>{
                    var e=Game.View.Find(id);
                    return e.id>0 && e.owner==pair.seat;
                });
                pair.survivingSelectionRestored=Command.Selected.SetEquals(live);
                PairRequire(pair.survivingSelectionRestored,"cold-all-surviving-members-restored");
            }
            PairRequire(viewReturned && Vector2.Distance(Rig.Center,new Vector2(42.75f,49.25f))<.05f &&
                Mathf.Abs(Rig.Size-expectedSize)<.05f && Command.Selected.Count>0 &&
                Command.Selected.SetEquals(Command.Groups[2]) &&
                Command.Selected.All(id=>Game.View.Find(id).owner==Game.Self) && !Command.HasMode,
                "cold-viewport-local-selection-and-groups");
            PairHidden(false);
            yield return PairPendingArrival();
            Command.Order(Tide.Sim.Op.Ping,new Vector2(29,31));
            yield return PairUntil("cold-command-accepted",()=>link.Pending==0 && link.Ack>pair.coldBeforeAck && link.DeltaFrames>0);
            pair.coldAfterAck=link.Ack;
            PairRequire(link.Rejected==0 && pair.coldAfterAck==pair.coldBeforeAck+(PairPendingEnabled?2:1),"next-command-sequence");
            yield return PairPicture("08-relaunched");
            PairSignal("reentered");
            yield return PairUntil("peer-confirmed-reentry",()=>File.Exists(PairFile("peer-confirmed")),18);
        }
    }
}
#endif
