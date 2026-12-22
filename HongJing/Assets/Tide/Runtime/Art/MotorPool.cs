using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    internal static partial class ModelYard
    {
        internal const int RefineryBay=42,OreChunk=43;

        // One instanced plate per usable bay. Local +Z is the exit, with
        // the recessed inlet directly below the tailgate at the other end.
        static Mesh UnloadBay(bool far)
        {
            var h=new Hull{Far=true};
            var steel=C(0x414950,SteelFinish);
            var paint=C(0xffbf49);
            h.Pod(0,.012f,0,1.43f,.015f,1.94f,steel,1);
            for(int s=-1;s<=1;s+=2)
            {
                h.Pod(.64f*s,.028f,.05f,.075f,.012f,1.78f,paint,1);
                h.Pod(.51f*s,.028f,.903f,.23f,.012f,.074f,Ceramic,1);
                for(int j=0;j<2;j++)
                    h.Pod(.129f*s,.029f,.06f+.39f*j,.33f,.012f,.093f,Ceramic,1,.08f,-s*33);
                if(!far)
                {
                    h.Pod(.476f*s,.028f,.114f,.157f,.009f,1.42f,Seam,1);
                    for(int j=0;j<6;j++)
                        h.Pod(.479f*s,.039f,-.497f+.236f*j,.155f,.009f,.054f,Rail,1,.08f,-s*22);
                }
            }
            // Four inward sloping liners taper down to a shadowed throat.
            h.Pod(0,.022f,-.926f,1.12f,.025f,.48f,Tire,1);
            V Lip(int x,int z)=>new V(.53f*x,.155f,-.926f+.216f*z);
            V Throat(int x,int z)=>new V(.314f*x,.046f,-.926f+.075f*z);
            for(int s=-1;s<=1;s+=2)
            {
                h.Face(Lip(s,s),Lip(s,-s),Throat(s,-s),Throat(s,s),Rail);
                h.Face(Lip(s,-s),Lip(-s,-s),Throat(-s,-s),Throat(s,-s),steel);
                h.Pod(.561f*s,.029f,-.917f,.096f,.161f,.512f,paint);
                h.Pod(.561f*s,.19f,-.917f,.085f,.012f,.174f,Lamp);
                h.Pod(0,.044f,-.926f+.238f*s,1.07f,.112f,.062f,Iron);
            }
            return h.Finish("精炼厂 · 倒车标线与收料斗");
        }

        static Mesh DischargedOre()
        {
            var h=new Hull{Far=true};
            h.Drum(0,-.41f,0,.56f,.8f,.35f,C(0xb48550),5);
            h.Drum(0,.39f,0,.35f,.14f,.04f,C(0xffcc6e),5);
            return h.Finish("漏斗 · 潮晶碎矿");
        }
    }

    public sealed partial class FleetRenderer
    {
        static readonly float[] TipperY={3.28f,1.49f,-1.915f,-3.476f,3.165f,1.612f,-2.015f,-3.426f};
        Mesh[] tipper;
        internal static readonly string[] TipperNames={"UnionTipper","AccordTipper","TipperBed","TipperLoad","UnionTipper_L","AccordTipper_L","TipperBed_L","TipperLoad_L","TipperAxle"};
        internal static Mesh[] MotorAssets(string[] names)
        {
            var list=new Mesh[names.Length];
            for(int i=0;i<list.Length;i++)
            {
                list[i]=Resources.Load<Mesh>(FleetAssembly.MeshPath(names[i]));
                if(!list[i])throw new System.InvalidOperationException("缺少载具部件 "+names[i]);
            }
            return list;
        }

        void RefineryBays(Snapshot frame,V centre,bool far,bool chosen,bool preview=false)
        {
            if(motionMap==null||rig.Size>23)return;
            for(int i=0;i<RefinerySlots.Count;i++)
            {
                int facing=RefinerySlots.Facing(i);
                V slot=centre+new V(RefinerySlots.Side(i),0,facing*RefinerySlots.Offset);
                var rot=Quaternion.Euler(0,facing>0?0:180,0);
                if(!clearance.BayClear(motionMap,frame,Rules.Snap(slot.x),slot.z))
                {
                    // Leave obstructed ground untouched. Flag the shut inlet
                    // on the refinery itself when placing or inspecting it.
                    if(chosen)
                    {
                        V pin=slot+rot*new V(0,.17f,-1.17f);
                        V a=new V(.13f,0,.13f),b=new V(.13f,0,-.13f);
                        markers.Beam(pin-a,pin+a,.074f,Danger);
                        markers.Beam(pin-b,pin+b,.074f,Danger);
                    }
                    continue;
                }
                if(!preview)Use(ModelYard.RefineryBay,0,0,far||rig.Size>12).Add(Matrix4x4.TRS(slot,rot,V.one));
                if(chosen)fx.Brackets(slot+V.up*.085f,1.08f,Mathf.Max(.043f,rig.UnitsPerPixel*1.75f),Mint);
            }
        }

        static int BackingDirection(Snapshot view,EntityState e,bool moving)
        {
            // While driving, the waypoint denotes the assigned parking spot.
            // Once docked it denotes the receiving building, including when
            // two refineries face one another across the same strip of road.
            if(e.train>1)return e.z>e.dz?1:-1;
            if(e.train==0||!moving&&e.dx==e.x&&e.dz==e.z)return 0;
            float x=e.x-e.dx,z=e.z-e.dz;
            if(x*x+z*z>1.55f*1.55f)return 0;
            foreach(var b in view.Renderable())
            {
                if(b.owner!=e.owner||b.kind!=Kind.Depot||b.progress<1000)continue;
                for(int i=0;i<RefinerySlots.Count;i++)
                    if(b.x+RefinerySlots.Side(i)==e.dx&&b.z+RefinerySlots.Facing(i)*RefinerySlots.Offset==e.dz)
                        return RefinerySlots.Facing(i);
            }
            return 0;
        }

        void Roll(ref Pose p,EntityState e,bool spawn,V displacement,float alpha,Snapshot view)
        {
            float distance=spawn?0:displacement.magnitude;
            if(e.kind==Kind.Harvester&&view.UsesRefinerySlots)
            {
                float progress=e.train>1?e.train*.001f:0;
                p.dump0=spawn||progress==0?progress:Mathf.LerpUnclamped(p.dump0,p.dump,alpha);
                p.dump=progress;
                int facing=BackingDirection(view,e,distance>0);
                if(facing!=0)
                {
                    float heading=facing>0?0:180;
                    if(spawn||progress>=.2f)p.yaw=p.toYaw=heading;
                    else p.toYaw=Mathf.MoveTowardsAngle(p.yaw,heading,26*Mathf.Max(1,view.tick-priorTick));
                    if(displacement.z*facing<0)distance=-distance;
                }
            }
            p.odo0=spawn?0:Mathf.LerpUnclamped(p.odo0,p.odo,alpha);
            p.odo=spawn?0:p.odo+distance;
            if(p.odo0>8192) { p.odo-=8192;p.odo0-=8192; }
            if(spawn)p.tipAt=-1000;
            else if(!view.UsesRefinerySlots&&p.material>0&&e.cargo==0)p.tipAt=view.tick;
            p.material=e.cargo;
        }

        float VehicleScale=>Mathf.Clamp(1+rig.Size*.022f,1.04f,1.27f);
        // A 128-unit chassis keeps four units for interpolation. Inputs are
        // unscaled local metres, measured on the moving section of each LOD.
        static float RearSlide(float scale,float halfWidth,float reach)
        {
            float radius=(124f*6f/128f)/scale;
            return Mathf.Max(0,reach-Mathf.Sqrt(radius*radius-halfWidth*halfWidth));
        }
        void DumpTruck(ref Pose p,EntityState e,V position,Quaternion rot,int side,int team,bool far,float alpha,Snapshot view)
        {
            int tick=view.tick;
            int lod=far||rig.Size>11?4:0;
            int detail=lod!=0?2:Low||rig.Size>6.5f?1:0;
            float size=Mathf.Min(VehicleScale,lod==0?1.21f:1.22f);
            V s=V.one*size;
            float metre=size/6;
            // Hold the load through alignment. The server owns this clock,
            // including on reconnect or replay seek. An interrupted unload
            // leaves the cargo intact and never starts a departure animation.
            float progress=Mathf.LerpUnclamped(p.dump0,p.dump,alpha);
            float lift=SmoothStage((progress-.2f)/.24f)*SmoothStage((.98f-progress)/.21f);
            if(!view.UsesRefinerySlots)
            {
                float legacy=Mathf.Clamp01((tick-p.tipAt+alpha)*.057f);
                lift=legacy>=1?0:Mathf.Sin(legacy*Mathf.PI);
            }
            float pitch=lift*27f,slide=0;
            if(pitch>0)
            {
                float sin=Mathf.Sin(pitch*Mathf.Deg2Rad),cos=Mathf.Cos(pitch*Mathf.Deg2Rad);
                slide=RearSlide(size,1.58f,-FieldKit3D.BedHinge.z+1.36f*sin+.139f*cos);
            }
            Quaternion tilt=Quaternion.Euler(-pitch,0,0),incline=rot*tilt;
            V hinge=position+rot*(FieldKit3D.BedHinge+V.forward*slide)*metre;
            float travel=Mathf.LerpUnclamped(p.odo0,p.odo,alpha)*6/size;
            FieldPart(Kind.Harvester,"Hull",detail,team,position,rot,s,travel:travel);
            FieldPart(Kind.Harvester,"Bed",detail,team,hinge,incline,s);
            if(lift>0)
            {
                V span=FieldKit3D.LiftSpan(tilt,slide);
                FieldPart(Kind.Harvester,"Lift",detail,team,position+rot*FieldKit3D.LiftBase*metre,
                    rot*Quaternion.LookRotation(span),new V(1,1,span.magnitude)*size);
            }
            if(e.cargo>0)
            {
                float fill=Mathf.Lerp(.372f,1.106f,Mathf.Clamp01(e.cargo/72f));
                float left=1-SmoothStage((progress-.41f)/.32f);
                if(left>.013f)
                {
                    V floor=hinge+incline*new V(0,.082f,.22f)*metre;
                    Coated(tipper[lod+3],35+lod,0,floor,incline,
                        new V(.81f,fill*.59f*Mathf.Sqrt(left),.82f*left)*size);
                }
                if(progress>.41f&&progress<.83f&&rig.Size<=18)
                {
                    V lip=hinge+incline*new V(0,1.35f*metre,-.142f*metre);
                    V throat=position+rot*new V(0,.071f,-.926f);
                    int stones=Mathf.Max(4,(far||Low?12:32)*e.cargo/72);
                    for(int j=0;j<stones;j++)
                    {
                        float t=(progress-.41f-.308f*j/stones)/.112f;
                        if(t<=0||t>=1)continue;
                        float x=(j*29%19-9)*.021f;
                        V rock=V.LerpUnclamped(lip,throat,t)+rot*new V(x,(lip.y-throat.y)*t*(1-t),0);
                        Use(ModelYard.OreChunk,0,0,true).Add(Matrix4x4.TRS(rock,
                            rot*Quaternion.Euler(t*253,j*51,t*116),V.one*(.083f+.016f*(j%4))));
                    }
                }
            }
            if(lod!=0)return;
            float warn=ReduceFlash?.38f:.52f+.26f*Mathf.Sin((tick+alpha)*.6f+e.id);
            for(int sign=-1;sign<=1;sign+=2)
            {
                var lamp=position+rot*(new V(sign*1.08f,3.216f,3.466f)*metre);
                Coated(Scrap(BeaconCase),BeaconCase,0,lamp,rot,s,false,Loss.Fixture);
                if((wear.gone&Loss.Fixture)==0)air.Lamp(lamp,Amber,warn,.114f,false);
                air.Lamp(position+rot*(new V(sign*1.126f,1.13f,3.97f)*metre),new Color(1,.86f,.68f),.51f,.123f,false);
            }
        }
    }
}
