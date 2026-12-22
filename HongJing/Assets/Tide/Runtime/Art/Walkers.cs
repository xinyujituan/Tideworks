using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    // The walkers are local visual rigs only. Orders and collision always use the common ground layer.
    internal static partial class ModelYard
    {
        public static bool IsWalker(Kind k,bool wind)=>wind&&(k==Kind.Guard||k==Kind.Bastion);
        static readonly Color Oxide=C(0x713b2d),Visor=C(0x264e64);
        public static float Stance(bool heavy)=>heavy?1.17f:.914f;
        public static V Socket(int i)=>new V((i%2==0?1:-1)*.238f,.608f,(i<2?1:-1)*.203f);
        public static V Landing(int i)=>new V((i%2==0?1:-1)*.486f,0,(i<2?1:-1)*.426f);
        public static V Hinge(V socket,V ankle,V facing)
        {
            // Analytic two-link knee with a fixed bend plane.
            V axis=ankle-socket;
            float d=Mathf.Max(.001f,axis.magnitude);
            axis/=d;
            const float thigh=.367f,shin=.446f;
            float a=(d*d+thigh*thigh-shin*shin)/(2*d);
            float h=Mathf.Sqrt(Mathf.Max(0,thigh*thigh-a*a));
            return socket+axis*a+V.ProjectOnPlane(facing,axis).normalized*h;
        }
        static void Strider(Hull h,bool heavy,bool complete)
        {
            h.Scale=Stance(heavy);
            h.Plated(0,.503f,-.02f,.582f,.203f,.593f,Coal,.036f,.868f,.373f);
            h.Drum(0,.694f,0,.234f,.116f,.273f,Gunmetal,10);
            h.Drum(0,.735f,0,.246f,.037f,.254f,Gold,10);
            h.Plated(0,.781f,.012f,heavy?.859f:.667f,.267f,.848f,TeamPaint,.074f,.845f,.51f,.094f);
            h.Plated(0,1.014f,.083f,.473f,.168f,.568f,Iron,.035f,.749f,.412f,-.083f);
            h.Pod(0,1.055f,.198f,.463f,.079f,.408f,Black,.882f,.289f,0,-.024f);
            h.Pod(0,1.064f,.384f,.306f,.042f,.052f,Neon,.674f);
            h.Pod(0,.855f,.465f,.312f,.112f,.16f,Coal,.813f,.431f,0,-.041f);
            h.Pod(0,.901f,.541f,.217f,.037f,.04f,Lamp);
            h.Pod(0,1.185f,-.04f,.266f,.051f,.32f,TeamPaint,.861f,.31f);
            for(int j=-1;j<=1;j+=2)
            {
                float x=j*(heavy?.442f:.351f);
                V hub=new V(x,.95f,-.106f),pad=hub+V.right*(j*.12f);
                if(!h.Far)
                {
                    h.Tube(hub-V.right*(j*.145f),pad,.166f,Coal,10,.868f,true);
                    h.Tube(pad,pad+V.right*(j*.035f),.096f,Copper,9);
                    h.Pod(x,.997f,-.139f,.32f,.152f,.51f,TeamPaint,.776f,.43f,0,-.071f);
                    h.Pod(x,1.133f,-.179f,.264f,.034f,.403f,Iron);
                    for(int k=0;k<4;k++)h.Pod(x,1.169f,-.316f+.083f*k,.19f,.014f,.038f,Body);
                }
                h.Pod(x,.726f,.262f,.26f,.231f,.733f,Gunmetal,.86f,.33f,-3*j,-.06f);
                h.Plated(x,.816f,.281f,.323f,.166f,.489f,TeamPaint,.03f,.842f,.31f);
                h.Pod(x,.714f,.607f,.202f,.149f,.167f,Black,.91f);
                h.Pod(x,.742f,.697f,.125f,.063f,.03f,heavy?Window:Neon);
                h.Pod(x,.962f,.456f,.13f,.028f,.126f,Pearl);
                h.Pod(.211f*j,.843f,-.39f,.137f,.237f,.31f,Iron,.804f,.23f,0,-.08f);
                if(heavy)
                {
                    h.Plated(x*1.119f,1.013f,-.224f,.375f,.31f,.719f,TeamPaint,.05f,.811f,.263f,-.046f);
                    h.Pod(x*1.119f,1.087f,.128f,.274f,.13f,.072f,Coal);
                    h.Pod(x*1.119f,1.113f,.167f,.146f,.063f,.022f,Window);
                    h.Pod(x*1.119f,1.317f,-.181f,.173f,.022f,.44f,Pearl);
                }
                else
                {
                    var basePt=new V(j*.174f,1.029f,-.244f);
                    h.Triangle(basePt,basePt+new V(j*.158f,.285f,-.309f),basePt+new V(j*.194f,-.066f,-.194f),TeamPaint);
                }
            }
            if(heavy)Bulwark(h,true);
            if(!complete)return;
            for(int j=0;j<4;j++)
            {
                V a=Socket(j),p=Landing(j),b=p+V.up*.11f;
                V k=Hinge(a,b,p);
                if(h.Far)
                {
                    h.Rod(a,k,.161f,TeamPaint);
                    h.Rod(k,b,.148f,Iron);
                    h.Pod(p.x,.025f,p.z,.222f,.124f,.252f,Gunmetal);
                }
                else
                {
                    h.Center=k*h.Scale;h.Rotation=Quaternion.FromToRotation(V.up,a-k);
                    WalkerPiece(h,30);
                    h.Center=b*h.Scale;h.Rotation=Quaternion.FromToRotation(V.up,k-b);
                    WalkerPiece(h,31);
                    h.Center=p*h.Scale;h.Rotation=Quaternion.identity;
                    WalkerPiece(h,32);
                }
            }
        }
        static void WalkerPiece(Hull h,int index)
        {
            switch(index)
            {
                case 30:
                    h.Drum(0,-.073f,0,.112f,.176f,.122f,Gunmetal,8);
                    h.Drum(0,.015f,0,.142f,.084f,.122f,Oxide,8);
                    h.Plated(0,.064f,0,.206f,.231f,.21f,TeamPaint,.032f,.822f);
                    h.Drum(0,.275f,0,.104f,.115f,.081f,Iron,7);
                    h.Drum(0,.173f,0,.141f,.026f,.14f,Gold,8);
                    break;
                case 31:
                    h.Drum(0,-.032f,0,.067f,.458f,.089f,Rim,7);
                    h.Drum(0,.041f,0,.098f,.142f,.097f,Coal,7);
                    h.Plated(0,.194f,0,.159f,.205f,.19f,TeamPaint,.022f,1.23f);
                    h.Drum(0,.209f,0,.117f,.053f,.118f,Gold,8);
                    for(int j=-1;j<=1;j+=2)h.Drum(j*.084f,.061f,0,.032f,.193f,.033f,Body,6);
                    break;
                case 32:
                    h.Pod(0,.001f,.024f,.281f,.071f,.32f,Coal,.92f);
                    h.Pod(0,.072f,0,.217f,.096f,.215f,Gunmetal,.79f);
                    for(int j=-1;j<=1;j+=2)h.Pod(j*.074f,.007f,.137f,.098f,.094f,.14f,Body,.842f,.2f,j*11,-.04f);
                    break;
            }
        }
        public static Mesh Animated(int index)
        {
            var h=new Hull();
            if(index>=33)Strider(h,index==34,false);
            else WalkerPiece(h,index);
            return h.Finish("逐风 · 机动关节 "+index);
        }
    }

    public sealed partial class FleetRenderer
    {
        struct Foot
        {
            public V plant,origin,goal;
            public float step;
        }
        sealed class Gait
        {
            public readonly Foot[] feet=new Foot[4];
            public V last;
            public int pair;
            public bool ready;
            public float since,phase;
        }
        void Stride(ref Pose pose,Kind kind,V pos,Quaternion yaw,int team,float dt)
        {
            var gait=pose.gait??(pose.gait=WalkCycle());
            bool heavy=kind==Kind.Bastion;
            float s=ModelYard.Stance(heavy);
            V velocity=pos-gait.last;
            if(!gait.ready||velocity.sqrMagnitude>1.8f||Time.time-gait.since>.32f)
            {
                for(int i=0;i<4;i++)gait.feet[i]=new Foot{plant=pos+yaw*ModelYard.Landing(i)*s,step=1};
                gait.ready=true;velocity=V.zero;gait.phase=0;
            }
            gait.since=Time.time;
            gait.last=pos;
            float cadence=heavy?.173f:.139f;
            float sway=0;
            for(int i=0;i<4;i++)
            {
                ref Foot foot=ref gait.feet[i];
                V pad=ModelYard.Landing(i);
                V center=pos+yaw*pad*s;
                int diagonal=(i^(i>>1))&1;
                float off=(center-foot.plant).sqrMagnitude;
                if(foot.step>=1&&((gait.pair==diagonal&&off>.0145f)||off>.081f))
                {
                    foot.origin=foot.plant;
                    foot.goal=center+V.ClampMagnitude(velocity/Mathf.Max(.006f,dt)*cadence*1.36f,.335f);
                    foot.step=0;
                }
                if(foot.step<1)
                {
                    float t=foot.step=Mathf.Min(1,foot.step+dt/cadence);
                    float sine=4*t*(1-t);
                    foot.plant=V.LerpUnclamped(foot.origin,foot.goal,t*t*(3-2*t))+V.up*(.133f*sine*s);
                    sway+=sine;
                }
            }
            gait.phase+=dt;
            if(gait.phase>=cadence){gait.phase-=cadence;gait.pair=1-gait.pair;}
            V body=pos+V.up*(sway*.014f);
            Use(heavy?34:33,1,team,false).Add(Matrix4x4.TRS(body,yaw,V.one));
            for(int i=0;i<4;i++)
            {
                var pad=ModelYard.Landing(i);
                var foot=gait.feet[i].plant;
                V hip=body+yaw*ModelYard.Socket(i)*s;
                V ankle=foot+V.up*(.11f*s);
                V pivot=hip+ModelYard.Hinge(V.zero,(ankle-hip)/s,yaw*pad)*s;
                Use(30,1,team,false).Add(Matrix4x4.TRS(pivot,Quaternion.FromToRotation(V.up,hip-pivot),V.one*s));
                Use(31,1,team,false).Add(Matrix4x4.TRS(ankle,Quaternion.FromToRotation(V.up,pivot-ankle),V.one*s));
                Use(32,1,team,false).Add(Matrix4x4.TRS(foot,yaw,V.one*s));
            }
        }
    }
}
