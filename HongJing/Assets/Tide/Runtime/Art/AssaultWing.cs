using System;
using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    // Pivots and gun tips use model metres before the same six-metres-per-cell
    // conversion as the other aircraft.
    public sealed partial class FleetRenderer
    {
        const float RotorSize=1.15f, JumpSize=2.625f;
        const int AssaultKey=17508;
        static readonly V JumpLeft=new V(-.096f,-.008f,0);
        static readonly V JumpRight=new V(.096f,-.008f,0);
        static readonly V JetThroat=new V(0,.017f,-.336f);
        static readonly V ChinTip=new V(-.020f,-1.231f,5.057f);
        static readonly V JumpTip=new V(.161f,.319898f,.949139f);
        static readonly string[] AssaultMeshes={
            "AssaultWingJetpack_Body","AssaultWingJetpack_Body_M","AssaultWingJetpack_Body_L",
            "AssaultWingJetpack_LegL","AssaultWingJetpack_LegR","AssaultWingJetpack_Plume"
        };
        Mesh[] assaultWing;
        internal static bool AssaultAircraft(Kind k)=>k==Kind.Rotor||k==Kind.Jetpack;
        void FitAssaultWing()=>assaultWing=MotorAssets(AssaultMeshes);

        internal static V AssaultMuzzle(Kind k,V origin,V aim)
        {
            float yaw=Mathf.Atan2(aim.x,aim.z)*Mathf.Rad2Deg;
            bool rotor=k==Kind.Rotor;
            V point=rotor?ChinTip:JumpTip;
            return origin+Quaternion.Euler(0,yaw,0)*(point*((rotor?RotorSize:JumpSize)/6));
        }

        static Quaternion SuspendedLeg(bool left,float t,float gain)
        {
            float sign=left?-1:1;
            float swing=Mathf.Sin(t*2.87f+sign*.83f);
            return Quaternion.Euler((4.4f*swing+sign*1.8f)*gain,0,sign*(1.7f+swing)*gain);
        }
        static float PlumeLength(float t)=>.961f+.138f*Mathf.Sin(t*16)+.075f*Mathf.Sin(t*28.3f);

        void FlyAssault(ref Pose p,EntityState e,V pos,Quaternion course,int team,
            float alpha,float pixel,bool far,float dt,int tick,int count)
        {
            bool rotor=e.kind==Kind.Rotor;
            bool moving=(p.start-p.end).sqrMagnitude>.0001f;
            int lod=far||count>410||rig.Size>17.8f||(!Low&&pixel>.032f)?2:
                Low||count>115||rig.Size>7.65f||pixel>.014f?1:0;
            float size=rotor?RotorSize:JumpSize;
            float metre=size/6;
            V scale=V.one*size;
            float clock=Time.time;
            float phase=(e.id%701)*.787f;
            float t=clock+phase;
            float desired=moving?Mathf.Clamp(-Mathf.DeltaAngle(p.yaw,p.toYaw)*.73f,-11.5f,11.5f):0;
            p.bank=Mathf.MoveTowards(p.bank,desired,dt*60);
            float bank=p.bank+1.17f*Mathf.Sin(1.72f*t);
            if(rotor&&wear.hull>60)
                bank+=Mathf.InverseLerp(60,100,wear.hull)*4.2f*Mathf.Sin(6.71f*t);
            float ageShot=e.lastAction<=0?100:tick-e.lastAction+alpha;
            float kick=ageShot<0?0:1-Mathf.Clamp01(ageShot*.35f);
            int shot=p.muzzleEvent;
            p.muzzleEvent=0;
            bool fired=shot>0&&effectIndex>=shot&&effectIndex-shot<effects.Length;
            if(fired)
            {
                ref var impact=ref effects[(shot-1)%effects.Length];
                fired=impact.source==e.kind&&impact.ray&&impact.t==0;
                if(fired)
                {
                    V target=impact.b-pos;
                    float range=Mathf.Sqrt(target.x*target.x+target.z*target.z);
                    // An interpolated course may still face away on the first frame of a shot.
                    // Keep the current heading when firing straight down.
                    if(range>.001f)
                    {
                        p.yaw=p.toYaw=Mathf.Atan2(target.x,target.z)*Mathf.Rad2Deg;
                        course=Quaternion.Euler(0,p.yaw,0);
                    }
                    if(!rotor)
                    {
                        float down=Mathf.Atan2(-target.y,range)*Mathf.Rad2Deg;
                        // The rifle already has 16.33 degrees of downward pitch.
                        p.gunLift=Mathf.Clamp(down-16.33f,-13,22);
                    }
                }
            }
            float pitch=rotor?(moving?5.8f:1.1f)-kick*1.5f:
                (e.target>0?p.gunLift:moving?11:1.8f)-kick*2.1f;
            pitch+=.94f*Mathf.Sin(t*1.49f);
            var frame=course*Quaternion.Euler(pitch,0,bank);
            if(rotor)
            {
                FieldPart(e.kind,"Hull",lod,team,pos,frame,scale);
                FieldPart(e.kind,"Rotor",lod,team,pos+frame*(FieldKit3D.MainHub*metre),
                    frame*FieldKit3D.MainSpin(clock,phase),scale);
                FieldPart(e.kind,"Tail",lod,team,pos+frame*(FieldKit3D.TailHub*metre),
                    frame*FieldKit3D.TailSpin(clock,phase),scale);
                if(lod==0)
                {
                    var lamp=pos+frame*(new V(0,1.914f,-7.716f)*metre);
                    Coated(Scrap(BeaconCase),BeaconCase,0,lamp,frame,scale,false,Loss.Fixture);
                    if((wear.gone&Loss.Fixture)==0&&!ReduceFlash&&Mathf.Repeat(t,1.46f)<.09f)
                        air.Lamp(lamp,new Color(1,.16f,.057f),.73f,.116f,false);
                }
            }
            else
            {
                Coated(assaultWing[lod],AssaultKey+lod,team,pos,frame,scale,lod==0);
                if(lod==0)
                {
                    float swing=moving?1.43f:1;
                    Coated(assaultWing[3],AssaultKey+3,team,pos+frame*(JumpLeft*metre),
                        frame*SuspendedLeg(true,t,swing),scale,false);
                    Coated(assaultWing[4],AssaultKey+4,team,pos+frame*(JumpRight*metre),
                        frame*SuspendedLeg(false,t,swing),scale,false);
                }
                if(lod<2)
                {
                    float plume=(ReduceFlash?.961f:PlumeLength(t))*(moving?1.12f:.91f);
                    V throat=pos+frame*(JetThroat*metre);
                    Coated(assaultWing[5],AssaultKey+5,team,throat,frame,
                        new V(size,size*plume,size),false);
                    if(lod==0&&!ReduceFlash)
                    {
                        var blue=new Color(.364f,.813f,1);
                        V lateral=frame*V.right*(.331f*metre);
                        air.Lamp(throat+lateral,blue,.67f*plume,.074f,false);
                        air.Lamp(throat-lateral,blue,.67f*plume,.074f,false);
                    }
                }
            }
            if(fired)
            {
                ref var flash=ref effects[(shot-1)%effects.Length];
                flash.a=pos+frame*((rotor?ChinTip:JumpTip)*metre);
                if(lod<2&&!ReduceFlash)
                    air.Lamp(flash.a,new Color(1,.689f,.254f),rotor?.998f:.85f,rotor?.185f:.109f,false);
            }
        }

        // The studio clips everything below the pedestal. Raise the entire
        // assembly together; placement values emitted by the recipe are metres.
        internal static bool AssembleAssault(Kind k,Action<string,V,float> emit)
        {
            if(k!=Kind.Jetpack)return false;
            V baseAt=V.up*1.28f;
            emit(AssaultMeshes[0],baseAt,0);
            emit(AssaultMeshes[3],baseAt+JumpLeft,0);
            emit(AssaultMeshes[4],baseAt+JumpRight,0);
            emit(AssaultMeshes[5],baseAt+JetThroat,0);
            return true;
        }
        internal static bool AssaultPreview(Kind k,string label,V at,float yaw,float time,bool action,
            out V position,out Quaternion rotation)
        {
            position=at;rotation=Quaternion.identity;
            if(k!=Kind.Jetpack)return false;
            V centre=V.up*(1.28f/6);
            float wave=Mathf.Sin(time*1.714f);
            var frame=Quaternion.Euler((action?8:1)*Mathf.Sin(time*1.197f),0,(action?6:.83f)*wave);
            position=centre+frame*(at-centre)+V.up*(wave*.007f);
            rotation=frame;
            if(label==AssaultMeshes[3]||label==AssaultMeshes[4])
                rotation=frame*SuspendedLeg(label==AssaultMeshes[3],time,action?1.43f:1);
            else if(label==AssaultMeshes[5])
                rotation=frame*Quaternion.Euler(6*Mathf.Sin(time*13.1f),0,0);
            return true;
        }
    }
}
