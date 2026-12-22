using Tide.Sim;
using UnityEngine;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    // All three rigid parts use the turntable origin. The launchers already
    // point up by .335 rad in the mesh. Only the angle difference is applied.
    static class WeaverRig
    {
        internal const string Folder="Tide/Modern/Weaver/";
        internal const float Rest=.335f*Mathf.Rad2Deg;
        internal static readonly V Hinge=new V(0,1.513f,0);
        static readonly V Scanner=new V(0,2.446f,-.867f);
        internal static bool Part(string name)=>name.Contains("Weaver_Base")||
            name.Contains("Weaver_Pods")||name.Contains("Weaver_Radar");
        internal static Quaternion Pitch(float elevation)=>Quaternion.AngleAxis(Rest-Mathf.Clamp(elevation,0,45),V.right);
        internal static V Muzzle(int shot)=>new V(((shot&1)==0?1:-1)*((shot&2)==0?.906f:1.180f),2.487592f,2.275749f);
        internal static V Origin(V root,Quaternion ring,Quaternion rotation,float scale,bool radar)
        {
            var pivot=(radar?Scanner:Hinge)*scale;
            return root+ring*pivot-rotation*pivot;
        }
        internal static void Present(Transform t,string name,V origin,float yaw,float time,bool live)
        {
            var ring=Quaternion.Euler(0,yaw+(live?Mathf.Sin(time)*56:0),0);
            var r=ring;
            bool radar=name.EndsWith("_Radar",System.StringComparison.Ordinal);
            if(live)
            {
                if(radar)r=ring*Quaternion.AngleAxis(time*92,V.up);
                else if(name.EndsWith("_Pods",System.StringComparison.Ordinal))
                    r=ring*Pitch(22.5f+22.5f*Mathf.Sin(time*1.38f-.1475f));
            }
            t.localPosition=Origin(origin,ring,r,1f/6,radar);
            t.localRotation=r;
        }
    }

    public sealed partial class FleetRenderer
    {
        // Three LODs per distinct vehicle. All deployment,
        // movement and actions originate in the filtered snapshot.
        sealed class Armour
        {
            public readonly Mesh[] components,barrels,pods,radar;
            public readonly int radarOffset;
            public readonly int key;
            public readonly float wheelbase, muzzle, head;
            public readonly V turret,hinge,tip,bore;
            public readonly GunMount gun;
            public readonly bool winter;
            public Armour(Kind k,int faction,float length,float y,float z,float tip,float h)
            {
                if(Tidemark27.Matches(k,faction))
                {
                    winter=true;components=Tidemark27.BattleMeshes();
                    return;
                }
                if(FieldKit3D.Match(k))
                {
                    wheelbase=length;turret=FieldKit3D.Ring(k);muzzle=tip;head=h;
                    return;
                }
                string family=FleetAssembly.Group(k,faction)+k;
                key=1024+((int)k*Nations.Count+faction)*9;
                string top=family+"_Turret";
                if(k==Kind.Weaver)
                {
                    radarOffset=faction*3;
                    top=family+"_Base";
                    pods=MotorAssets(new[]{family+"_Pods",family+"_Pods_M",family+"_Pods_L"});
                    radar=MotorAssets(new[]{family+"_Radar",family+"_Radar_M",family+"_Radar_L"});
                }
                if(GunMount.Hinged(k))
                {
                    // The original combined meshes remain usable by the handbook.
                    if(!FleetAssembly.SplitBarrel(k,faction))top=family+"_Head";
                    barrels=MotorAssets(new[]{family+"_Barrel",family+"_Barrel_M",family+"_Barrel_L"});
                    gun=GunMount.For(k,faction);
                    hinge=new V(0,gun.y,gun.z);
                    this.tip=new V(0,gun.tipY,gun.tipZ);
                    bore=(this.tip-hinge).normalized;
                }
                components=MotorAssets(new[]{family+"_Body",top,
                    family+"_Body_M",top+"_M",family+"_Body_L",top+"_L"});
                wheelbase=length;turret=new V(0,y,z);muzzle=tip;head=h;
            }
        }
        readonly Armour[] vehicles=new Armour[Catalog.KindCount*Nations.Count];
        static readonly float[] WheelOffsets={-.345f,-.136f,.131f,.341f};
        Mesh tacticalAxle;
        void FitVehicle(Kind k,float length,float y,float z,float tip,float h)
        {
            int slot=(int)k*Nations.Count;
            for(int i=0;i<Nations.Count;i++)
            {
                int variant=FleetAssembly.Variant(k,i);
                vehicles[slot+i]=variant==i?new Armour(k,i,length,y,z,tip,h):vehicles[slot+variant];
            }
        }
        void FitConvoy()
        {
            tacticalAxle=Resources.Load<Mesh>("Tide/Frost/Armour_Axle");
            if(!tacticalAxle)throw new System.InvalidOperationException("未导入车辆轮组");
            FitVehicle(Kind.Runner,0,1.46f,-.15f,5.19f,2.11f);
            FitVehicle(Kind.Lancer,7.89f,1.917f,-.276f,3.914f,2.65f);
            FitVehicle(Kind.Mender,7.195f,1.941f,-.723f,1.934f,2.54f);
            FitVehicle(Kind.Weaver,7.598f,1.996f,-.591f,1.973f,3.814f);
            FitVehicle(Kind.Surge,0,1.733f,-.808f,5.816f,4.034f);
            FitVehicle(Kind.Bastion,0,1.632f,-.027f,6.171f,2.461f);
            FitVehicle(Kind.Rook,0,1.718f,-.586f,1.163f,3.538f);
        }
        static bool Armoured(Kind k)=>k==Kind.Runner||k==Kind.Lancer||k==Kind.Bastion||k==Kind.Surge||
            k==Kind.Mender||k==Kind.Weaver||k==Kind.Rook;

        V Muzzle(Kind k,V p,V direction)
        {
            var motor=vehicles[(int)k*Nations.Count];
            return p+(direction*motor.muzzle+V.up*motor.head)*(VehicleScale/6);
        }

        float WeaverElevation(V pos,float yaw,V target)
        {
            V pivot=pos+(Quaternion.Euler(0,yaw,0)*FieldKit3D.WeaverRing+FieldKit3D.WeaverHinge)*(VehicleScale/6);
            V aim=target-pivot;
            return Mathf.Clamp(Mathf.Atan2(aim.y,Mathf.Sqrt(aim.x*aim.x+aim.z*aim.z))*Mathf.Rad2Deg,0,45);
        }

        void Tank(Armour motor,ref Pose p,EntityState e,V pos,Quaternion facing,int team,
            bool far,float alpha,float pixel,int tick,int count,int bodyIndex,float dt)
        {
            int part=far||rig.Size>16||(!Low&&pixel>.033f)||count>750?4:
                     Low||rig.Size>6.5f||pixel>.016f||count>230?2:0;
            if(FieldKit3D.Match(e.kind))
            {
                GroundKit(ref p,e,pos,facing,team,alpha,tick,part/2,bodyIndex,dt);
                return;
            }
            if(motor.winter)
            {
                WinterHeavy(motor,ref p,e,pos,facing,team,alpha,tick,part,bodyIndex,dt);
                return;
            }
            float size=VehicleScale;
            // Only the artillery hull can exceed the chassis clearance. Keep
            // the turret and recoil geometry at the requested command zoom.
            float hull=e.kind==Kind.Surge?Mathf.Min(size,part==4?1.264f:1.224f):size;
            float m=size/6;
            var scale=V.one*size;
            var bearing=Quaternion.Euler(0,Mathf.LerpAngle(p.heading,p.toHeading,alpha),0);
            var mount=pos+facing*(motor.turret*(hull/6));
            var recoiled=mount;
            float stroke=0;
            float elapsed=tick-e.lastAction+alpha;
            if(e.lastAction>0&&elapsed>=0&&elapsed<5&&part<4&&e.kind!=Kind.Mender)
            {
                float kick=1-Mathf.Clamp01(elapsed*.2f);
                stroke=kick*kick*(e.kind==Kind.Runner?.14f:.163f)*m;
                if(motor.barrels==null&&motor.pods==null)recoiled-=bearing*V.forward*stroke;
            }
            Coated(motor.components[part],motor.key+part,team,pos,facing,V.one*hull);
            EmptyRing(mount,facing,size);
            Coated(motor.components[part+1],motor.key+part+1,team,motor.barrels==null?recoiled:mount,bearing,scale,role:Loss.Weapon);
            if(motor.pods!=null)
            {
                int lod=part/2;
                var elevation=Mathf.Lerp(p.tilt,p.toTilt,alpha);
                var aim=bearing*WeaverRig.Pitch(elevation);
                var scan=bearing*Quaternion.AngleAxis(Mathf.Repeat((tick+alpha)*7.2f+e.id*37f,360),V.up);
                var pivot=WeaverRig.Origin(mount,bearing,aim,m,false);
                var hub=WeaverRig.Origin(mount,bearing,scan,m,true);
                Coated(motor.pods[lod],motor.key+6+lod,team,pivot,aim,scale,role:Loss.Weapon);
                Coated(motor.radar[lod],17560+motor.radarOffset+lod,team,hub,scan,scale,role:Loss.Fixture);
                if(p.muzzleEvent>0)
                {
                    if(effectIndex-p.muzzleEvent<effects.Length)
                    {
                        ref var flash=ref effects[(p.muzzleEvent-1)%effects.Length];
                        if(flash.t==0&&flash.source==Kind.Weaver&&flash.ray)
                            flash.a=pivot+aim*(WeaverRig.Muzzle(e.lastAction)*m);
                    }
                    p.muzzleEvent=0;
                }
            }
            if(motor.barrels!=null)
            {
                var gun=motor.gun;
                V axis=bearing*V.forward;
                if(bodyIndex>=0)
                {
                    float room=clearance.GunReach(motionMap,bodyIndex,alpha,mount.x-pos.x,mount.z-pos.z,
                        axis.x,axis.z,m*gun.sleeve,m*(gun.tipZ+.26f));
                    p.gunLift=gun.Elevation(room,m,p.gunLift,dt);
                }
                else p.gunLift=0;
                var tilt=p.gunLift>0?bearing*Quaternion.AngleAxis(-p.gunLift,V.right):bearing;
                var pivot=motor.hinge*m;
                V origin=mount+bearing*pivot-tilt*(pivot+motor.bore*stroke);
                Coated(motor.barrels[part/2],motor.key+6+part/2,team,origin,tilt,scale,role:Loss.Weapon);
                if(p.muzzleEvent>0)
                {
                    if(effectIndex-p.muzzleEvent<effects.Length)
                    {
                        ref var flash=ref effects[(p.muzzleEvent-1)%effects.Length];
                        if(flash.t==0 && flash.source==e.kind && flash.ray)
                        {
                            flash.a=origin+tilt*(motor.tip*m);
                            air.Backblast(flash.a,tilt*motor.bore,e.kind);
                        }
                    }
                    p.muzzleEvent=0;
                }
            }
            if(part>0)return;
            if(motor.wheelbase>0)
            {
                float angle=Mathf.LerpUnclamped(p.odo0,p.odo,alpha)*Mathf.Rad2Deg*6/.626f;
                var roll=facing*Quaternion.Euler(angle,0,0);
                for(int j=0;j<4;j++)
                {
                    var wheel=new V(0,.629f,WheelOffsets[j]*motor.wheelbase);
                    Coated(tacticalAxle,510,0,pos+facing*(wheel*m),roll,scale);
                }
            }
            if(p.start!=p.end)
            {
                float z=motor.wheelbase>0?motor.wheelbase*.5f:4.037f;
                float w=motor.wheelbase>0?.852f:1.157f;
                for(int sign=-1;sign<=1;sign+=2)
                    air.Lamp(pos+facing*(new V(sign*w,1.382f,z+.026f)*m),new Color(1,.872f,.69f),.367f,.109f,false);
            }
        }
    }
}
