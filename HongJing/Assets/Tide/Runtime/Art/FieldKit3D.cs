using System;
using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    // One neutral shell per role. Kit coordinates are model metres, forward +Z.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class FieldKit3D
    {
        public const string Folder="Tide/Modern/FieldWorks/";
        public static bool Match(Kind k)=>k is Kind.Runner or Kind.Carrier or Kind.Modular or Kind.Lancer or
            Kind.Surge or Kind.Mender or Kind.Weaver or Kind.Rook or Kind.Harvester or Kind.Rotor or
            Kind.Glider or Kind.Wisp or Kind.Tempest or Kind.Drone;
        public static bool Part(string label)=>label.StartsWith("FW_",StringComparison.Ordinal);
        internal static string Id(Kind k,string slot)=>"FW_"+k+"_"+slot;
        internal static int Index(Kind k,string slot,int lod)
        {
            int part=slot switch{
                "Hull"=>0,"Mount"=>1,"Barrel"=>2,"Gate" or "Lift"=>3,"Pods"=>4,"Radar"=>5,
                "Bed"=>6,"Rotor"=>7,"Tail"=>8,_=>throw new ArgumentException(slot)};
            return (((int)k)*9+part)*3+lod;
        }
        // Non-owning references to imported meshes. Release them on play
        // entry even when editor domain reload is disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetKitCache()=>Array.Clear(cached,0,cached.Length);
        static readonly Mesh[] cached=new Mesh[Catalog.KindCount*27];
        internal static Mesh Get(Kind k,string slot,int lod)
        {
            int key=Index(k,slot,lod);
            if(cached[key])return cached[key];
            string path=Folder+Id(k,slot)+(lod==0?"":lod==1?"_M":"_L");
            var result=Resources.Load<Mesh>(path);
            if(!result)throw new InvalidOperationException("载具部件缺失 "+path);
            return cached[key]=result;
        }
        public static Material Paint(Kind k,bool studio)
        {
            var shader=Resources.Load<Shader>(Tidemark27.Folder+"Tidemark");
            var plate=Resources.Load<Texture2D>(Folder+"FW_"+(k==Kind.Drone?Kind.Wisp:k));
            if(!plate||!shader)throw new InvalidOperationException("缺少载具贴图 "+k);
            var m=new Material(shader){name="涂装 / "+k,enableInstancing=!studio&&SystemInfo.supportsInstancing};
            m.SetTexture("_Winter",plate);
            if(studio)m.EnableKeyword("_TIDE_STUDIO");
            return m;
        }
        internal static V Ring(Kind k)=>k switch {
            Kind.Runner=>new V(0,.195f,0)*8.53f,Kind.Lancer=>new V(0,.244f,-.053f)*7.68f,
            Kind.Surge=>new V(0,.194f,-.1f)*10.21f,Kind.Carrier=>new V(0,.314f,.109f)*7.79f,
            Kind.Modular=>new V(0,.254f,-.036f)*7.28f,Kind.Rook=>new V(0,.217f,-.068f)*7.42f,
            Kind.Mender=>new V(0,.269f,-.097f)*7.17f,_=>V.zero};
        internal static V Sleeve(Kind k)=>k switch {
            Kind.Runner=>new V(0,.041f,.211f)*8.53f,Kind.Lancer=>new V(0,.056f,.182f)*7.68f,
            Kind.Surge=>new V(0,.087f,.177f)*10.21f,_=>V.zero};
        internal static V End(Kind k)=>k switch {
            Kind.Runner=>new V(-.175f,-.027f,3.08f),Kind.Lancer=>new V(-.102f,-.003f,2.32f),
            Kind.Surge=>new V(.004f,.374f,4.96f),_=>V.zero};
        internal static readonly V Door=new V(0,.083f,-.482f)*7.79f;
        internal static bool Gun(Kind k)=>k==Kind.Runner||k==Kind.Lancer||k==Kind.Surge;
        internal static bool Flying(Kind k)=>k==Kind.Drone||k==Kind.Rotor||AirOps.FixedWing(k);
        internal static void Show(Kind k,Kind crew,Action<string,V,float> emit)
        {
            if(Flying(k)){ShowAir(k,emit);return;}
            if(k==Kind.Weaver||k==Kind.Harvester){ShowAux(k,emit);return;}
            emit(Id(k,"Hull"),V.zero,0);
            if(k==Kind.Carrier)emit(Id(k,"Gate"),Door,0);
            const float yaw=-14;
            var r=Ring(k);
            emit(k==Kind.Modular&&crew!=Kind.None?FleetAssembly.Head(crew):Id(k,"Mount"),r,yaw);
            if(Gun(k))emit(Id(k,"Barrel"),r+Quaternion.Euler(0,yaw,0)*Sleeve(k),yaw);
        }
        internal static void PoseKit(Kind k,Transform item,string label,V pos,float yaw,float time,bool live,Material paint)
        {
            if(Flying(k)){PoseAir(k,item,label,pos,yaw,time,live);return;}
            if(label.EndsWith("_Hull",StringComparison.Ordinal))
                paint.SetVector("_Pose",new Vector4(live?time*.625f:0,0,0,0));
            if(k==Kind.Weaver||k==Kind.Harvester){PoseAux(k,item,label,pos,yaw,time,live);return;}
            bool barrel=label.EndsWith("_Barrel",StringComparison.Ordinal);
            bool rotate=barrel||label.EndsWith("_Mount",StringComparison.Ordinal);
            var turn=Quaternion.Euler(0,yaw+(live&&rotate?Mathf.Sin(time)*(k==Kind.Mender?17:53):0),0);
            var local=turn;
            if(barrel)
            {
                if(live)local*=Quaternion.AngleAxis(-2.2f*Mathf.Sin(time*1.27f),V.right);
                float kick=live?1-Mathf.Clamp01(Mathf.Repeat(time+.38f,2.32f)/.235f):0;
                pos=(Ring(k)+turn*Sleeve(k)-local*V.forward*(.072f*kick*kick))/6;
            }
            if(live&&label.EndsWith("_Gate",StringComparison.Ordinal))
                local=Quaternion.AngleAxis(-102*Mathf.SmoothStep(0,1,Mathf.Clamp01((1-Mathf.Cos(time*1.61f))*.78f)),V.right);
            item.localPosition=pos;item.localRotation=local;
        }
    }

    public sealed partial class FleetRenderer
    {
        readonly Material[] fieldPaint=new Material[Catalog.KindCount*ValidSite];
        void ReleaseFieldPaint()
        {
            foreach(var paint in fieldPaint)if(paint)UnityEngine.Object.Destroy(paint);
        }
        void FieldPart(Kind k,string slot,int lod,int team,V origin,Quaternion rotation,V scale,Loss role=Loss.None,float travel=0)
        {
            int t=(int)k*ValidSite+team;
            var coat=fieldPaint[t];
            if(!coat)fieldPaint[t]=coat=FieldKit3D.Paint(k,false);
            coat.SetColor("_Fleet",surface[team].GetColor("_Fleet"));
            bool shadow=!Low&&lod!=2;
            int id=4900000+FieldKit3D.Index(k,slot,lod)*32+team+(shadow?0:16);
            DrawWearable(FieldKit3D.Get(k,slot,lod),id,coat,shadow,Matrix4x4.TRS(origin,rotation,scale),
                new Vector4(travel,0,0,0),slot=="Hull",role);
        }
        void GroundKit(ref Pose p,EntityState e,V pos,Quaternion facing,int team,float alpha,int tick,int lod,int index,float dt)
        {
            var k=e.kind;
            if(k==Kind.Weaver){FieldWeaver(ref p,e,pos,facing,team,alpha,tick,lod);return;}
            float size=k==Kind.Surge?Mathf.Min(VehicleScale,1.208f):VehicleScale;
            float unit=size/6;
            var scale=V.one*size;
            var bearing=Quaternion.Euler(0,Mathf.LerpAngle(p.heading,p.toHeading,alpha),0);
            V mount=pos+facing*FieldKit3D.Ring(k)*unit;
            float travel=Mathf.LerpUnclamped(p.odo0,p.odo,alpha)*6/size;
            FieldPart(k,"Hull",lod,team,pos,facing,scale,travel:travel);
            EmptyRing(mount,facing,size*.87f);
            FieldPart(k,"Mount",lod,team,mount,bearing,scale,Loss.Weapon);
            if(!FieldKit3D.Gun(k))return;
            V sleeve=mount+bearing*FieldKit3D.Sleeve(k)*unit,axis=bearing*V.forward;
            V tip=FieldKit3D.End(k);
            float raise=0;
            if(index>=0&&motionMap!=null)
            {
                float room=clearance.GunReach(motionMap,index,alpha,sleeve.x-pos.x,sleeve.z-pos.z,axis.x,axis.z,.11f*unit,(tip.z+.18f)*unit);
                raise=Mathf.Clamp01((tip.z+.18f-room/unit)/.61f)*3.5f;
            }
            p.gunLift=Mathf.MoveTowards(p.gunLift,raise,dt*19);
            var tilt=bearing*Quaternion.AngleAxis(-p.gunLift,V.right);
            float kick=e.lastAction>0?1-Mathf.Clamp01((tick-e.lastAction+alpha)/5):0;
            V barrel=sleeve-tilt*V.forward*(kick*kick*.072f*unit);
            FieldPart(k,"Barrel",lod,team,barrel,tilt,scale,Loss.Weapon);
            if(p.muzzleEvent>0)
            {
                if(effectIndex-p.muzzleEvent<effects.Length)
                {
                    ref var flash=ref effects[(p.muzzleEvent-1)%effects.Length];
                    if(flash.t==0&&flash.ray&&flash.source==k)
                    {
                        flash.a=barrel+tilt*tip*unit;
                        air.Backblast(flash.a,tilt*V.forward,k);
                    }
                }
                p.muzzleEvent=0;
            }
        }
    }
}
