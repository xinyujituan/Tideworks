using System;
using Tide.Sim;
using UnityEngine;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    // Tidemark 27 is the winter heavy armour of the Ridge roster.
    // These pivots are checked against the authored Blender scene in export.py.
    public static class Tidemark27
    {
        public const string Folder="Tide/Modern/Tidemark/";
        public const int Nation=2;
        public static bool Matches(Kind item,int f)=>item==Kind.Bastion&&(f==Nation||f==Nations.Ukraine);
        public static bool Part(string name)=>name.StartsWith("T27_",StringComparison.Ordinal);
        internal static readonly V Ring=new V(-.036f,1.6736f,-.12f);
        internal static readonly V Hinge=new V(-.082f,.2244f,1.942f);
        internal static readonly V Muzzle=new V(.002f,-.012f,4.378f);
        internal const float MaxStroke=.08f;
        static readonly string[] labels={"T27_Chassis","T27_Turret","T27_Mantlet","T27_Barrel"};
        static readonly string[] level={"","_M","_L"};

        internal static Mesh[] BattleMeshes()
        {
            var meshes=new Mesh[12];
            for(int tier=0;tier<level.Length;tier++)
            for(int part=0;part<labels.Length;part++)
            {
                string path=Folder+labels[part]+level[tier];
                var mesh=Resources.Load<Mesh>(path);
                if(!mesh)throw new InvalidOperationException("缺少霜牙部件 "+path);
                meshes[4*tier+part]=mesh;
            }
            return meshes;
        }

        public static Material Paint(bool studio)
        {
            var shader=Resources.Load<Shader>(Folder+"Tidemark");
            var plate=Resources.Load<Texture2D>(Folder+"Winter");
            if(!shader||!plate)throw new InvalidOperationException("缺少霜牙材质");
            var m=new Material(shader){name="霜牙 / 27",enableInstancing=!studio&&SystemInfo.supportsInstancing};
            m.SetTexture("_Winter",plate);
            if(studio)m.EnableKeyword("_TIDE_STUDIO");
            return m;
        }
        internal static void Exhibit(Action<string,V,float> emit)
        {
            const float yaw=14;
            V hinge=Ring+Quaternion.Euler(0,yaw,0)*Hinge;
            emit(labels[0]+"_Inspect",V.zero,0);
            emit(labels[1]+"_Inspect",Ring,yaw);
            emit(labels[2]+"_Inspect",hinge,yaw);
            emit(labels[3]+"_Inspect",hinge,yaw);
        }
        internal static Vector4 Travel(float distance)=>
            new Vector4(distance,Mathf.Repeat(distance/.15328033f,1),0,0);

        internal static void Present(Transform t,Material paint,string label,float time,bool animate)
        {
            if(label=="T27_Chassis_Inspect")
            {
                paint.SetVector("_Pose",Travel(animate?time*.736f:0));
                return;
            }
            var turn=Quaternion.Euler(0,14+(animate?Mathf.Sin(time*.95f)*49:0),0);
            bool turret=label=="T27_Turret_Inspect";
            var tilt=turret||!animate?turn:turn*Quaternion.AngleAxis(-1-2.4f*Mathf.Sin(time*1.4f),V.right);
            V point=turret?Ring:Ring+turn*Hinge;
            if(animate&&label=="T27_Barrel_Inspect")
            {
                float kick=1-Mathf.Clamp01(Mathf.Repeat(time+.375f,2.3f)/.23f);
                point-=tilt*V.forward*(MaxStroke*kick*kick);
            }
            t.localPosition=point/6;
            t.localRotation=tilt;
        }
    }

    public sealed partial class FleetRenderer
    {
        readonly Material[] winterCoats=new Material[ValidSite];
        void DrawWinter(Mesh model,int index,int team,V pos,Quaternion facing,V size,Vector4 drive)
        {
            bool cast=!Low;
            bool wheels=index%4==0;
            var paint=winterCoats[team];
            if(!paint)winterCoats[team]=paint=Tidemark27.Paint(false);
            paint.SetColor("_Fleet",surface[team].GetColor("_Fleet"));
            int id=4300000+index*32+team+(cast?0:16);
            var transform=Matrix4x4.TRS(pos,facing,size);
            DrawWearable(model,id,paint,cast,transform,drive,wheels,wheels?Loss.None:Loss.Weapon);
        }
        void WinterHeavy(Armour motor,ref Pose p,EntityState e,V pos,Quaternion facing,int team,
            float alpha,int tick,int part,int bodyIndex,float dt)
        {
            float s=VehicleScale;
            float m=s/6;
            V size=V.one*s;
            var turn=Quaternion.Euler(0,Mathf.LerpAngle(p.heading,p.toHeading,alpha),0);
            V mount=pos+facing*(Tidemark27.Ring*m);
            V hinge=mount+turn*(Tidemark27.Hinge*m);
            V axis=turn*V.forward;
            // Never elevate this vehicle into the AA pose, scale its barrel,
            // or expose entities absent from MotionClearance's filtered frame.
            float crowd=0;
            if(bodyIndex>=0)
            {
                float room=clearance.GunReach(motionMap,bodyIndex,alpha,hinge.x-pos.x,hinge.z-pos.z,
                    axis.x,axis.z,.16f*m,4.72f*m);
                crowd=Mathf.Clamp01((4.72f-room/m)/.65f);
            }
            p.gunLift=Mathf.MoveTowards(p.gunLift,crowd*4,dt*18);
            var tilt=turn*Quaternion.AngleAxis(-p.gunLift,V.right);
            float kick=e.lastAction>0&&tick>=e.lastAction?1-Mathf.Clamp01((tick-e.lastAction+alpha)*.2f):0;
            V barrel=hinge-tilt*V.forward*(Tidemark27.MaxStroke*kick*kick*m);
            int i=part*2;
            float travel=Mathf.LerpUnclamped(p.odo0,p.odo,alpha)*6;
            DrawWinter(motor.components[i],i,team,pos,facing,size,Tidemark27.Travel(travel));
            EmptyRing(mount,facing,s);
            DrawWinter(motor.components[i+1],i+1,team,mount,turn,size,default);
            DrawWinter(motor.components[i+2],i+2,team,hinge,tilt,size,default);
            DrawWinter(motor.components[i+3],i+3,team,barrel,tilt,size,default);
            if(p.muzzleEvent>0)
            {
                if(effectIndex-p.muzzleEvent<effects.Length)
                {
                    ref var flash=ref effects[(p.muzzleEvent-1)%effects.Length];
                    if(flash.t==0&&flash.source==Kind.Bastion&&flash.ray)
                    {
                        flash.a=barrel+tilt*(Tidemark27.Muzzle*m);
                        air.Backblast(flash.a,tilt*V.forward,Kind.Bastion);
                    }
                }
                p.muzzleEvent=0;
            }
            if(part==0&&p.start!=p.end)
                for(int sign=-1;sign<=1;sign+=2)
                    air.Lamp(pos+facing*(new V(sign*1.145f,1.181f,3.47f)*m),new Color(1,.872f,.69f),.367f,.109f,false);
        }
    }
}
