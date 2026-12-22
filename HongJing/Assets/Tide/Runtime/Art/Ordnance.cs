using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    // Geometry is shared by all rounds. Forward is +Z, tip at the origin.
    // Use the same painted, lit faces as the vehicles carrying these rounds.
    internal static class Ordnance
    {
        internal static Mesh Model(bool missile)
        {
            var hull=new Hull();
            Color steel=C(0x637586,SteelFinish),ivory=C(0xf5f1dc),brass=C(0xf4a739,SteelFinish),ceramic=C(0x202e40);
            void Ring(float from,float to,float radius,float end,Color color,bool cap=false)
                =>hull.Tube(V.forward*from,V.forward*to,radius,color,10,end/radius,cap,to==0);
            if(missile)
            {
                // Recessed engine, contrasting live band and two-stage ogive.
                Ring(-1,-.91f,.060f,.054f,steel,true);
                Ring(-.91f,-.83f,.054f,.069f,ceramic);
                Ring(-.83f,-.38f,.069f,.069f,ivory);
                Ring(-.38f,-.30f,.069f,.069f,brass);
                Ring(-.30f,-.218f,.069f,.069f,ivory);
                Ring(-.218f,-.192f,.069f,.069f,steel);
                Ring(-.192f,-.083f,.069f,.048f,C(0xcc4b2c));
                Ring(-.083f,0,.048f,.009f,ceramic);
                for(int i=0;i<4;i++)
                {
                    hull.Rotation=Quaternion.AngleAxis(45+90*i,V.forward);
                    Fin(hull,-.94f,-.590f,.168f,steel);
                    Fin(hull,-.458f,-.302f,.102f,ceramic);
                }
            }
            else
            {
                // The cartridge stays in the breech. Show just the shell,
                // copper driving band, penetrator and incandescent tracer.
                Ring(-1,-.894f,.111f,.156f,C(0xff7624),true);
                Ring(-.894f,-.768f,.156f,.146f,brass);
                Ring(-.768f,-.355f,.146f,.146f,steel);
                Ring(-.355f,-.290f,.146f,.142f,brass);
                Ring(-.290f,-.109f,.142f,.087f,ivory);
                Ring(-.109f,0,.087f,.012f,ceramic);
            }
            return hull.Finish(missile?"翼下 / 导弹":"主炮 / 曳光弹");
        }

        static void Fin(Hull h,float rear,float front,float span,Color edge)
        {
            float length=front-rear;
            var a=new V(.05f,-.009f,rear);
            var b=new V(span,-.005f,rear-.04f*length);
            var c=new V(span,-.005f,rear+.39f*length);
            var d=new V(.05f,-.009f,front);
            var root=V.up*.018f;
            var tip=V.up*.010f;
            h.Face(a,b,c,d,edge);
            h.Face(d+root,c+tip,b+tip,a+root,edge);
            h.Face(b,b+tip,c+tip,c,C(0xff9b30));
            h.Face(c,c+tip,d+root,d,edge);
            h.Face(a,a+root,b+tip,b,edge);
        }

        internal static V Rail(Kind kind,int side)
        {
            // The Glider has a nacelle inboard of the first mounting lug.
            // Leave room for both the swept fins and the extended main gear.
            if(kind==Kind.Tempest)return new V(side*.403f,-.147f,.249f);
            return kind==Kind.Wisp ? new V(side*.361f,-.085f,.169f) : new V(side*.610f,-.138f,.175f);
        }

        internal static float AirframeScale(Kind k)=>k==Kind.Tempest?.779f:k==Kind.Wisp||k==Kind.Drone?.891f:.856f;

        internal static Mesh Pylon()
        {
            var h=new Hull();
            h.Pod(0,0,0,1,.23f,1,C(0x293947,SteelFinish),1);
            h.Pod(0,.21f,0,.56f,.79f,.63f,C(0x667783,SteelFinish),1.25f,lean:-.061f);
            return h.Finish("翼下 / 发射架");
        }

        internal static V PylonBase(Kind kind,V rail)
        {
            float length=Length(kind,0);
            return rail+new V(0,.061f,-.579f)*length;
        }

        internal static V PylonSize(Kind kind,V mount)
        {
            float length=Length(kind,0);
            float socket=kind==Kind.Glider?-.049f:-.011f;
            return new V(.082f*length,socket-mount.y,.405f*length);
        }

        // Only the next two rack positions are visible. Never reconstruct
        // hidden ammunition, and leave the just-fired side clear until reset.
        internal static bool Loaded(int cargo,int side,int lastSide,float since)
            =>side!=lastSide ? cargo>0 : cargo>1&&since>=World.Hz*.28f;

        internal static bool HighArc(Kind k)=>k==Kind.Surge||k==Kind.Rook;
        internal static float Seconds(Kind k,float distance)
        {
            if(AirOps.FixedWing(k))return Mathf.Min(.39f,(k==Kind.Tempest?.231f:.164f)+distance*.023f);
            if(HighArc(k))return Mathf.Min(.56f,.206f+distance*.026f);
            return Mathf.Min(.252f,.104f+distance*.018f);
        }

        internal static float Length(Kind k,float pixel)
        {
            float actual=k==Kind.Tempest?.641f:k==Kind.Wisp?.421f:k==Kind.Glider?.514f:
                k==Kind.Bastion||HighArc(k)?.241f:.196f;
            return Mathf.Clamp(pixel*(AirOps.FixedWing(k)?15:7),actual,actual*1.42f);
        }

        internal static float FlightLength(Kind k,float pixel,float t)
        {
            float length=Length(k,pixel);
            return AirOps.FixedWing(k)&&t<.5f ? Mathf.SmoothStep(Length(k,0),length,(t-.22f)/.28f) : length;
        }

        internal static Quaternion Attitude(V axis,V wingUp,float t)
        {
            var up=V.Lerp(wingUp,V.up,(t-.12f)*3.5f);
            if(V.Cross(axis,up).sqrMagnitude<.001f)up=V.forward;
            return Quaternion.LookRotation(axis,up);
        }

        // The launch vector follows the banked airframe. The round clears
        // the rack before turning onto the last observed line of intercept.
        internal static V Position(Kind k,V a,V b,V course,float t)
        {
            if(t<=0)return a;
            if(t>=1)return b;
            float distance=(b-a).magnitude;
            if(!AirOps.FixedWing(k))
            {
                float height=HighArc(k)?Mathf.Min(2.25f,distance*.184f):Mathf.Min(.102f,distance*.012f);
                return V.LerpUnclamped(a,b,t)+V.up*(4*height*t*(1-t));
            }
            float u=t*(.54f+.46f*t),v=1-u;
            float reach=Mathf.Min(distance*.385f,k==Kind.Tempest?.73f:1.22f);
            var control=a+course*reach-V.up*(reach*.116f);
            var dive=V.LerpUnclamped(a,b,.69f)+V.up*Mathf.Min(.88f,Mathf.Max(0,a.y-b.y)*.265f);
            // Eject below the wing before pitching down. The drop blends
            // away before impact and does not change the selected endpoint.
            float drop=Mathf.SmoothStep(0,k==Kind.Tempest?.258f:.182f,t*4.8f)*v*v;
            return a*(v*v*v)+control*(3*v*v*u)+dive*(3*v*u*u)+b*(u*u*u)-V.up*drop;
        }

        internal static V Direction(Kind k,V a,V b,V course,float t)
        {
            var delta=Position(k,a,b,course,t+.01f)-Position(k,a,b,course,t-.01f);
            if(delta.sqrMagnitude<.00000001f)delta=b-a;
            var axis=delta.sqrMagnitude>.00000001f?delta.normalized:V.forward;
            if(AirOps.FixedWing(k)&&t<.42f)
            {
                var heading=V.LerpUnclamped(course,axis,Mathf.SmoothStep(0,1,(t-.12f)/.3f));
                if(heading.sqrMagnitude>.00000001f)return heading.normalized;
            }
            return axis;
        }
    }
}
