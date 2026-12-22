using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        Mesh[] activePlant;
        void FitPlant()
        {
            FitAirfield();
            RegisterCamp(Kind.Relay,"Lookout");
            RegisterCamp(Kind.Lab,"Research");
            RegisterCamp(Kind.Beacon,"Outpost");
            RegisterCamp(Kind.Workshop,"Repair");
            RegisterCamp(Kind.Spire,"Battery");
            activePlant=MotorAssets(new[]{
                "UnionFlightline_Door","AccordFlightline_Door","Lookout_Array","Lookout_Array_L","Repair_Hook",
                "UnionBattery_Crown","AccordBattery_Crown","UnionBattery_Crown_L","AccordBattery_Crown_L",
                "Battery_Mount","Battery_Mount_L"});
        }
        void Plant(int part,int team,V pos,Quaternion rot)
        {
            Coated(activePlant[part],99+part,team,pos,rot,V.one,role:part>=2&&part<=4?Loss.Fixture:Loss.None);
        }
        static V Pivot(V pos,Quaternion azimuth)=>pos+azimuth*new V(0,8.342f,.731f)/6;
        static V TargetPoint(EntityState b,V at)=>Catalog.Get(b.kind).air?at:at+V.up*(IsInfantry(b.kind)?.31f:Catalog.Get(b.kind).building?1.05f:.46f);
        static float Tilt(V pos,Quaternion azimuth,V target)
        {
            V d=target-Pivot(pos,azimuth);
            return Mathf.Clamp(Mathf.Atan2(-d.y,Mathf.Sqrt(d.x*d.x+d.z*d.z))*Mathf.Rad2Deg,-59,32);
        }
        static V BatteryTip(V pos,float yaw,V target)
        {
            var azimuth=Quaternion.Euler(0,yaw,0);
            return Pivot(pos,azimuth)+azimuth*Quaternion.Euler(Tilt(pos,azimuth,target),0,0)*V.forward*(5.31f/6);
        }
        void ActivePlant(EntityState e,ref Pose pose,V pos,int side,int team,bool lod,float ticks,float dt,float alpha,bool powered)
        {
            bool lit=!lod&&(wear.gone&Loss.Panel)==0;
            switch(e.kind)
            {
                case Kind.Hangar:
                case Kind.Flak:
                    Airfield(e,ref pose,pos,side,team,lod,ticks,alpha,powered);
                    break;
                case Kind.Relay:
                    // The snapshot is already filtered. Do not query opponent logistics.
                    if(powered)pose.scan=Mathf.Repeat(ticks*2.59f+e.id*69.2f,360);
                    Plant(lod?3:2,team,pos+new V(0,10.163f,1.349f)/6,Quaternion.Euler(0,pose.scan,0));
                    if(lit)air.Lamp(pos+new V((side==1?4.584f:-4.584f)+1.721f,8.801f,-3.682f)/6,powered?Danger:Amber,.413f,.153f,false);
                    break;
                case Kind.Lab:
                    if(lit&&powered)air.Lamp(pos+new V(0,3.181f,-5.823f)/6,Mint,.51f,.231f,false);
                    break;
                case Kind.Beacon:
                    if(lit)for(int s=-1;s<=1;s+=2)
                        air.Lamp(pos+new V(2.095f*s,2.623f,-6.469f)/6,new Color(1,.763f,.482f),.463f,.223f,false);
                    break;
                case Kind.Workshop:
                    if(lod)return;
                    bool busy=powered&&(e.train>0||e.lastAction>0&&ticks-e.lastAction<15);
                    float shift=busy?Mathf.Sin(.054f*ticks+e.id)*2.27f:2.77f;
                    Plant(4,0,pos+new V(-1.278f+shift,5.366f,-2.313f)/6,Quaternion.identity);
                    if(busy&&lit&&(wear.gone&Loss.Fixture)==0)air.Weld(pos+new V(-1.278f+shift,.824f,-2.313f)/6,ticks*.43f);
                    break;
                case Kind.Spire:
                    float yaw=Mathf.LerpAngle(pose.heading,pose.toHeading,alpha);
                    var bearing=Quaternion.Euler(0,yaw,0);
                    var aim=bearing*Quaternion.Euler(Mathf.Lerp(pose.tilt,pose.toTilt,alpha),0,0);
                    float kick=e.lastAction>0?Mathf.Clamp01(1-(ticks-e.lastAction)*.244f):0;
                    Plant(5+(lod?2:0)+side,team,pos+V.up*(6.709f/6),bearing);
                    Plant(lod?10:9,0,Pivot(pos,bearing)-aim*V.forward*(kick*kick*.059f),aim);
                    if(!lod&&powered&&kick>.1f)air.Lamp(Pivot(pos,bearing)+aim*V.forward*.871f,
                        new Color(1,.56f,.18f),kick*(ReduceFlash?.24f:.959f),.293f,false);
                    break;
            }
        }
    }
}
