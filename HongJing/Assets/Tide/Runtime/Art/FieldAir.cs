using System;
using Tide.Sim;
using UnityEngine;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    public static partial class FieldKit3D
    {
        // Same spindle origins as Air/planes.py, relative to the airframe,
        // in model metres. Both assembly paths apply the 1/6 conversion once.
        internal static readonly V MainHub=new V(0,.135f,0)*14.2f;
        internal static readonly V TailHub=new V(.030f,.048f,-.497f)*14.2f;
        static readonly V Stand=V.up*2.7f;

        // Independent blade phases in formation, with integral turns per loop.
        internal static Quaternion MainSpin(float t,float phase)=>
            Quaternion.AngleAxis(phase+Mathf.Repeat(t,9)*680,V.up);
        internal static Quaternion TailSpin(float t,float phase)=>
            Quaternion.AngleAxis(phase-Mathf.Repeat(t,9)*1240,V.right);

        internal static void ShowAir(Kind k,Action<string,V,float> emit)
        {
            if(k!=Kind.Rotor){emit(Id(k,"Hull"),V.zero,0);return;}
            emit(Id(k,"Hull"),Stand,0);
            emit(Id(k,"Rotor"),Stand+MainHub,24);
            emit(Id(k,"Tail"),Stand+TailHub,0);
        }

        internal static void PoseAir(Kind k,Transform item,string name,V pos,float yaw,float time,bool live)
        {
            if(k!=Kind.Rotor)
            {
                item.localPosition=pos;
                item.localRotation=live
                    ?Quaternion.Euler(-4*Mathf.Sin(time*.986f),yaw,24*Mathf.Sin(time*.896f))
                    :Quaternion.Euler(0,yaw,0);
                return;
            }
            float wave=Mathf.Sin(time*1.714f);
            var frame=Quaternion.Euler((live?3.2f:1)*Mathf.Sin(time*1.197f),0,(live?5.8f:.83f)*wave);
            V centre=Stand/6;
            item.localPosition=centre+frame*(pos-centre)+V.up*(wave*.011f);
            if(name.EndsWith("_Rotor",StringComparison.Ordinal))frame*=MainSpin(time,yaw);
            else if(name.EndsWith("_Tail",StringComparison.Ordinal))frame*=TailSpin(time,yaw);
            item.localRotation=frame;
        }
    }
}
