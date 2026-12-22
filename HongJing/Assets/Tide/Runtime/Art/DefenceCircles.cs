using System.Collections.Generic;
using Tide.Sim;
using UnityEngine;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        // At most one overlay in the existing signal mesh. No collider,
        // new material, fog reveal or scan of the rest of the army.
        internal DefenceReach Coverage {get;private set;}
        void DrawCoverage(Snapshot frame,int self,HashSet<int> selected,Kind plan,Vector2 point,float pixel)
        {
            Coverage=default;
            if(HideSignals||!frame.UsesManeuvers||(uint)self>=(uint)frame.players.Length)return;
            bool preview=plan!=Kind.None;
            if(!preview)
            {
                if(selected.Count!=1)return;
                foreach(int id in selected)
                {
                    var f=frame.Find(id);
                    if(f.id==0||f.owner!=self||f.progress!=1000)return;
                    point=new Vector2(f.x,f.z);plan=f.kind;
                }
            }
            if(!DefenceReach.Shows(plan))return;
            var me=frame.players[self];
            var def=Catalog.Get(plan,me.faction,frame.UsesBarracks,frame.UsesNations);
            var info=Coverage=new DefenceReach(def,me,preview,frame.UsesTowerRange,frame.UsesOperations);
            var center=new V(point.x,.131f,point.y);
            int segments=Low?96:160;
            float band=pixel*(Low?2.9f:2.45f);
            Color radar=Accessible?C(0x85cdff):C(0x77edd9);
            fx.Ring(center,info.sight+band,band*1.76f,Fade(Ink,.54f),segments,true);
            fx.Ring(center,info.sight+band*.5f,band,Fade(radar,.88f),segments,true);
            if(info.range<=0)return;
            Color fire=info.powered?Amber:C(0xff8c70);
            float r=info.range;
            fx.Ring(center,r+band*1.12f,band*2.24f,Fade(Ink,.66f),segments);
            fx.Ring(center,r+band*.59f,band*1.18f,Fade(fire,.94f),segments);
            fx.Ring(center,r-band*.6f,band*2.49f,Fade(fire,.13f),segments);
            for(int i=0;i<16;i++)
            {
                var dir=new V(Mathf.Sin(i*Mathf.PI/8),0,Mathf.Cos(i*Mathf.PI/8));
                float length=band*((i&3)==0?5.4f:2.8f);
                fx.Beam(center+dir*(r-length),center+dir*r,band*.88f,Fade(fire,.96f));
            }
        }
    }
}
