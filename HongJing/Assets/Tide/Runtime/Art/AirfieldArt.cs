using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        // Heights relative to the foundation. Staged sections, the single
        // distant mesh and the landing solver share the same apron surface.
        internal const float ApronDeck=.04f;
        internal const float FlakRing=4.72f,FlakTrunnion=7.14f;
        const float FlakSpacing=1.09f,FlakReach=7.92f;
        const int SkyguardKey=17520;
        Mesh[] skyguard;
        Mesh[] undercarriage;
        static readonly V NoseHinge=new V(0,-.18f,3.09f)/6;
        static readonly V MainHinge=new V(0,-.111f,-1.18f)/6;

        void FitAirfield()
        {
            RegisterCamp(Kind.Hangar,"Apron");
            RegisterCamp(Kind.Flak,"Skyguard");
            skyguard=MotorAssets(new[]{
                "UnionSkyguard_Crown","AccordSkyguard_Crown","UnionSkyguard_Crown_L","AccordSkyguard_Crown_L",
                "Skyguard_Twin","Skyguard_Twin_L"
            });
            undercarriage=MotorAssets(new[]{
                "ApronGlider_Main","ApronGlider_Nose","ApronGlider_Main_L","ApronGlider_Nose_L",
                "ApronWisp_Main","ApronWisp_Nose","ApronWisp_Main_L","ApronWisp_Nose_L",
                "ApronTempest_Main","ApronTempest_Nose","ApronTempest_Main_L","ApronTempest_Nose_L"
            });
        }

        // The gear is authored in final metres to match the scaled aircraft.
        // Keep both sets of wheels in contact through a detail-level change.
        internal static float ParkHeight(Kind k)
            =>.009f+ApronDeck+(k==Kind.Tempest?1.39f:k==Kind.Wisp?1.155f:1.37f)/6;
        void LandingGear(Kind k,V pos,Quaternion rot,int detail,float extension)
        {
            if(extension<=.001f)return;
            int main=(k==Kind.Tempest?8:k==Kind.Wisp?4:0)+(detail>0?2:0);
            float fold=(1-Mathf.Clamp01(extension))*90;
            Coated(undercarriage[main],SkyguardKey+6+main,0,pos+rot*MainHinge,
                rot*Quaternion.Euler(-fold,0,0),V.one);
            Coated(undercarriage[main+1],SkyguardKey+7+main,0,pos+rot*NoseHinge,
                rot*Quaternion.Euler(fold,0,0),V.one);
        }

        // Cross-runway, height and along-runway distances in metres, yaw 135.
        static V ApronPoint(V site,float cross,float along,float height=.24f)
            =>site+new V((along-cross)*.70710678f,height,-(along+cross)*.70710678f)/6;
        void ApronLights(EntityState e,V pos,float ticks,bool powered)
        {
            if(!powered)return;
            var status=e.blocked?Danger:e.train>0?Amber:Mint;
            float intensity=ReduceFlash?.31f:.32f+.21f*Mathf.Sin(.21f*ticks+.76f*e.id);
            air.Lamp(ApronPoint(pos,-16.92f,0,6.30f),Danger,intensity,.135f,false);
            // Stop bars stay visible while the moving guide lights are disabled.
            for(int s=-1;s<=1;s+=2)
            {
                air.Lamp(ApronPoint(pos,s*2.36f,-16),Mint,.47f,.104f,false);
                air.Lamp(ApronPoint(pos,s*2.36f,16),Danger,.38f,.103f,false);
                air.Lamp(ApronPoint(pos,s*(119f/128*6*1.41421356f),4.22f),status,.45f,.109f,false);
                if(!ReduceFlash&&e.train>0&&!e.blocked)
                {
                    int row=(int)(ticks/3)%7;
                    air.Lamp(ApronPoint(pos,s*2.36f,(row-3)*4),new Color(.56f,.86f,1),.46f,.12f,false);
                }
            }
        }

        static V FlakPivot(V pos)=>pos+V.up*(FlakTrunnion/6);
        static float FlakTilt(V pos,Quaternion azimuth,V target)
        {
            // The trunnion is centred over the slew ring. There is no forward
            // pivot offset to move the gun past a target directly overhead.
            V d=target-FlakPivot(pos);
            return Mathf.Clamp(Mathf.Atan2(-d.y,Mathf.Sqrt(d.x*d.x+d.z*d.z))*Mathf.Rad2Deg,-90,0);
        }
        static float FlakBarrel(int tick)=>((tick^(tick>>2)^(tick>>4))&1)==0?-FlakSpacing:FlakSpacing;
        static V FlakTip(V pos,float yaw,V target,int shotTick)
        {
            var bearing=Quaternion.Euler(0,yaw,0);
            var aim=bearing*Quaternion.Euler(FlakTilt(pos,bearing,target),0,0);
            return FlakPivot(pos)+aim*(new V(FlakBarrel(shotTick),0,FlakReach)/6);
        }

        void Airfield(EntityState e,ref Pose pose,V pos,int side,int team,bool lod,float ticks,float alpha,bool powered)
        {
            if(e.kind==Kind.Hangar)
            {
                if(!lod)ApronLights(e,pos,ticks,powered);
                return;
            }
            // A shot can arrive in the same snapshot as a retarget. Commit
            // that fire solution before anchoring the tracer on the recoiled
            // barrel, then resume normal interpolation on the next update.
            int shot=pose.muzzleEvent;
            pose.muzzleEvent=0;
            bool fired=shot>0&&effectIndex>=shot&&effectIndex-shot<effects.Length;
            if(fired)
            {
                ref var effect=ref effects[(shot-1)%effects.Length];
                fired=effect.source==Kind.Flak&&effect.ray&&effect.t==0;
                if(fired){pose.heading=pose.toHeading;pose.tilt=pose.toTilt;}
            }
            var bearing=Quaternion.Euler(0,Mathf.LerpAngle(pose.heading,pose.toHeading,alpha),0);
            var aim=bearing*Quaternion.Euler(Mathf.Lerp(pose.tilt,pose.toTilt,alpha),0,0);
            float age=e.lastAction>0?ticks-e.lastAction:100;
            float pulse=Mathf.Clamp01(1-age*.38f);
            V pivot=FlakPivot(pos)-aim*V.forward*(.039f*pulse*pulse);
            int crown=(lod?2:0)+side,twin=lod?5:4;
            Coated(skyguard[crown],SkyguardKey+crown,team,pos+V.up*(FlakRing/6),bearing,V.one);
            Coated(skyguard[twin],SkyguardKey+twin,team,pivot,aim,V.one);
            float x=FlakBarrel(e.lastAction);
            if(fired)
            {
                ref var effect=ref effects[(shot-1)%effects.Length];
                effect.a=pivot+aim*(new V(x,0,FlakReach)/6);
                air.Backblast(effect.a,aim*V.forward,Kind.Flak);
            }
            if(lod||!powered)return;
            air.Lamp(pos+bearing*(new V(0,9.44f,-2.63f)/6),Mint,.31f,.097f,false);
            if(pulse<=0)return;
            for(int i=0;i<2;i++,x=-x)
            {
                float offset=age-i*.79f;
                if(offset<0||offset>1.68f)continue;
                air.Lamp(pivot+aim*(new V(x,0,FlakReach)/6),new Color(1,.68f,.24f),
                    (1-offset/1.68f)*(ReduceFlash?.22f:.97f),.232f,false);
            }
        }
    }
}
