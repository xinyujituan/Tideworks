using System;
using Tide.Sim;
using UnityEngine;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        // Only Pose records from the filtered snapshot can initiate a loss.
        // Re-entering vision, changing seats and replay seeks start at rest.
        [Flags] enum Loss:byte { None=0, Fixture=1, Weapon=2, Panel=4, Hit=8 }
        struct WearState
        {
            public int tick,sequence;
            public byte hull,gun;
            public Loss gone,pending;
        }
        WearState wear;
        int wearSeed;
        V wearOrigin;
        void TrackWear(ref Pose p,in EntityState e,bool spawn,int tick)
        {
            if(e.kind==Kind.Ore||e.kind==Kind.Jetpack||IsInfantry(e.kind)||
               e.maxHp<=0||(Catalog.Get(e.kind).building&&e.progress<1000))
            {
                p.wear=default;
                return;
            }
            ref var w=ref p.wear;
            int hp=Mathf.Clamp(Mathf.RoundToInt(100f*(e.maxHp-e.hp)/e.maxHp),0,100);
            int gun=Mathf.Clamp(e.weaponDamage,0,100);
            Loss lost=Loss.None;
            if(hp>=62||gun>=70)lost|=Loss.Fixture;
            if(hp>=79)lost|=Loss.Panel;
            if(FieldDamage.Disabled(e))lost|=Loss.Weapon;
            if(spawn){w.pending=Loss.None;w.sequence=0;}
            else
            {
                var change=lost&~w.gone;
                bool hit=e.lastHit>0&&e.lastHit!=p.lastHit&&tick-e.lastHit<=5;
                if(hit||gun>w.gun||change!=Loss.None)
                {
                    w.tick=tick;
                    w.pending|=change|Loss.Hit;
                }
                w.pending&=lost|Loss.Hit;
            }
            w.gone=lost;
            w.hull=(byte)hp;
            w.gun=(byte)gun;
        }

        void BeginWear(ref Pose p,in EntityState e,V origin,Quaternion facing,int tick,bool far,float dt)
        {
            wear=p.wear;
            if((wear.hull|wear.gun)==0){p.wear=wear=default;return;}
            wearSeed=e.id;
            wearOrigin=origin;
            if(wear.pending==Loss.None)return;
            // Keep newly damaged panels on the vehicle up to the impact
            // frame. A later hit must not postpone a pending release again.
            int sequence=wear.sequence!=0?wear.sequence:shots.Sequence(e.id,e.lastHit);
            if(sequence>0 && effectIndex-sequence<effects.Length)
            {
                ref var round=ref effects[(sequence-1)%effects.Length];
                if(round.round && round.victim==e.id && round.t+dt<round.life)
                {
                    p.wear.sequence=sequence;
                    p.wear.tick=tick;
                    wear.gone&=~wear.pending;
                    wear.pending=Loss.None;
                    return;
                }
                wear.tick=tick;
            }
            p.wear.pending=Loss.None;
            p.wear.sequence=0;
            if(tick-wear.tick>5||rig.Size>(Low?10:20)){wear.pending=Loss.None;return;}
            bool building=Catalog.Get(e.kind).building;
            int count=Low||far?2:wear.pending==Loss.Hit?3:6;
            float spread=building?Catalog.Get(e.kind).size*.37f:.27f;
            float height=building?1.16f:Catalog.Get(e.kind).air?.02f:.376f;
            var side=Quaternion.AngleAxis((e.id*73+e.lastHit*49)%360,V.up)*V.forward;
            var point=origin+facing*(side*spread)+V.up*height;
            Scatter(point,tick,e.id,count,building);
        }
        void EndWear()=>wear=default;

        // The original _Pose.xy channels remain available to tracks and
        // wheels. Undamaged batches keep their original sample allocation.
        void DrawWearable(Mesh mesh,int id,Material paint,bool cast,Matrix4x4 transform,
            Vector4 drive=default,bool track=false,Loss role=Loss.None)
        {
            if((wear.gone&role)!=0)
            {
                if((wear.pending&role)!=0)
                    Eject(mesh,id,paint,transform,wearOrigin,wear.tick,wearSeed+id,true);
                return;
            }
            float distress=Mathf.Max(wear.hull*.01f,wear.gun*(role==Loss.Weapon?.01f:.003f));
            if(distress>0)
            {
                drive.z=distress;
                drive.w=Seed(wearSeed);
                track=true;
                id=~id;
            }
            if(!batches.TryGetValue(id,out var batch))
                batches[id]=batch=new Batch(camera,mesh,paint,cast,track);
            if(track)batch.Add(transform,drive);
            else batch.Add(transform);
        }

        const int Shard=18400,Plate=18401,Socket=18402,BeaconCase=18403;
        Mesh Scrap(int key)
        {
            // models owns these four meshes and disposes them with the renderer.
            if(models.TryGetValue(-key,out var found))return found;
            var h=new Hull{Far=true};
            Color edge=C(0x8b8877,6f/255),dark=C(0x252928,7f/255),steel=C(0x515956,6f/255);
            if(key==Socket)
            {
                h.Drum(0,-.08f,0,.215f,.113f,.192f,steel,12);
                h.Drum(0,.033f,0,.167f,.006f,.164f,dark,12);
                h.Hoop(0,.039f,0,.19f,.021f,edge,12);
                for(int j=0;j<6;j++)
                {
                    float a=j*Mathf.PI/3;
                    h.Drum(Mathf.Cos(a)*.179f,.038f,Mathf.Sin(a)*.179f,.009f,.019f,.007f,steel,5);
                }
            }
            else if(key==BeaconCase)
            {
                h.Pod(0,-.017f,0,.094f,.036f,.157f,steel,.82f,.42f);
                h.Pod(0,.018f,0,.068f,.014f,.085f,dark,.83f);
                h.Pod(0,.032f,0,.055f,.009f,.071f,edge,.92f);
            }
            else if(key==Plate)
            {
                h.Pod(0,-.009f,0,.189f,.018f,.117f,steel,.91f,.43f,0,.006f);
                h.Rod(new V(-.073f,.015f,-.034f),new V(.082f,.015f,-.034f),.011f,edge);
                h.Rod(new V(.079f,.015f,-.034f),new V(.094f,.062f,.023f),.013f,dark);
                h.Face(new V(-.095f,-.009f,.058f),new V(-.095f,-.009f,-.058f),
                    new V(.095f,-.009f,-.058f),new V(.095f,-.009f,.058f),dark);
            }
            else
            {
                V a=new V(-.063f,.006f,-.025f),b=new V(.058f,0,-.013f),c=new V(-.028f,.01f,.047f);
                h.Triangle(a,b,c,steel);
                h.Triangle(b,c,new V(.032f,-.032f,.021f),edge);
            }
            var result=h.Finish("战损件 "+key);
            models.Add(-key,result);
            return result;
        }
        void EmptyRing(V mount,Quaternion facing,float size)
        {
            if((wear.gone&Loss.Weapon)==0)return;
            Coated(Scrap(Socket),Socket,0,mount,facing,V.one*size);
        }

        // Ballistics are evaluated in simulation time without a Rigidbody or
        // a GameObject per fragment. A fixed buffer bounds work after a volley.
        struct Fragment
        {
            public Mesh mesh;
            public Material paint;
            public int id,tick,cell;
            public V start,centre,size,velocity,axis;
            public Quaternion turn;
            public float spin,contact,bounce,rest,seed;
            public bool equipment;
        }
        readonly Fragment[] fragments=new Fragment[128];
        int fragmentHead,fragmentCount;
        const float Gravity=9.7f,TTL=3.15f;
        static float Seed(int id)=>((unchecked(id*1664525+1013904223)>>8)&65535)/65535f;
        void ResetFragments()
        {
            fragmentHead=fragmentCount=0;
            Array.Clear(fragments,0,fragments.Length);
            EndWear();
        }
        int DebrisCell(V point)
        {
            if(motionMap==null)return -1;
            int x=Mathf.RoundToInt(point.x),z=Mathf.RoundToInt(point.z);
            return (uint)x<motionMap.width&&(uint)z<motionMap.height?z*motionMap.width+x:-1;
        }
        void Eject(Mesh model,int id,Material paint,Matrix4x4 transform,V origin,int tick,int key,bool equipment)
        {
            int cell=DebrisCell(origin);
            if(cell<0)return;
            int i=(fragmentHead+fragmentCount)%fragments.Length;
            if(fragmentCount==fragments.Length)fragmentHead=(fragmentHead+1)%fragments.Length;
            else fragmentCount++;
            var size=transform.lossyScale;
            var mid=model.bounds.center;
            V start=transform.MultiplyPoint3x4(mid);
            float rand=Seed(unchecked(key*157+tick*47));
            float phase=Seed(unchecked(key*827+tick*97))*6.2831853f;
            V outward=start-origin;
            outward.y=0;
            var radial=new V(Mathf.Cos(phase),0,Mathf.Sin(phase));
            var dir=(radial+outward.normalized*.73f).normalized;
            float speed=(equipment?1.61f:1.23f)+rand*1.45f;
            float vy=(equipment?2.6f:1.56f)+1.27f*(1-rand);
            float ground=Mathf.Clamp(model.bounds.extents.y*size.y*.57f,.012f,.127f);
            float hit=Mathf.Sqrt(vy*vy+2*Gravity*Mathf.Max(.01f,start.y-ground));
            fragments[i]=new Fragment{
                tick=tick,cell=cell,mesh=model,paint=paint,id=id,
                start=start,centre=V.Scale(mid,size),size=size,turn=transform.rotation,
                velocity=dir*speed+V.up*vy,axis=new V(dir.z,.433f,-dir.x).normalized,
                spin=(equipment?239:546)+183*rand,contact=(vy+hit)/Gravity,
                bounce=hit*(equipment?.17f:.26f),rest=ground,seed=rand,equipment=equipment
            };
        }

        void Scatter(V point,int tick,int key,int count,bool large)
        {
            for(int j=0;j<count;j++)
            {
                int kind=j%3==0?Plate:Shard;
                float size=(large?1.54f:1f)*(.67f+Seed(key+j*77)*.77f);
                var q=Quaternion.Euler(j*21,key*73+j*137,29);
                Eject(Scrap(kind),1000000+kind*32+16,surface[0],
                      Matrix4x4.TRS(point,q,V.one*size),point,tick,key*307+j*149,false);
            }
        }
        void BreakMachine(Snapshot view,in SimEvent hit,int previousCount,float alpha)
        {
            if(hit.type==Kind.Ore||hit.type==Kind.None||rig.Size>(Low?11:23))return;
            // Require the previous visible pose as well as the Destroyed event.
            int lo=0,hi=previousCount-1;
            while(lo<=hi)
            {
                int i=(lo+hi)/2;
                ref var old=ref nextPose[i];
                if(old.id<hit.entity){lo=i+1;continue;}
                if(old.id>hit.entity){hi=i-1;continue;}
                V at=V.LerpUnclamped(old.start,old.end,alpha);
                bool building=Catalog.Get(hit.type).building;
                var pos=at+V.up*(building?1.06f:Catalog.Get(hit.type).air?0:.38f);
                int cell=DebrisCell(at);
                if(view.fog==null||(uint)cell>=view.fog.Length||view.fog[cell]!=2)return;
                // A fatal hit can arrive in the same snapshot as the launch.
                // Keep the previous-pose visibility check, but delay debris
                // until the displayed projectile reaches the hull.
                int sequence=shots.Sequence(hit.entity,hit.tick);
                if(sequence>0 && effectIndex-sequence<effects.Length)
                {
                    ref var round=ref effects[(sequence-1)%effects.Length];
                    if(round.round && round.fatal && round.victim==hit.entity)
                    {
                        round.fragments=true;
                        if(Catalog.Get(hit.type).air)round.b=pos;
                        break;
                    }
                }
                Scatter(pos,hit.tick,hit.entity,Low?4:building?15:9,building);
                break;
            }
        }

        void ImpactFragments(Snapshot view,in Effect shot)
        {
            int cell=DebrisCell(shot.anchor);
            if(view.fog==null || (uint)cell>=view.fog.Length || view.fog[cell]!=2 || rig.Size>(Low?11:23))return;
            V origin=shot.anchor.y>.1f?shot.b:shot.anchor+V.up*(shot.building?1.06f:.38f);
            Scatter(origin,view.tick,shot.victim,Low?4:shot.building?15:9,shot.building);
        }
        void DrawFragments(Snapshot view,int width,int height,float alpha,float pixel)
        {
            if(fragmentCount==0)return;
            float clock=view.tick-1+alpha;
            while(fragmentCount>0&&clock-fragments[fragmentHead].tick>=TTL*World.Hz)
            {
                fragments[fragmentHead]=default;
                fragmentHead=(fragmentHead+1)%fragments.Length;
                fragmentCount--;
            }
            if(view.fog==null||rig.Size>(Low?13:23))return;
            int budget=Low?26:96,heavy=Low?5:16;
            float edge=1.32f/pixel;
            for(int j=fragmentCount-1;j>=0&&budget>0;j--)
            {
                ref var part=ref fragments[(fragmentHead+j)%fragments.Length];
                if((uint)part.cell>=view.fog.Length||view.fog[part.cell]!=2)continue;
                if(part.equipment&&heavy==0)continue;
                float t=Mathf.Max(0,(clock-part.tick)/World.Hz);
                float life=part.equipment?TTL:1.83f;
                if(t>=life)continue;
                float after=Mathf.Max(0,t-part.contact);
                float rebound=Mathf.Min(after,2*part.bounce/Gravity);
                float slide=Mathf.Min(t,part.contact)+rebound*.38f;
                var centre=part.start+part.velocity*slide;
                centre.y=after<=0?part.start.y+t*(part.velocity.y-.5f*Gravity*t):
                    part.rest+rebound*(part.bounce-.5f*Gravity*rebound);
                int cell=DebrisCell(centre);
                if((uint)cell>=view.fog.Length||view.fog[cell]!=2)continue;
                var screen=rig.Pixel(centre.x,centre.z,centre.y);
                if(screen.x < -edge||screen.x>width+edge||screen.y < -edge||screen.y>height+edge)continue;
                float fade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(life-.51f,life,t));
                var turn=Quaternion.AngleAxis(slide*part.spin,part.axis)*part.turn;
                float scale=1-fade*.97f;
                centre.y-=fade*part.rest;
                var matrix=Matrix4x4.TRS(centre-turn*(part.centre*scale),turn,part.size*scale);
                int id=~(part.id|16);
                if(!batches.TryGetValue(id,out var batch))
                    batches[id]=batch=new Batch(camera,part.mesh,part.paint,false,true);
                batch.Add(matrix,new Vector4(0,0,.94f,part.seed));
                budget--;
                if(part.equipment)heavy--;
            }
        }
    }
}
