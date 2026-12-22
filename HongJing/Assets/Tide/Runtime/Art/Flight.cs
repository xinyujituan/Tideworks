using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        // The banked Tempest can dip 0.87 tiles below centre. Keep its
        // lower wing clear of the 2.69-tile command mast even during a dive.
        internal const float FlightLevel=3.82f;

        void FitWings()
        {
            for(int lod=0;lod<3;lod++)
            {
                FieldKit3D.Get(Kind.Glider,"Hull",lod);
                FieldKit3D.Get(Kind.Wisp,"Hull",lod);
                FieldKit3D.Get(Kind.Drone,"Hull",lod);
                FieldKit3D.Get(Kind.Tempest,"Hull",lod);
                FieldKit3D.Get(Kind.Rotor,"Hull",lod);
                FieldKit3D.Get(Kind.Rotor,"Rotor",lod);
                FieldKit3D.Get(Kind.Rotor,"Tail",lod);
            }
        }
        internal static float Altitude(EntityState e)=>e.flight==FlightStage.None?FlightLevel:
            Mathf.Lerp(ParkHeight(e.kind),FlightLevel,e.altitude*.001f);
        static float WingSpan(Kind kind)=>kind==Kind.Rotor?1.62f:kind==Kind.Jetpack?.43f:
            kind==Kind.Drone?.488f:kind==Kind.Tempest?1.502f:kind==Kind.Wisp?.719f:.944f;

        // Wisp's starboard wing extends a little past its port counterpart.
        // Attach the lights to the actual tip rails, also on damaged wings.
        static V WingLight(bool bomber,bool quick,int s)
        {
            if(bomber)return new V(11.58f*s,-.145f,-3.94f);
            if(quick)return s<0?new V(-4.31f,.132f,-2.13f):new V(4.64f,.098f,-1.98f);
            return new V(6.60f*s,.128f,-1.56f);
        }

        void Fly(ref Pose pose,EntityState e,int side,int team,V pos,Quaternion course,float cell,bool far,float dt,float alpha)
        {
            bool drone=e.kind==Kind.Drone,quick=e.kind==Kind.Wisp||drone,bomber=e.kind==Kind.Tempest;
            int detail=far||rig.Size>19||cell>.036f?2:Low||cell>.016f||rig.Size>7?1:0;
            float size=Ordnance.AirframeScale(e.kind);
            float elevation=pos.y-ParkHeight(e.kind);
            float h=Mathf.Clamp01(elevation/(FlightLevel-ParkHeight(e.kind)));
            float level=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,.88f,h));
            bool moving=(pose.start-pose.end).sqrMagnitude>.0001f;
            bool departure=e.flight==FlightStage.Takeoff,landing=e.flight==FlightStage.Landing;
            // Scale bank by angular speed. An infrequent network snapshot
            // must not roll the wings harder than a local 20 Hz battle.
            float rate=Mathf.DeltaAngle(pose.yaw,pose.toYaw)/interval;
            float target=moving?Mathf.Clamp(-rate*.16f,-29,29):0;
            pose.bank=Mathf.Lerp(pose.bank,target,1-Mathf.Exp(-dt*(bomber?6.1f:9.6f)));
            float tick=priorTick-(1-alpha)*interval*World.Hz;
            float roll=pose.bank+Mathf.Sin(tick*.067f+e.id*.367f)*.76f;
            float damage=Mathf.InverseLerp(60,100,wear.hull);
            if(damage>0)
                roll=Mathf.Clamp(roll+damage*3.2f*Mathf.Sin(tick*.237f+e.id),-29.76f,29.76f);
            float climb=-1.35f*level;
            // Rotate into the climb, level off, and flare ahead of wheel
            // contact. Both endpoints have neutral pitch on the apron.
            float arc=4*h*(1-h);
            if(departure)climb-=11.2f*arc;
            if(landing)climb+=7.4f*arc-3.8f*Mathf.Sin(Mathf.Min(1,5*h)*Mathf.PI);
            float since=tick-e.lastAction;
            if(!quick&&e.lastAction>0&&since>=0&&since<12)
                climb-=Mathf.Sin(since*(Mathf.PI/12))*(bomber?5.6f:2.2f)*level;
            if(drone&&e.order==Op.Attack)
            {
                float range=Vector2.Distance(new Vector2(e.dx,e.dz),new Vector2(e.x,e.z));
                climb+=Mathf.Clamp01((5-range)/4)*33;
            }
            var rot=course*Quaternion.Euler(climb,0,roll*level);
            if(pose.muzzleEvent>0)
            {
                int shot=pose.muzzleEvent;
                pose.muzzleEvent=0;
                if(effectIndex-shot<effects.Length)
                {
                    ref var round=ref effects[(shot-1)%effects.Length];
                    if(round.round&&round.source==e.kind&&round.t==0)
                    {
                        round.a=pos+rot*Ordnance.Rail(e.kind,pose.rail);
                        round.course=rot*V.forward;
                        round.wingUp=rot*V.up;
                    }
                }
            }
            if(elevation<1.25f)
                LandingGear(e.kind,pos,rot,detail,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.27f,1.25f,elevation)));
            FieldPart(e.kind,"Hull",detail,team,pos,rot,V.one*size);
            if(AirOps.FixedWing(e.kind)&&detail<2&&!Low&&SystemInfo.supportsInstancing)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    V rail=Ordnance.Rail(e.kind,s),mount=Ordnance.PylonBase(e.kind,rail);
                    pylons.Add(Matrix4x4.TRS(pos+rot*mount,rot,Ordnance.PylonSize(e.kind,mount)));
                    if(Ordnance.Loaded(e.cargo,s,pose.rail,e.lastAction>0?since:World.Hz))
                        missiles.Add(Matrix4x4.TRS(pos+rot*rail,rot,V.one*Ordnance.Length(e.kind,0)));
                }
            }
            // Keep the hot cone through every LOD. A parked/rearming jet
            // has shut down its engine. A landing jet throttles back to idle.
            bool running=e.flight!=FlightStage.Ready&&e.flight!=FlightStage.Rearming&&
                (e.flight!=FlightStage.None||moving);
            if(!running&&detail!=0)return;
            float pass=e.lastAction>0&&since>=0?Mathf.Clamp01(1-since/18):0;
            float throttle=departure?1-.24f*h:landing?.69f*h:.76f+.24f*pass;
            float scale=size/6;
            if(drone)scale*=.54f;
            float x=quick?0:bomber?2.65f:1.256f;
            float z=quick?-5.92f:bomber?-6.224f:-5.971f;
            float y=quick?.028f:bomber?-.052f:-.018f;
            float radius=(quick?.696f:bomber?.565f:.724f)*scale;
            V aft=rot*V.back;
            for(int s=-1;s<=1;s+=2)
            {
                if(running&&(!quick||s<0))
                {
                    V nozzle=pos+rot*(new V(s*x,y,z)*scale);
                    float phase=Mathf.Repeat(tick*.079f+e.id*.337f+s*.187f,1);
                    // A damaged engine trails a shorter, uneven plume. Keep
                    // the same engine affected throughout turns and LOD changes.
                    float power=throttle;
                    if(damage>0&&(quick||s==((e.id&1)==0?-1:1)))
                        power*=1-damage*(ReduceFlash?.48f:.48f+.17f*Mathf.Sin(tick*.47f+e.id));
                    float length=(bomber?1.19f:quick?1.02f:1.11f)*power;
                    if(!ReduceFlash)length*=1+.044f*Mathf.Sin(phase*2*Mathf.PI);
                    air.Afterburner(nozzle,aft,radius,length,power,phase);
                }
                if(detail==0)
                {
                    var anchor=WingLight(bomber,quick,s);
                    if(drone)anchor=V.Scale(anchor,new V(.68f/.54f,.61f/.54f,1));
                    V lamp=pos+rot*(anchor*scale);
                    var loss=s<0?Loss.Fixture:Loss.Panel;
                    Coated(Scrap(BeaconCase),BeaconCase,0,lamp,rot,V.one*size,false,loss);
                    if((wear.gone&loss)==0)
                        air.Lamp(lamp,s<0?new Color(1,.116f,.045f):new Color(.126f,.933f,.692f),.329f,.083f,false);
                }
            }
        }
    }
}
