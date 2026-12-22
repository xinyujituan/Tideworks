using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
using Object=UnityEngine.Object;
namespace Tide.Client
{
    // One streaming buffer. Simulation, inputs and visibility never depend on particles.
    internal sealed partial class Aerosols:IDisposable
    {
        enum Mode { Shade,Glow,Streak,Flare,Cloud,Reflection,Track,Scorch,Pressure,Shard,Jet }
        enum KindFx { Dust,Smoke,Detonation,Trail,Ember,Hit,Vent,Cinders,Ripple,Chip }
        struct Particle
        {
            public KindFx kind;
            public V at,vel;
            public float time,life,scale,seed;
            public Color paint;
        }
        readonly Mesh surface=new Mesh{name="港雾 / 碎屑 / 尾迹",indexFormat=IndexFormat.UInt32};
        readonly Material shader;
        readonly RenderParams props;
        readonly List<V> vertices=new List<V>(24576);
        readonly List<Color32> colors=new List<Color32>(24576);
        readonly List<Vector4> coords=new List<Vector4>(24576);
        readonly List<int> triangles=new List<int>(36864);
        readonly Particle[] pool=new Particle[2048];
        // Recent visible bursts share a local smoke budget. Repeated impacts
        // must not build up an opaque layer across either side of the fight.
        readonly Vector4[] wakes=new Vector4[24];
        int wakeCursor;
        float elapsed;
        float PlumeWeight(V point,out float exposure)
        {
            float fog=0,brightness=0;
            for(int j=0;j<wakes.Length;j++)
            {
                var b=wakes[j];
                float remaining=b.w-elapsed;
                if(remaining<=0)continue;
                var gap=point-new V(b.x,b.y,b.z);
                float u=V.Dot(gap,east),v=V.Dot(gap,north);
                fog+=Mathf.Clamp01(1-u*u*.075f-v*v*.103f)*Mathf.Min(1,remaining*1.12f);
                // Adjacent hits can be several vehicle lengths apart. Give
                // the first pulse precedence until it has cooled, retaining
                // the independent debris, impact ring and smoke at each site.
                float across=Mathf.Clamp01(1-u*u*.006f-v*v*.008f);
                brightness+=across*Mathf.SmoothStep(0,1,(remaining-.846f)*4.06f);
            }
            wakes[wakeCursor]=new Vector4(point.x,point.y,point.z,elapsed+1.531f);
            wakeCursor=(wakeCursor+1)%wakes.Length;
            exposure=Mathf.Max(.143f,1/(1+brightness*3.03f));
            return (gentle?.66f:1)/(1+1.31f*fog);
        }
        readonly CommandCamera rig;
        readonly Transform camera;
        readonly Texture2D noise;
        readonly System.Random random=new System.Random(124);
        V east,north,look;
        float px;
        int next,active;
        const int lightSlots=4;
        readonly Vector4[] sources=new Vector4[lightSlots],tints=new Vector4[lightSlots];
        static readonly int lightCount=Shader.PropertyToID("_TideLightCount");
        static readonly int positions=Shader.PropertyToID("_TideLightPos");
        static readonly int colours=Shader.PropertyToID("_TideLightTint");
        int lit;
        void Bounce(V p,float radius,Color tint,float energy)
        {
            if(far||minimal||gentle||energy<.15f)return;
            int slot=lit;
            float weakest=float.MaxValue;
            int weakestSlot=-1;
            for(int j=0;j<lit;++j)
            {
                Vector4 a=sources[j];
                if((new V(a.x,a.y,a.z)-p).sqrMagnitude<1.85f)
                {
                    if(a.w>=energy)return;
                    slot=j;
                    break;
                }
                if(a.w<weakest){weakest=a.w;weakestSlot=j;}
            }
            if(slot==lightSlots)
            {
                if(energy<=weakest)return;
                slot=weakestSlot;
            }
            if(slot==lit)lit++;
            sources[slot]=new Vector4(p.x,p.y,p.z,energy);
            tints[slot]=new Vector4(tint.r*tint.r,tint.g*tint.g,tint.b*tint.b,1/(radius*radius));
        }
        void UploadLight()
        {
            if(lit!=0)
            {
                Shader.SetGlobalVectorArray(positions,sources);
                Shader.SetGlobalVectorArray(colours,tints);
            }
            Shader.SetGlobalFloat(lightCount,lit);
        }
        bool minimal,gentle,far;
        public int ParticleCount=>active;
        public bool Submitting {get;private set;}
        static readonly Color Fog=C(0x424651), Dust=C(0xb8a391), Headlight=C(0xffd395), Fire=C(0xff7821), Ember=C(0xffaa44),
            Soot=C(0x121722), Snow=C(0x8cbacf), ShadowTint=C(0x0d111a), RimLight=C(0x41d7fa);
        public Aerosols(CommandCamera rig)
        {
            this.rig=rig;camera=rig.Output.transform;
            shader=new Material(Resources.Load<Shader>("Tide/Aerosol"));
            props=new RenderParams(shader){camera=rig.Output};
            surface.MarkDynamic();
            const int size=128;
            noise=new Texture2D(size,size,TextureFormat.RGB24,true,true){name="流动密度 / 扰动 / 边光",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};
            var pixels=new Color32[size*size];
            float Periodic(float x,float y,int n,float seed)
            {
                float a=seed+x*n,b=seed+y*n;
                float l=x*x*(3-2*x),r=y*y*(3-2*y);
                return Mathf.Lerp(Mathf.Lerp(Mathf.PerlinNoise(a,b),Mathf.PerlinNoise(a-n,b),l),
                    Mathf.Lerp(Mathf.PerlinNoise(a,b-n),Mathf.PerlinNoise(a-n,b-n),l),r);
            }
            for(int j=0;j<size;j++)for(int i=0;i<size;i++)
            {
                float x=i/(float)size,y=j/(float)size;
                float l=Periodic(x,y,4,10.22f),m=Periodic(x,y,12,8.91f),s=Periodic(x,y,27,3.07f);
                float a=l*.62f+m*.25f+s*.13f;
                pixels[j*size+i]=new Color((a-.5f)*1.65f+.5f,m*.67f+s*.33f,1-a);
            }
            noise.SetPixels32(pixels);noise.Apply(true,true);
            Shader.SetGlobalTexture("_Mist",noise);
        }
        public void Clear(){Array.Clear(pool,0,pool.Length);Array.Clear(wakes,0,wakes.Length);wakeCursor=next=0;elapsed=0;active=lit=0;UploadLight();}
        public void Reset(bool low,bool reduce)
        {
            east=camera.right;north=camera.up;look=camera.forward;px=rig.UnitsPerPixel;
            gentle=reduce;minimal=low;far=rig.Size>23;
            active=lit=0;
        }
        public void Dispose(){Object.Destroy(surface);Object.Destroy(shader);Object.Destroy(noise);}
        void Quad(V center,V right,V up,Mode m,Color c,float alpha,float seed=0)
        {
            if(alpha<=.006f||vertices.Count>=32764)return;
            int index=vertices.Count;
            vertices.Add(center-right-up);vertices.Add(center+right-up);vertices.Add(center+right+up);vertices.Add(center-right+up);
            var ink=(Color32)Fade(c,alpha);colors.Add(ink);colors.Add(ink);colors.Add(ink);colors.Add(ink);
            coords.Add(new Vector4(-1,-1,(int)m,seed));coords.Add(new Vector4(1,-1,(int)m,seed));
            coords.Add(new Vector4(1,1,(int)m,seed));coords.Add(new Vector4(-1,1,(int)m,seed));
            triangles.Add(index);triangles.Add(index+1);triangles.Add(index+2);
            triangles.Add(index);triangles.Add(index+2);triangles.Add(index+3);
        }
        void Billboard(V p,float radius,Mode m,Color c,float a,float seed=0)=>Quad(p,east*radius,north*radius,m,c,a,seed);
        void Beam(V a,V b,float width,Color c,float lum)
        {
            V v=b-a,side=V.Cross(v,look).normalized*Mathf.Max(width,px*2.44f);
            Quad((a+b)*.5f,v*.5f,side,Mode.Streak,c,lum);
        }
        public void Ground(V center,float w,float d,Quaternion q,float alpha,float shape=0)
        {
            Quad(center,q*V.right*w,q*V.forward*d,Mode.Shade,ShadowTint,alpha,shape);
        }
        public void Lamp(V p,Color c,float power=1,float radius=.37f,bool reflect=true)
        {
            if(far||minimal)return;
            Billboard(p-look*.085f,radius,Mode.Glow,c,power*.45f);
            if(reflect)
            {
                V low=new V(p.x,.039f,p.z);
                Quad(low,V.right*radius*1.9f,V.forward*radius*1.9f,Mode.Glow,c,power*.203f);
                float stretch=.868f+.337f*Mathf.Sin(p.x*1.79f+p.z*.613f);
                V a=V.ProjectOnPlane(-look,V.up).normalized*radius*(2.38f*stretch);
                Quad(low+a*.858f,east*radius*.521f,a,Mode.Reflection,c,power*.94f,p.z*.86f+p.x*.526f);
            }
        }
        // One camera-facing ribbon per exhaust, including the mobile LOD.
        // The nozzle stays attached to the banked airframe. No particle
        // object, light or additional draw call per engine.
        public void Afterburner(V port,V aft,float radius,float length,float throttle,float phase)
        {
            if(throttle<=.02f)return;
            var lateral=V.Cross(aft,look);
            lateral=lateral.sqrMagnitude<.0001f?east:lateral.normalized;
            float width=Mathf.Max(1.94f*radius,Mathf.Min(.27f,px*2.82f));
            var plume=aft*(.5f*length);
            Quad(port+plume,plume,lateral*width,Mode.Jet,Color.white,throttle,gentle?0:phase);
            if(!far&&!minimal&&px<.034f)
                Billboard(port-look*.053f,radius*2.26f,Mode.Glow,Headlight,throttle*.66f);
        }
        public void Street(V p)
        {
            if(far||minimal||!Onscreen(p,4))return;
            float salt=.837f+.145f*Mathf.Cos(p.x*1.28f+p.z*3.1f);
            Lamp(p,Ember,1.026f,.697f,false);
            if(!gentle)
                Quad(p-look*.202f,east*.611f,north*.038f,Mode.Streak,Headlight,.253f);
            var surfaceLight=new V(p.x,.047f,p.z);
            Quad(surfaceLight,V.right*2.92f,V.forward*2.92f,Mode.Glow,Ember,.262f*salt);
            Quad(surfaceLight,V.right*.91f,V.forward*.91f,Mode.Glow,Headlight,.103f*salt);
            var a=V.ProjectOnPlane(-look,V.up).normalized*(1.93f*salt);
            Quad(surfaceLight+a,east*(.522f*salt),a,Mode.Reflection,Ember,.952f*salt,p.x*9.29f);
        }
        public void Marker(Kind k,V pos,float lift,int id,int tick,bool wind)
        {
            if(far||minimal||lift<.95f)return;
            if(k==Kind.Core)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    Lamp(pos+new V(s*2.139f,.473f,-2.079f),s<0?Fire:Ember,s<0?.55f:.77f,s>0?.38f:.293f);
                    if(wind)
                    {
                        Lamp(pos+new V(1.846f*s,s>0?6.187f:5.769f,1.308f),Fire,.523f,.43f,false);
                        Lamp(pos+new V(.617f*s,3.979f,-1.191f),RimLight,.725f,.37f,false);
                    }
                    Lamp(pos+new V(s*.854f,.36f,-2.078f),s<0?Ember:Fire,s<0?.581f:1.028f,s<0?.498f:.814f);
                    Lamp(pos+new V(s*(wind?1.39f:1.7f),wind?.874f:.997f,wind?-2.22f:-2.107f),RimLight,.47f,.33f,false);
                }
                float flash=gentle?.52f:.51f+Mathf.Sin(Time.time*3.6f)*.29f;
                Lamp(pos+new V(.568f,7.804f,.088f),Fire,flash,.62f,false);
                Lamp(pos+new V(-.127f,5.08f,-.042f),Headlight,.73f,.57f,false);
            }
            if(k==Kind.Depot)
            {
                Lamp(pos+new V(-.685f,.935f,-1.63f),RimLight,.618f,.52f);
                Lamp(pos+new V(.949f,2.761f,-1.451f),Ember,.55f,.32f,false);
                Lamp(pos+new V(1.24f,.471f,-1.07f),Fire,.87f);
            }
            if(k==Kind.Yard)
            {
                Lamp(pos+new V(.89f,.63f,-2.087f),Ember,.8f,.57f);
                Lamp(pos+new V(-.89f,.63f,-2.087f),Ember,.8f,.57f);
            }
        }
        public void Running(V p,Quaternion q,Kind kind,bool moving)
        {
            if(far||minimal)return;
            float z=kind==Kind.Harvester?.89f:kind==Kind.Scout?.63f:.72f;
            for(int j=-1;j<=1;j+=2)
            {
                var a=p+q*new V(.296f*j,.34f,z);
                if(V.Dot(q*V.forward,look)<.35f)
                {
                    Billboard(a-look*.081f,.264f,Mode.Glow,Headlight,.618f);
                    if(px<.025f)
                        Quad(new V(a.x,.055f,a.z),east*.102f,q*V.forward*.48f,Mode.Reflection,Headlight,.57f,p.x);
                }
                if(moving)
                {
                    var end=p+q*new V(j*.35f,.03f,z+.31f);
                    Quad(end,q*V.right*.203f,q*V.forward*.514f,Mode.Glow,Headlight,.137f);
                }
            }
        }
        float Sample()=>(float)random.NextDouble();
        void Add(KindFx kind,V at,V vel,float life,float scale,Color c)
        {
            pool[next]=new Particle{at=at,vel=vel,scale=scale,life=life,kind=kind,paint=c,seed=Sample()*6.283f};
            if(++next==pool.Length)next=0;
        }
        bool Onscreen(V at,float extent=2)
        {
            var p=rig.Pixel(at.x,at.z,at.y);
            var r=extent/Mathf.Max(.0001f,rig.UnitsPerPixel);
            return p.x>=-r&&p.y>=-r&&p.x<Screen.width+r&&p.y<Screen.height+r;
        }
        public void Wake(V at,V delta,bool heavy)
        {
            if(far||minimal||!Onscreen(at))return;
            V dir=delta.normalized;
            V side=V.Cross(V.up,dir)*.332f;
            V rear=at-dir*.596f;
            Add(KindFx.Trail,rear+V.up*.026f,dir,heavy?5.82f:4.43f,.137f,CoalColor);
            float which=Sample()<.5f?-1:1;
            Add(KindFx.Dust,rear+side*which+V.up*.129f,new V(.206f,.316f,.023f)-dir*.469f,
                .749f+Sample()*.298f,heavy?.563f:.418f,Dust);
            if(px<.027f)
                Add(KindFx.Dust,rear-side*which+V.up*.088f,new V(.297f,.358f,.029f)-dir*.434f,
                    .522f+Sample()*.293f,heavy?.461f:.351f,C(0x91867c));
        }
        static Color CoalColor=>C(0x0c0f16);
        public void Exhaust(V at,bool fire)
        {
            if(far||minimal||!Onscreen(at))return;
            Add(KindFx.Vent,at,new V(.38f,.87f,.066f),1.683f+Sample()*.58f,fire?.585f:.485f,fire?Fog:C(0x9fabb9));
        }
        public void Hit(V p,bool fatal,bool building)
        {
            if(!Onscreen(p))return;
            float size=(building?1.405f:1.036f)*(fatal?1:.334f);
            float sparkWeight=1;
            if(fatal)
            {
                float plume=PlumeWeight(p,out float exposure);
                sparkWeight=.416f+.584f*exposure;
                float hot=.72f+.28f*exposure;
                Add(KindFx.Cinders,p+V.up*.032f,V.zero,10.6f,size*1.47f,Soot);
                Add(KindFx.Detonation,p+V.up*.32f,V.up*.61f,.61f*hot,size*1.08f*hot,Fade(White,exposure));
                Add(KindFx.Smoke,p+V.up*.385f,new V(.549f,2.587f,.079f),1.839f,size*.801f,Fade(Fog,plume));
                if(!far&&!minimal)
                {
                    if(!gentle)Add(KindFx.Ripple,p+V.up*.063f,V.zero,.584f,size*2.62f,Ember);
                    for(int i=0;i<7;i++)
                    {
                        float t=i*2.51f,d=size*(Sample()*.4f+.48f);
                        V side=new V(Mathf.Cos(t)*d,.15f,Mathf.Sin(t)*d);
                        if(i%2==0)
                            Add(KindFx.Smoke,p+side*.416f+V.up*.213f,V.up*(1.958f+Sample()*1.875f)+side*.515f+V.right*.419f,
                                1.162f+Sample()*.641f,d*.987f,Fade(i%3==0?C(0x606168):i%3==1?Fog:C(0x363740),plume));
                        Add(KindFx.Detonation,p+side*(.386f+Sample()*.536f),V.up*(.54f+Sample()*2.24f)+side*.63f,
                            (.24f+Sample()*.36f)*hot,d*.77f*hot,Fade(Ember,exposure*.746f));
                        if(i<2&&plume>.443f)Add(KindFx.Smoke,p+side*.47f+V.up*.376f,
                            V.up*(3.51f+Sample()*1.69f)+V.right*.514f,1.153f+Sample()*.67f,d*.664f,Fade(Fog,plume));
                        if(!gentle)
                        {
                            V v=side*(2.81f+Sample()*2.57f)+V.up*(1.616f+Sample()*3.73f);
                            Add(KindFx.Chip,p+side*.126f+V.up*.283f,v,1.078f+Sample()*.394f,
                                .036f+Sample()*.064f,i%3==0?C(0xa06734):C(0x484047));
                        }
                    }
                }
            }
            else Add(KindFx.Hit,p+V.up*.415f,V.up*.23f,.278f,size,Ember);
            int sparks=far||minimal?0:fatal?32:4;
            for(int i=0;i<sparks;i++)
            {
                float t=Sample()*6.283f,d=1.73f+Sample()*6.11f;
                var motion=new V(Mathf.Cos(t)*d,2.1f+Sample()*4.82f,Mathf.Sin(t)*d)*size;
                Add(KindFx.Ember,p+V.up*.365f,motion,.331f+Sample()*.44f,.013f+Sample()*.029f,
                    Fade(i%4==0?Headlight:Fire,sparkWeight));
            }
        }
        public void Weld(V p,float phase)
        {
            if(far||minimal)return;
            float intensity=gentle?.36f:.63f+Mathf.Sin(phase*3.173f)*.214f;
            Billboard(p,.259f,Mode.Glow,RimLight,intensity);
            if(gentle)return;
            for(int j=0;j<4;j++)
            {
                float t=Mathf.Repeat(phase*.562f+j*.279f,1);
                V drift=new V(Mathf.Sin(j*2.383f)*.336f,.156f-.478f*t,Mathf.Cos(3.782f*j)*.211f);
                Beam(p+drift*t,p+drift*(t-.24f),.013f,Ember,(1-t)*.77f);
            }
        }
        public void Tracer(V a,V b,float t,float pixel)
        {
            if(!Onscreen((a+b)*.5f,4f))return;
            var fire=Palette.C(0xFFD191);
            var white=Palette.C(0xFFEBCA);
            float hot=gentle?.32f:1f;
            if(t<.695f)
            {
                float s=t/.695f;
                V tip=V.Lerp(a,b,s);
                Beam(V.Lerp(a,b,Mathf.Max(0,s-.18f)),tip,Mathf.Max(.0051f,pixel*1.15f),fire,.65f*hot);
                if(!far)Billboard(tip,.036f,Mode.Glow,white,hot*.795f);
            }
            if(t<.51f)
            {
                float power=hot*(1-t*1.96f);
                Billboard(a,.169f,Mode.Glow,white,power);
                Beam(a,a+(b-a).normalized*.052f,Mathf.Max(.014f,pixel*2),fire,power);
                Bounce(a,.585f,fire,.871f*power);
            }
            if(t>.65f&&!far)Billboard(b,.084f,Mode.Glow,fire,hot*(1-t)*1.85f);
        }
        public void Backblast(V origin,V direction,Kind source)
        {
            if(far||minimal||!Onscreen(origin,2.1f)||source==Kind.Glider||source==Kind.Tempest||
               source==Kind.Wisp||source==Kind.Weaver)return;
            bool large=source==Kind.Surge||source==Kind.Bastion||source==Kind.Rook;
            float size=large?.292f:.143f;
            var plume=direction*.731f+new V(.385f,.319f,.11f);
            Add(KindFx.Dust,origin,plume,.559f+Sample()*.118f,size,C(0xb3ada1));
            if(!large)return;
            V shoulder=V.Cross(V.up,direction)*.662f;
            for(int s=-1;s<=1;s+=2)
                Add(KindFx.Dust,origin+direction*.107f,plume*.653f+shoulder*s,.47f,size*.728f,C(0x85796b));
        }

        static V Along(V a,V b,float t,float peak)=>V.LerpUnclamped(a,b,t)+V.up*(4*peak*t*(1-t));
        public void Trace(V a,V b,float t,Color col,Kind source)
        {
            if(!Onscreen((a+b)*.5f,7.4f))return;
            bool supply=source==Kind.Harvester||source==Kind.Mender;
            const float arc=.041f;
            float u=Mathf.Clamp01(t*1.322f);
            float bright=gentle?.331f:supply?.517f:.926f;
            V tip=Along(a,b,u,arc);
            if(supply)
            {
                // Only currently visible maintenance and mineral transfers.
                if(t<.756f&&!far)Billboard(tip,.116f,Mode.Glow,col,bright);
                if(t>.477f)Billboard(b,.171f,Mode.Glow,col,bright*(1-t));
                return;
            }
            if(t<.756f)
            {
                V prev=Along(a,b,Mathf.Max(0,u-.122f),arc);
                Beam(prev,tip,.013f,col,bright);
                if(!far&&!minimal)
                {
                    Beam(V.Lerp(prev,tip,.691f),tip,.012f,Headlight,bright*.943f);
                    Billboard(tip,.09f,Mode.Glow,col,bright*.732f);
                }
            }
            if(t<.383f)
            {
                float decay=bright*(1-2.591f*t);
                const float flash=.281f;
                Billboard(a,flash,Mode.Glow,col,decay);
                if(!far&&!minimal)
                {
                    V flare=Along(a,b,.044f,arc)-a;
                    Beam(a,a+flare.normalized*flash*.627f,flash*.164f,Headlight,decay*.947f);
                    Billboard(a+flare.normalized*.122f,flash*.436f,Mode.Flare,Headlight,decay*.557f,t*2);
                    Bounce(a,1.122f,col,1.461f*decay);
                }
            }
            if(t>.612f)Billboard(b,.247f,Mode.Glow,Headlight,bright*(1-t)*2.309f);
        }
        public void Render(float dt)
        {
            elapsed+=dt;
            for(int i=0;i<pool.Length;i++)
            {
                ref var it=ref pool[i];
                if(it.time>=it.life)continue;
                active++;
                float time=it.time;
                it.time+=dt;
                float f=time/it.life,fade=1-f,r=it.scale;
                V p=it.at+it.vel*time;
                float s=it.seed+time*.44f;
                switch(it.kind)
                {
                    case KindFx.Cinders:
                        Quad(p,V.right*r,V.forward*r,Mode.Scorch,Soot,.91f*fade,s);
                        break;
                    case KindFx.Trail:
                        V shift=V.Cross(V.up,it.vel);
                        for(int j=-1;j<=1;j+=2)Quad(it.at+shift*(.357f*j),it.vel*.294f,shift*r,Mode.Track,it.paint,.59f*fade,s);
                        break;
                    case KindFx.Dust:case KindFx.Vent:case KindFx.Smoke:
                        bool plume=it.kind==KindFx.Smoke;
                        float a=it.kind==KindFx.Dust?.327f:it.kind==KindFx.Vent?.384f:.561f*it.paint.a;
                        if(plume)
                        {
                            // Rise quickly, then drift sideways as the plume cools.
                            p.y-=it.vel.y*time*f*.317f;
                            p.x+=f*f*.59f+Mathf.Sin(it.seed+time*3.9f)*.098f*f;
                            s=it.seed*.257f+time*.391f;
                            fade=fade*Mathf.Clamp01(1.203f-f*.477f)*Mathf.SmoothStep(.28f,1,f*6.87f);
                        }
                        float size=r*(.48f+Mathf.Sqrt(f)*(plume?1.276f:1.264f));
                        V x=size*(Mathf.Cos(s)*east+Mathf.Sin(s)*north);
                        V y=size*(Mathf.Cos(s)*north-Mathf.Sin(s)*east);
                        Quad(p,x,y,Mode.Cloud,it.paint,a*fade*(it.kind==KindFx.Vent?Mathf.Min(1,f*12):1),plume?f:s+1);
                        break;
                    case KindFx.Detonation:case KindFx.Hit:
                        bool flare=it.kind==KindFx.Detonation;
                        float radiance=flare?it.paint.a:1;
                        float lum=(gentle?.19f:flare?.623f:.364f)*fade*radiance;
                        Billboard(p,r*(.44f+Mathf.Sqrt(f)*.88f),Mode.Flare,it.paint,lum,f);
                        Billboard(p,r*1.88f,Mode.Glow,Fire,lum*.273f);
                        Bounce(p+V.up*(flare?.58f:.11f),flare?4.73f:1.527f,flare?C(0xff902e):Fire,
                            flare?7.3f*r*fade*fade*radiance:1.36f*fade);
                        if(p.y<1.8f)
                            Quad(new V(p.x,.048f,p.z),V.right*r*2.2f,V.forward*r*2.2f,Mode.Glow,Fire,lum*Mathf.Clamp01(1.8f-p.y));
                        break;
                    case KindFx.Ripple:
                        float radius=r*(1-fade*fade);
                        Quad(p,V.right*radius,V.forward*radius,Mode.Pressure,it.paint,.564f*fade,f);
                        break;
                    case KindFx.Chip:
                        p.y-=6.56f*time*time;
                        if(p.y<.045f)
                        {
                            float fall=(it.vel.y+Mathf.Sqrt(it.vel.y*it.vel.y+26.24f*it.at.y))/13.12f;
                            float after=Mathf.Max(0,time-fall);
                            p=it.at+it.vel*(fall+Mathf.Min(.19f,after*.379f));
                            p.y=.049f+Mathf.Max(0,after*(1.311f-after*6.56f));
                        }
                        float spin=it.seed+time*(6.5f+it.seed*1.6f);
                        V side=r*(Mathf.Cos(spin)*east+Mathf.Sin(spin)*north);
                        V across=r*.573f*(Mathf.Cos(spin)*north-Mathf.Sin(spin)*east);
                        Quad(p,side,across,Mode.Shard,it.paint,Mathf.Min(1,fade*3.173f),f);
                        break;
                    case KindFx.Ember:
                        p.y-=6.8f*time*time;
                        if(p.y<.04f)break;
                        V speed=it.vel-V.up*13.6f*time;
                        Beam(p-speed*.081f,p,r,it.paint,fade*(gentle?.23f:.923f)*it.paint.a);
                        break;
                }
            }
            UploadLight();
            Submitting=vertices.Count>0;
            if(!Submitting)return;
            surface.Clear();
            surface.SetVertices(vertices);surface.SetColors(colors);surface.SetUVs(0,coords);surface.SetTriangles(triangles,0,false);
            surface.bounds=new Bounds(new V(124,0,124),new V(350,54,350));
            Graphics.RenderMesh(props,surface,0,Matrix4x4.identity);
            vertices.Clear();colors.Clear();coords.Clear();triangles.Clear();
        }
    }
}
