using System.Collections.Generic;
using Tide.Sim;
using UnityEngine;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        // A short-lived preview of player input only. The actual active destination
        // is read separately from the authoritative visible state.
        struct Waypoint
        {
            public int seq;
            public Op op;
            public V point;
        }
        readonly Waypoint[] marks=new Waypoint[Catalog.CommandLimit+1];
        int waypoints,anchorId;
        float until;
        uint routeSelection;
        internal int PreviewPoints=>waypoints;
        internal void Refused(int seq)
        {
            for(int i=0;i<waypoints;i++)
            {
                if(marks[i].seq!=seq)continue;
                for(int j=i;j+1<waypoints;j++)marks[j]=marks[j+1];
                waypoints--;
                break;
            }
        }
        internal void MarkOrder(Cmd cmd)
        {
            if(cmd.op==Op.Stop||cmd.op==Op.Hold||cmd.op==Op.Retreat||cmd.op==Op.Scatter||(cmd.op==Op.Harvest&&cmd.target==0))
            {waypoints=0;return;}
            if(cmd.ids==null||cmd.ids.Length==0||cmd.op!=Op.Move&&cmd.op!=Op.AttackMove&&cmd.op!=Op.Patrol&&
               cmd.op!=Op.ForceFire&&cmd.op!=Op.Attack&&cmd.op!=Op.Follow&&cmd.op!=Op.Harvest)return;
            uint signature=(uint)cmd.ids.Length;
            foreach(int id in cmd.ids)signature^=unchecked((uint)id*0x9e3779b1u);
            if(!cmd.append||routeSelection!=signature||Time.unscaledTime>until)waypoints=0;
            routeSelection=signature;anchorId=cmd.ids[0];
            if(waypoints==marks.Length)
            {
                System.Array.Copy(marks,1,marks,0,marks.Length-1);
                waypoints--;
            }
            marks[waypoints++]=new Waypoint{seq=cmd.seq,op=cmd.op,point=new V(cmd.x,.122f,cmd.z)};
            until=Time.unscaledTime+(waypoints==1?1.76f:4.52f);
        }
        void PathHints(Snapshot view,int self,HashSet<int> selected,float px)
        {
            if(waypoints==0)return;
            float life=until-Time.unscaledTime;
            if(life<=0){waypoints=0;return;}
            if(!selected.Contains(anchorId))return;
            uint signature=(uint)selected.Count;
            foreach(int id in selected)signature^=unchecked((uint)id*0x9e3779b1u);
            if(signature!=routeSelection)return;
            var origin=view.Find(anchorId);
            if(origin.id==0||origin.owner!=self)return;
            V previous=new V(origin.x,.122f,origin.z);
            if(selected.Count>1)
            {
                float x=0,z=0;int n=0;
                foreach(var e in view.Renderable())
                    if(e.owner==self&&selected.Contains(e.id)){x+=e.x;z+=e.z;n++;}
                if(n>0)previous=new V(x/n,.122f,z/n);
            }
            float alpha=Mathf.Clamp01(life*2.41f);
            float dash=Mathf.Max(.576f,px*12f);
            V loopStart=previous;
            bool patrol=true;
            for(int i=0;i<waypoints;i++)
            {
                ref var mark=ref marks[i];
                patrol&=mark.op==Op.Patrol;
                Color tint=mark.op==Op.AttackMove||mark.op==Op.Attack||mark.op==Op.ForceFire?Danger:mark.op==Op.Harvest?Amber:Mint;
                V v=mark.point-previous;
                float len=v.magnitude;
                if(len>dash)
                {
                    V d=v/len;
                    V side=V.Cross(d,V.up);
                    int steps=Mathf.Min(120,(int)(len/dash));
                    for(int k=0;k<steps;k++)
                    {
                        float t=(k+Mathf.Repeat(Time.time*1.31f,1))/steps;
                        V begin=previous+d*(t*len);
                        fx.Beam(begin,begin+d*(len*.43f/steps),Mathf.Max(.043f,px*1.81f),Fade(tint,alpha*.84f));
                    }
                    V tip=mark.point-d*.107f;
                    float head=Mathf.Max(.264f,px*5.1f);
                    fx.Beam(tip,tip+(side*.63f-d)*head,Mathf.Max(.086f,px*2.83f),Fade(tint,alpha));
                    fx.Beam(tip,tip+(-side*.63f-d)*head,Mathf.Max(.086f,px*2.83f),Fade(tint,alpha));
                }
                markers.Ring(mark.point,Mathf.Max(.314f,px*6),Mathf.Max(px*2,.055f),Fade(tint,alpha),12,true);
                previous=mark.point;
            }
            if(patrol&&waypoints>1)
            {
                int segments=Mathf.Clamp(Mathf.CeilToInt((previous-loopStart).magnitude/dash),1,92);
                for(int i=0;i<segments;i++)
                    fx.Beam(V.Lerp(previous,loopStart,i/(float)segments),V.Lerp(previous,loopStart,(i+.46f)/segments),
                        Mathf.Max(.035f,px*1.42f),Fade(Mint,alpha*.49f));
            }
        }
    }
}
