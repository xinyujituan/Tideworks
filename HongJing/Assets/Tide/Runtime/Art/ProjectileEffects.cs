using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        void FlushRounds(Batch batch)
        {
            batch.Flush();
            Batches+=batch.calls;
            batch.calls=0;
        }

        void DrawRound(ref Effect shot,Snapshot view,float t,float dt,float pixel)
        {
            if(shot.victim>0&&!shot.fatal)
            {
                // Follow a moving target only while it is actually visible.
                // Losing sight freezes the last known endpoint.
                var target=view.Find(shot.victim);
                if(target.id==0)shot.victim=0;
                else
                {
                    V at=Locate(target);
                    if((at-shot.anchor).sqrMagnitude<9)
                    {
                        shot.b+=at-shot.anchor;
                        shot.anchor=at;
                    }
                    else shot.victim=0;
                }
            }
            Kind k=shot.source;
            V a=shot.a,b=shot.b;
            if(t>=1)
            {
                // Crossing the end in one long frame still lands exactly once.
                if(shot.secondary)return;
                bool airburst=b.y>1.66f;
                bool wreck=shot.fatal&&!shot.infantry;
                if(wreck&&shot.fragments)ImpactFragments(view,shot);
                if(wreck&&!airburst)
                    air.Hit(new V(shot.anchor.x,.083f,shot.anchor.z),true,shot.building);
                else air.Burst(k,b,airburst,wreck);
                SoundAt(wreck?Cue.Breakup:Cue.Glance,b,wreck?(shot.building?1.23f:.925f):.86f);
                return;
            }
            float previous=Mathf.Max(0,(shot.t-dt)/shot.life);
            V nose=Ordnance.Position(k,a,b,shot.course,t);
            if(!air.RoundVisible(nose))return;
            bool missile=AirOps.FixedWing(k);
            float length=Ordnance.FlightLength(k,pixel,t);
            V axis=Ordnance.Direction(k,a,b,shot.course,t);
            // At the farthest zoom the tracer carries the silhouette. Do
            // not submit subpixel geometry or a draw per shot on older GPUs.
            bool model=pixel<=(missile?.071f:.043f)&&(!Low||pixel<.037f)&&
                       (SystemInfo.supportsInstancing||pixel<.025f);
            if(model)
            {
                var rot=Ordnance.Attitude(axis,shot.wingUp,t);
                (missile?missiles:shells).Add(Matrix4x4.TRS(nose,rot,V.one*length));
            }
            air.WakeRound(k,a,b,shot.course,nose,axis,model?length:0,previous,t,shot.color);
        }
    }

    internal sealed partial class Aerosols
    {
        internal bool RoundVisible(V at)=>Onscreen(at,2.5f);

        internal void WakeRound(Kind kind,V a,V b,V course,V nose,V axis,float length,
                                float previous,float t,Color tint)
        {
            bool missile=AirOps.FixedWing(kind),large=kind==Kind.Bastion||Ordnance.HighArc(kind);
            float gain=gentle?.38f:1;
            V tail=nose-axis*length;
            if(missile)
            {
                float burn=Mathf.SmoothStep(.2f,1,t*8);
                float flame=(kind==Kind.Tempest?.48f:.335f)*burn;
                Beam(tail-axis*flame,tail,.065f,Fire,gain*.94f);
                Beam(tail-axis*(flame*.66f),tail,.029f,Headlight,gain);
                Billboard(tail,.143f,Mode.Glow,Ember,gain*burn*.91f);
                if(!minimal&&!far)
                {
                    // Emit at fixed fractions of the flight, independent of FPS.
                    int count=Mathf.Clamp(Mathf.CeilToInt((b-a).magnitude*2.1f),6,17);
                    for(int i=Mathf.FloorToInt(previous*count)+1;i<=Mathf.FloorToInt(t*count);i++)
                    {
                        float u=i/(float)count;
                        V centre=Ordnance.Position(kind,a,b,course,u);
                        V tangent=Ordnance.Direction(kind,a,b,course,u);
                        Add(KindFx.Smoke,centre-tangent*(length+.18f),new V(.166f,.244f,.074f),
                            .318f+Sample()*.17f,.094f+Sample()*.056f,Fade(C(0xd9dedb),.62f));
                    }
                    if(!gentle)Bounce(tail,1.04f,Ember,.63f*burn);
                }
                if(length==0)Beam(nose-axis*.22f,nose,.032f,White,gain);
                return;
            }
            float trail=large?.636f:.421f;
            Beam(tail-axis*trail,tail,large?.045f:.028f,tint,gain*.82f);
            Beam(tail-axis*(trail*.42f),tail,.016f,Headlight,gain);
            Billboard(tail,large?.109f:.082f,Mode.Glow,Ember,gain*.76f);
            if(length==0)Billboard(nose,.081f,Mode.Glow,Headlight,gain);
            float kick=Mathf.Clamp01(1-t*3.7f)*gain;
            if(kick>0)
            {
                V bore=Ordnance.Direction(kind,a,b,course,0);
                float size=large?.491f:.33f;
                Billboard(a,size,Mode.Glow,Ember,kick);
                Beam(a,a+bore*(size*.86f),size*.173f,Headlight,kick);
                if(!far&&!minimal)
                {
                    Billboard(a+bore*.13f,size*.63f,Mode.Flare,Headlight,kick*.74f,t);
                    if(!gentle)Bounce(a,1.84f,Ember,2.3f*kick);
                }
            }
        }

        internal void Burst(Kind source,V at,bool airborne,bool fatal)
        {
            if(!Onscreen(at,3))return;
            bool rocket=AirOps.FixedWing(source);
            float r=fatal?1.05f:source==Kind.Tempest?.986f:rocket?.716f:
                Ordnance.HighArc(source)?.76f:source==Kind.Bastion?.567f:.417f;
            Add(KindFx.Detonation,at,V.up*.47f,rocket?.35f:.238f,r,Fade(White,.92f));
            if(far||minimal)return;
            if(!gentle&&!airborne&&at.y<.76f)
                Add(KindFx.Ripple,new V(at.x,.069f,at.z),V.zero,.324f,r*1.79f,Ember);
            Add(KindFx.Smoke,at,V.up*(1.15f*r)+V.right*.38f,.837f,r*.78f,Fade(Fog,.91f));
            int sparks=rocket?9:5;
            for(int i=0;i<sparks;i++)
            {
                float angle=2.4f*i+Sample()*.46f;
                var side=new V(Mathf.Cos(angle),0,Mathf.Sin(angle));
                var drift=side*(1.88f+Sample()*3.78f)+V.up*(.94f+Sample()*4.2f);
                Add(KindFx.Ember,at,drift*r,.26f+Sample()*.25f,.018f+Sample()*.018f,i%3==0?Headlight:Fire);
                if(rocket&&i<3)
                    Add(KindFx.Detonation,at+side*(.22f*r),side*.77f+V.up*.667f,.282f+Sample()*.125f,
                        r*(.47f+Sample()*.23f),Fade(Ember,.68f));
            }
        }
    }
}
