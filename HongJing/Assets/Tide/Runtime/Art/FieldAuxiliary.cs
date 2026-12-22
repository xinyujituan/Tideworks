using System;
using Tide.Sim;
using UnityEngine;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    public static partial class FieldKit3D
    {
        // Same pivots as FieldWorks/auxiliary.py. The hinge and mast are
        // relative to the turntable, so their centres orbit with its yaw.
        internal static readonly V WeaverRing=new V(0,.298f,-.071f)*7.598f;
        internal static readonly V WeaverHinge=new V(0,.189f,.012f)*7.598f;
        internal static readonly V WeaverMast=new V(0,.237f,-.093f)*7.598f;
        internal static readonly V BedHinge=new V(0,.193f,-.483f)*8.1f;
        internal static readonly V LiftBase=new V(0,1.386f,.73f);
        internal static V LiftSpan(Quaternion tilt,float slide)=>
            BedHinge+V.forward*slide+tilt*new V(0,-.095f,3.34f)-LiftBase;

        internal static Quaternion WeaverPitch(float elevation)=>
            Quaternion.AngleAxis(45-Mathf.Clamp(elevation,0,45),V.right);

        // Actual mouth centres of the four barrels, in the raised donor pose.
        internal static V WeaverTip(int shot)=>(shot&3) switch
        {
            0=>new V(.1434f,.1949f,.1843f)*7.598f,
            1=>new V(-.1363f,.1988f,.1744f)*7.598f,
            2=>new V(.1859f,.1956f,.1801f)*7.598f,
            _=>new V(-.1759f,.1974f,.1770f)*7.598f
        };

        internal static void ShowAux(Kind k,Action<string,V,float> emit)
        {
            emit(Id(k,"Hull"),V.zero,0);
            if(k==Kind.Harvester)
            {
                emit(Id(k,"Bed"),BedHinge,0);
                emit(Id(k,"Lift"),LiftBase,180);
                return;
            }
            const float yaw=-10.5f;
            var ring=Quaternion.Euler(0,yaw,0);
            emit(Id(k,"Mount"),WeaverRing,yaw);
            emit(Id(k,"Pods"),WeaverRing+ring*WeaverHinge,yaw);
            emit(Id(k,"Radar"),WeaverRing+ring*WeaverMast,yaw);
        }

        internal static void PoseAux(Kind k,Transform item,string name,V pos,float yaw,float time,bool live)
        {
            var rotation=Quaternion.Euler(0,yaw,0);
            if(k==Kind.Harvester&&!name.EndsWith("_Hull",StringComparison.Ordinal))
            {
                float lift=live?Mathf.SmoothStep(0,1,(1-Mathf.Cos(time*1.45f))*.5f):0;
                rotation=Quaternion.AngleAxis(-27*lift,V.right);
                if(name.EndsWith("_Lift",StringComparison.Ordinal))
                {
                    V span=LiftSpan(rotation,0);
                    rotation=Quaternion.LookRotation(span);
                    item.localScale=new V(1,1,span.magnitude);
                }
            }
            else if(live&&!name.EndsWith("_Hull",StringComparison.Ordinal))
            {
                rotation=Quaternion.Euler(0,yaw+Mathf.Sin(time)*56,0);
                if(name.EndsWith("_Pods",StringComparison.Ordinal))
                {
                    pos=(WeaverRing+rotation*WeaverHinge)/6;
                    rotation*=WeaverPitch(22.5f+22.5f*Mathf.Cos(time*1.38f));
                }
                else if(name.EndsWith("_Radar",StringComparison.Ordinal))
                {
                    pos=(WeaverRing+rotation*WeaverMast)/6;
                    rotation*=Quaternion.AngleAxis(time*92,V.up);
                }
            }
            item.localPosition=pos;
            item.localRotation=rotation;
        }
    }

    public sealed partial class FleetRenderer
    {
        void FieldWeaver(ref Pose p,EntityState e,V pos,Quaternion facing,int team,float alpha,int tick,int lod)
        {
            const Kind k=Kind.Weaver;
            float size=VehicleScale,unit=size/6;
            var scale=V.one*size;
            var bearing=Quaternion.Euler(0,Mathf.LerpAngle(p.heading,p.toHeading,alpha),0);
            var mount=pos+facing*FieldKit3D.WeaverRing*unit;
            var pivot=mount+bearing*FieldKit3D.WeaverHinge*unit;
            var hub=mount+bearing*FieldKit3D.WeaverMast*unit;
            var aim=bearing*FieldKit3D.WeaverPitch(Mathf.Lerp(p.tilt,p.toTilt,alpha));
            var scan=bearing*Quaternion.AngleAxis(Mathf.Repeat((tick+alpha)*7.2f+e.id*37f,360),V.up);
            float travel=Mathf.LerpUnclamped(p.odo0,p.odo,alpha)*6/size;
            FieldPart(k,"Hull",lod,team,pos,facing,scale,travel:travel);
            EmptyRing(mount,facing,size);
            FieldPart(k,"Mount",lod,team,mount,bearing,scale,Loss.Weapon);
            FieldPart(k,"Pods",lod,team,pivot,aim,scale,Loss.Weapon);
            // Once the scanner has broken off, losing the turret on a later
            // hit must not eject the same scanner a second time.
            var scanner=(wear.gone&Loss.Fixture)!=0?Loss.Fixture:Loss.Weapon;
            FieldPart(k,"Radar",lod,team,hub,scan,scale,scanner);
            if(p.muzzleEvent>0)
            {
                if(effectIndex-p.muzzleEvent<effects.Length)
                {
                    ref var flash=ref effects[(p.muzzleEvent-1)%effects.Length];
                    if(flash.t==0&&flash.source==k&&flash.ray)
                        flash.a=pivot+aim*FieldKit3D.WeaverTip(e.lastAction)*unit;
                }
                p.muzzleEvent=0;
            }
        }
    }
}
