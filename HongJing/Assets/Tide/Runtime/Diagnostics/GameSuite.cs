#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Tide.Sim;
using Debug=UnityEngine.Debug;
namespace Tide.Client
{
    // Real standalone player. All tests stay under a GUID in Reports and never
    // read or overwrite a player save, account, local replay, or input preference.
    public sealed partial class TideGame
    {
        string checkSlot,checkStage;
        bool scripted;
        MixCheck testMixer;
        int extraSteps,misorders,missed,duplicateCharges;
        readonly List<double> feedbackMs=new List<double>(240);
        void LaunchSuite(string[] args,ref bool began)
        {
            int i=Array.IndexOf(args,"-tideResumeTest");
            bool gestures=Array.IndexOf(args,"-tideGestures")>=0;
            bool journey=Array.IndexOf(args,"-tideJourney")>=0;
            bool nations=Array.IndexOf(args,"-tideNations")>=0;
            bool atlas=Array.IndexOf(args,"-tideAtlas")>=0;
            bool frames=Array.IndexOf(args,"-tideFrames")>=0;
            bool devices=Array.IndexOf(args,"-tideDevices")>=0;
            bool movie=Array.IndexOf(args,"-tideReel")>=0;
            if(i<0&&!gestures&&!journey&&!devices&&!movie&&!frames&&!atlas&&!nations)return;
            began=true;
            int id=Array.IndexOf(args,"-tideSession");
            if(id<1||id+1>=args.Length||!Guid.TryParseExact(args[id+1],"N",out _))
            {Application.Quit(6);return;}
            checkStage=nations?"nations":atlas?"atlas":frames?"frames":movie?"reel":devices?"devices":gestures?"gestures":journey?"journey":i+1<args.Length?args[i+1]:"";
            if(checkStage!="display"&&checkStage!="seed"&&checkStage!="resume"&&checkStage!="gestures"&&checkStage!="journey"&&checkStage!="devices"&&checkStage!="nations"&&checkStage!="atlas"&&checkStage!="frames"&&checkStage!="reel"&&checkStage!="maneuvers"&&checkStage!="refinery"&&checkStage!="coast")
            {Application.Quit(6);return;}
            progressRoot=Path.Combine(Application.persistentDataPath,"Reports","suite-"+args[id+1]);
            report=Path.Combine(progressRoot,checkStage);
            if(Directory.Exists(report)||checkStage=="resume"&&!File.Exists(Path.Combine(progressRoot,"state.json")))
            {Application.Quit(6);return;}
            Directory.CreateDirectory(report);
            deadline=Time.realtimeSinceStartup+245;
            checking=scripted=true;
            if(journey&&Array.IndexOf(args,"-tideSound")>=0)
            {
                testMixer=mainCamera.gameObject.AddComponent<MixCheck>();
                testMixer.Prepare();
            }
            else if(!movie)Options.music=Options.sfx=0;
            Options.fps=60;
            if(Array.IndexOf(args,"-tideLarge")>=0){Options.font=1.12f;Options.scale=1.08f;}
            Options.quality=Array.IndexOf(args,"-tideLow")>=0?0:1;
            Options.mirror=Array.IndexOf(args,"-tideMirror")>=0;
            Options.avoidFold=Array.IndexOf(args,"-tideSeam")>=0;
            ui.CutoutPreview=Array.IndexOf(args,"-tideCutout")>=0;
            Configure();
            Options.Apply();
            Debug.Log("[TIDE-SUITE] "+report);
            Application.logMessageReceived+=CatchLog;
            File.WriteAllText(Path.Combine(report,"offline.log"),Application.version+"  "+World.RulesVersion+"  "+checkStage+"  "+
                Screen.width+"x"+Screen.height+" "+SystemInfo.graphicsDeviceName+"\n");
            StartCoroutine(TestFlow());
        }
        IEnumerator TestFlow()
        {
            Open(Page.Port);
            yield return null;
            if(checkStage=="nations")yield return CouncilChecks();
            else if(checkStage=="atlas")yield return Atlas();
            else if(checkStage=="frames")SeatFrameTests.Run(Check);
            else if(checkStage=="reel")yield return CaptureReel();
            else if(checkStage=="devices")yield return DeviceCheck();
            else if(checkStage=="display")yield return DisplayCheck();
            else if(checkStage=="gestures")yield return ExerciseGestures();
            else if(checkStage=="maneuvers")yield return ManeuverChecks();
            else if(checkStage=="refinery")yield return RefineryChecks();
            else if(checkStage=="coast")yield return CoastChecks();
            else if(checkStage=="journey")yield return Journey();
            else if(checkStage=="seed")yield return SaveSeed();
            else yield return ReadSeed();
            Check(sound.Loaded,"all music and sound bank clips loaded");
            if(testMixer)
            {
                sound.Report(report);
                Check(sound.Plays(Cue.Credit)>0&&sound.Plays(Cue.Anchor)>0&&sound.Plays(Cue.Ready)>0,"economy build and production cues");
                Check(sound.Plays(Cue.Breakup)>0&&sound.Plays(Cue.Pulse)+sound.Plays(Cue.Arc)>0,"local combat cues");
                Check(sound.Plays(Cue.Win)>0&&sound.Plays(Cue.Loss)>0,"both match stingers");
                Check(testMixer.SaveMix(report),"game stereo mix audible no invalid or clipped samples");
            }
            int clipped=File.Exists(Path.Combine(report,"clipping.txt"))?File.ReadAllLines(Path.Combine(report,"clipping.txt")).Length:0;
            feedbackMs.Sort();
            double P95()=>feedbackMs.Count==0?0:feedbackMs[Math.Max(0,(int)Math.Ceiling(feedbackMs.Count*.95)-1)];
            string summary="gestures="+extraSteps+" misorders="+misorders+" missed="+missed+" duplicates="+duplicateCharges+
                " clipped="+clipped+" feedbackMsP95="+P95().ToString("0.000")+" samples="+feedbackMs.Count;
            string outcome=(failed?"FAIL":"PASS")+" total="+assertions;
            File.AppendAllText(Path.Combine(report,"offline.log"),summary+"\n"+outcome+"\n");
            Debug.Log("[TIDE-SUITE-END] "+summary+" "+outcome);
            checking=false;
            yield return ExitCheck(failed?2:0);
        }

        IEnumerator PressUI(string name,Kind kind=Kind.None,int occurrence=0)
        {
            // Use the same raycaster, masks, button and canvas as the interactive game.
            yield return null;
            yield return new WaitForEndOfFrame();
            var button=ui.Base.GetComponentsInChildren<Button>().Where(x=>x.interactable&&
                (kind==Kind.None?x.name=="Btn·"+name:
                    x.GetComponentsInChildren<RawImage>().Any(pic=>pic.name==kind.ToString()))).Skip(occurrence).FirstOrDefault();
            if(!button)
            {
                var visible=string.Join(" | ",ui.Base.GetComponentsInChildren<Button>().Select(item=>item.name));
                Check(false,"button missing "+name+" "+kind+" in "+ScreenPage+" ["+visible+"]");
                yield return Picture("missing-"+name+"-"+kind,.034f);
                yield break;
            }
            var rect=(RectTransform)button.transform;
            var cam=bridge.renderMode==RenderMode.ScreenSpaceOverlay?null:bridge.worldCamera;
            var pos=RectTransformUtility.WorldToScreenPoint(cam,rect.TransformPoint(rect.rect.center));
            var system=EventSystem.current;
            var data=new PointerEventData(system){button=PointerEventData.InputButton.Left,position=pos,pressPosition=pos,
                clickCount=1,eligibleForClick=true};
            var hits=new List<RaycastResult>();
            system.RaycastAll(data,hits);
            var target=hits.Count==0?null:ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject);
            Check(target==button.gameObject,"UI "+name+" "+kind+" at "+pos+" actual "+(target?target.name:"-"));
            if(target!=button.gameObject)
            {
                yield return Picture("blocked-"+name+"-"+kind,.034f);
                yield break;
            }
            data.pointerCurrentRaycast=data.pointerPressRaycast=hits[0];
            system.SetSelectedGameObject(null,data);
            data.pointerPress=ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,data,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(data.pointerPress,data,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(data.pointerPress,data,ExecuteEvents.pointerClickHandler);
            yield return null;
        }
        [Serializable] sealed class ResumeFixture
        {
            public string slot;
            public int tick,hash,seq,spent,credits,queue,selected,focus,lesson;
            public float x,z,scale;
        }
        IEnumerator SaveSeed()
        {
            yield return PressUI("剧情战役");
            yield return PressUI("基础操作练习");
            Game.Speed=4;
            Check(Command.Submit(new Cmd{op=Op.Build,kind=Kind.Turbine,x=16,z=10}),"offline energy");
            Game.Speed=4;
            yield return WaitBuilt(Kind.Turbine);
            Check(Command.Submit(new Cmd{op=Op.Build,kind=Kind.Barracks,x=11,z=16}),"establish barracks");
            yield return WaitBuilt(Kind.Barracks);
            Check(Command.Submit(new Cmd{op=Op.Build,kind=Kind.Yard,x=11,z=6}),"offline production");
            yield return WaitBuilt(Kind.Yard);
            int workshop=Game.View.Renderable().First(e=>e.owner==0&&e.kind==Kind.Yard).id;
            Command.Select(workshop);
            for(int i=0;i<4;i++)Check(Command.Facility(Op.Train,Kind.Lancer),"local train "+i);
            Command.Order(Op.Rally,new Vector2(19,13));
            Command.Troops(false);Command.Group(1,true);
            Command.Order(Op.Move,new Vector2(24,17));
            Command.Order(Op.AttackMove,new Vector2(27,20),0,true);
            Rig.SetSize(7.7f,true);Rig.Seek(new Vector2(14.25f,13.75f),true);
            Open(Page.Pause);
            yield return PressUI("保存进度");
            checkSlot=activeSave;
            Check(File.Exists(checkSlot)&&new FileInfo(checkSlot).Length>100,"first complete checkpoint");
            yield return PressUI("继续对局");
            yield return new WaitUntil(()=>Game.View.tick>previousSaveTick+13);
            Open(Page.Pause);
            var f=new ResumeFixture{slot=Path.GetFileName(checkSlot),tick=Game.View.tick,hash=Game.Simulation.StateHash(),
                seq=Game.Me.lastSeq,spent=Game.Me.spent,credits=Game.Me.credits,queue=Game.View.Find(workshop).queue.Length,
                selected=Command.Selected.Count,focus=Command.Primary,x=Rig.Center.x,z=Rig.Center.y,scale=Rig.Size,lesson=lesson};
            Check(f.selected>0&&f.queue>0&&f.seq>0,"checkpoint active queue and group");
            File.WriteAllText(Path.Combine(progressRoot,"state.json"),JsonUtility.ToJson(f,true));
            yield return Picture("01-paused");
            yield return PressUI("保存并返回主菜单");
            Check(Game==null&&File.Exists(checkSlot)&&File.Exists(checkSlot+".prev"),"previous save preserved");
            yield return PressUI("继续作战");
            Check(ScreenPage==Page.Saves,"save list visible");
            yield return Picture("02-continue");
        }
        IEnumerator ReadSeed()
        {
            var f=JsonUtility.FromJson<ResumeFixture>(File.ReadAllText(Path.Combine(progressRoot,"state.json")));
            Check(Game==null&&ScreenPage==Page.Port,"fresh process");
            yield return PressUI("继续作战");
            yield return PressUI("继续作战");
            yield return new WaitUntil(()=>restoring==null);
            bool valid=Game!=null&&ScreenPage==Page.Board;
            Check(valid,"boot from validated save");if(!valid)yield break;
            // Stop advancing immediately on restoration so the saved tick is testable.
            Game.Paused=true;
            Check(Game.View.tick==f.tick&&Game.Simulation.StateHash()==f.hash,"same tick and hash");
            Check(Game.Me.lastSeq==f.seq&&Game.Me.spent==f.spent&&Game.Me.credits==f.credits,"same sequence and credits");
            Check(Game.View.Renderable().Any(e=>e.owner==0&&e.kind==Kind.Yard&&e.queue.Length==f.queue),"same queue");
            Check(Command.Primary==f.focus&&Command.Selected.Count==f.selected&&Command.Selected.SetEquals(Command.Groups[1]),"selection and group");
            Check(!Command.HasMode&&tutorial&&lesson==f.lesson&&Game.Speed==4,"no pending gesture and lesson retained");
            Check(Vector2.Distance(new Vector2(f.x,f.z),Rig.Center)<.01f&&Mathf.Abs(Rig.Size-f.scale)<.01f,"same camera");
            yield return Picture("03-restored");
            // Verify failover using a separate, deliberately incomplete copy in this test's own directory.
            string probe=Path.Combine(report,Path.GetFileName(activeSave));
            File.Copy(activeSave+".prev",probe+".prev");
            File.WriteAllBytes(probe,new byte[]{1,2,3});
            var backup=WatchFiles.Load(probe);
            Check(backup.backup&&backup.world.Tick<f.tick&&backup.world.Tick>0,"previous file fallback");
            var memo=new ChartMemory(Command);
            memo.selected=new[]{int.MaxValue};memo.groups[3].members=new[]{int.MaxValue};
            memo.Restore(Command);
            Check(Command.Selected.Count==0&&Command.Groups[3].Count==0,"invalid IDs discarded");
            Command.Group(1,false);
            Game.Paused=false;
            int before=Game.Me.produced;
            Command.Order(Op.Retreat);
            Check(Game.Me.lastSeq==f.seq+1,"next command sequence after restart");
            yield return new WaitUntil(()=>Game.Me.produced>before);
            Check(Game.Me.produced>before,"production continued");
            Command.Submit(new Cmd{op=Op.Surrender});
            yield return null;
            var replay=new ReplayPlayer(JsonUtility.FromJson<ReplayData>(JsonUtility.ToJson(Game.Simulation.Replay())));
            while(replay.Step()){}
            Check(replay.Verified,"continued replay verified");
            Check(WatchFiles.List(SaveDirectory,out int broken).Count==0&&broken==0,"completed save retired");
            yield return Picture("04-continued-end");
        }
    }
}
#endif
