#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using Tide.Sim;
namespace Tide.Client
{
    public sealed partial class TideGame
    {
        IEnumerator SeekBar(float to,bool cancel=false)
        {
            yield return LayoutReady();
            var bar=ui.Base.GetComponentInChildren<ReplayCursor>();
            if(!bar){Check(false,"replay bar exists");yield break;}
            var box=(RectTransform)bar.transform;
            var cam=bridge.renderMode==RenderMode.ScreenSpaceOverlay?null:bridge.worldCamera;
            Vector2 Pixel(float p)=>RectTransformUtility.WorldToScreenPoint(cam,box.TransformPoint(new Vector3(box.rect.xMin+box.rect.width*p,box.rect.center.y,0)));
            Vector2 start=Pixel(.26f);
            var data=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,position=start,pressPosition=start,pointerId=327};
            var ray=new List<RaycastResult>();
            EventSystem.current.RaycastAll(data,ray);
            if(ray.Count==0||ray[0].gameObject!=bar.gameObject)
            {Check(false,"replay pointer hit");yield break;}
            int origin=Game.View.tick;
            data.pointerCurrentRaycast=data.pointerPressRaycast=ray[0];
            data.pointerPress=ExecuteEvents.ExecuteHierarchy(ray[0].gameObject,data,ExecuteEvents.pointerDownHandler);
            data.position=Pixel(to);
            ExecuteEvents.Execute(bar.gameObject,data,ExecuteEvents.dragHandler);
            yield return null;
            Check(dragTick>=0&&review==null&&Game.View.tick==origin,"preview only until release");
            int tick=dragTick;
            if(cancel)data.position+=Vector2.up*(188*ui.Scale);
            ExecuteEvents.Execute(bar.gameObject,data,ExecuteEvents.pointerUpHandler);
            if(cancel)Check(dragTick<0&&review==null&&Game.View.tick==origin,"release away cancels scrub");
            else
            {
                Check(review!=null&&Mathf.Abs(tick-to*Game.Record.tick)<2,"seek submitted once");
                yield return new WaitUntil(()=>review==null);
                yield return null;
                Check(Game.View.tick==tick&&Game.Paused,"jump lands on requested tick "+tick);
            }
        }
        IEnumerator CheckPlayback()
        {
            int hash=Game.Simulation.StateHash();
            yield return PressUI("观看回放");
            if(Game.Player==null){Check(false,"replay opens");yield break;}
            Check(Game.Spectating&&Game.Reveal&&Game.Commands==0,"replay overview");
            yield return PressUI("暂停");
            int early=Game.View.tick;
            yield return new WaitForSecondsRealtime(.123f);
            Check(Game.Paused&&Game.View.tick==early,"pause freezes world time");
            yield return PressUI("全图视野");
            Check(!Game.Reveal&&Game.Self==0&&Game.View.seat==0&&
                !Game.View.Renderable().Any(e=>e.owner==1)&&Game.View.fog.Any(c=>c==0),"seat 1 fog and ownership");
            yield return PressUI("1 号视野");
            Check(Game.Self==1&&Game.View.seat==1&&!Game.View.Renderable().Any(e=>e.owner==0),"seat 2 private visibility");
            Check(Game.Submit(new Cmd{op=Op.Surrender})!=""&&Game.Commands==0,"replay commands disabled");
            yield return PressUI("1 ×");
            Check(Game.Speed==2,"replay speed");
            yield return PressUI("+10 秒");
            yield return new WaitUntil(()=>review==null);
            Check(Game.View.tick==early+200&&Game.Paused,"forward ten seconds");
            var check=new ReplayPlayer(Game.Record);
            while(check.World.Tick<early+200&&check.Step()){}
            Check(check.World.StateHash()==Game.Simulation.StateHash(),"seek equals sequential hash");
            yield return PressUI("−10 秒");
            yield return new WaitUntil(()=>review==null);
            Check(Game.View.tick==early&&Game.Self==1&&!Game.Reveal,"back ten seconds keeps seat");
            yield return SeekBar(.31f,true);
            yield return SeekBar(.326f);
            yield return Picture("04a-replay-seat",.121f);
            yield return PressUI("2 号视野");
            Check(Game.Reveal&&Game.Self==0&&Game.View.seat<0,"reveal all restores observer");
            yield return SeekBar(.996f);
            yield return Picture("04b-replay-scrub",.065f);
            yield return PressUI("播放");
            yield return new WaitUntil(()=>Game.Over);
            yield return null;
            Check(Game.Player.Verified&&Game.Simulation.StateHash()==hash&&ScreenPage==Page.Result,"scrubbed replay final hash");
        }
        void CheckHighSelection()
        {
            EntityState core=Owned(Kind.Core),guard=Owned(Kind.Guard);
            if(core.id==0||guard.id==0){Check(false,"initial core and patrol");return;}
            float roof=ModelYard.Roof(Kind.Core,Nations.Family(Game.Me.faction)==1,Fleet.Low);
            var high=Rig.Pixel(core.x,core.z,roof-.89f);
            var center=Rig.Pixel(guard.x,guard.z,Mathf.Clamp(1.083f+Rig.Size*.12f,1.28f,2.68f)*.159f);
            Check(Command.Pick(high,true)==core.id&&Command.Pick(high,false)==core.id,"core upper silhouette "+Game.Map.name);
            Check(Command.Pick(center,true)==guard.id&&Command.Pick(center,false)==guard.id,"distinct chassis pick "+Game.Map.name);
            foreach(var e in Game.View.Renderable())
            {
                if(e.owner!=Game.Self||e.kind!=Kind.Harvester&&e.kind!=Kind.Scout)continue;
                var p=Rig.Pixel(e.x,e.z,.33f);
                if(p.x<0||p.x>=Screen.width||p.y<0||p.y>=Screen.height)continue;
                Check(Command.Pick(p,true)==e.id,"small vehicle by base "+e.kind+" #"+e.id);
            }
        }
    }
}
#endif
