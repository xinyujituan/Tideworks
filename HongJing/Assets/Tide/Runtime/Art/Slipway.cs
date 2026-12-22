using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal static partial class ModelYard
    {
        public static Mesh Slipway(bool large)
        {
            float span=large?5:3;
            var h=new Hull();
            Pier(h,span,false);
            for(int j=0;j<4;j++)
            {
                h.Rotation=Quaternion.Euler(0,90*j,0);
                float z=span*.5f-.19f;
                h.Plated(z,.158f,z,.344f,.308f,.344f,Iron,.045f,.842f);
                h.Pod(z,.321f,z,.334f,.111f,.333f,Gold);
                h.Drum(z,.463f,z,.129f,.83f,.112f,Carbon,7);
                h.Drum(z,1.293f,z,.113f,.192f,.084f,Gold,7);
                h.Drum(z,1.485f,z,.089f,.136f,.076f,Neon,7);
                h.Gantry(new V(-z,.287f,z),new V(z,.287f,z),.383f,.077f,Iron);
                h.Fence(new V(-z,.651f,z),new V(z,.651f,z),.247f,Ochre);
                h.Pod(0,.29f,z,span*.436f,.426f,.128f,Carbon,.911f,.107f);
                for(int i=-2;i<=2;i++)h.Pod(i*.193f,.295f,z+.061f,.109f,.354f,.021f,
                    i%2==0?Gold:Silver,.94f,.029f,0,.014f);
                h.Pod(0,.719f,z,.429f,.088f,.11f,Porthole);
            }
            return h.Finish("船台基架");
        }
        public static Mesh Lift()
        {
            var h=new Hull();
            var from=new V(-.897f,0,0);
            var to=new V(.897f,0,0);
            h.Gantry(from,to,.144f,.057f,Gold);
            h.Rod(from+V.forward*.08f,to+V.forward*.08f,.039f,Silver);
            h.Plated(-.08f,-.037f,-.021f,.447f,.258f,.271f,TeamPaint,.034f,.911f,.28f);
            h.Pod(-.08f,-.013f,-.155f,.307f,.102f,.039f,Window);
            h.Tube(new V(-.08f,0,.022f),new V(-.08f,-.175f,.022f),.088f,Gunmetal,8,.622f);
            h.Drum(-.08f,-.202f,.022f,.047f,.067f,.066f,Lamp,8);
            for(int s=-1;s<=1;s+=2)
            {
                float x=.831f*s;
                h.Pod(x,-.111f,0,.096f,.336f,.18f,Gunmetal);
                h.Pod(x,.224f,0,.079f,.051f,.131f,Neon);
                h.Rod(new V(x,0,.013f),new V(x,-.294f,.186f),.057f,Rim);
            }
            return h.Finish("建造升降机");
        }
        public static Mesh Fan()
        {
            var h=new Hull();
            for(int i=0;i<8;i++)
            {
                h.Rotation=Quaternion.Euler(0,45*i,0);
                V shaft=new V(0,.007f,.076f);
                V inner=new V(.098f,.013f,.338f);
                V heel=new V(-.069f,.032f,.296f);
                h.Triangle(shaft,inner,heel,i%4==0?Copper:Body);
                h.Rod(shaft,inner,.026f,Iron,.726f);
            }
            h.Drum(0,0,0,.109f,.047f,.085f,Iron,11);
            h.Drum(0,.048f,0,.057f,.032f,.043f,Copper,9);
            return h.Finish("工场通风扇");
        }
        public static Mesh Slats()
        {
            var h=new Hull();
            h.Pod(0,0,0,1.483f,.98f,.026f,Coal);
            for(int i=0;i<9;i++)
            {
                float y=.043f+i*.104f;
                h.Pod(0,y,-.021f,1.397f,.091f,.044f,i==0?Ochre:Gunmetal,.984f,.02f);
                h.Pod(0,y+.073f,-.032f,1.339f,.012f,.041f,i==0?Gold:Body,.98f,.01f);
            }
            h.Pod(.0f,.441f,-.055f,.211f,.12f,.042f,TeamPaint);
            return h.Finish("工场分段闸门");
        }
        public static Mesh MeshFor(int index,bool wind,bool far)
        {
            if(index>=64)return Section(index,wind);
            return index switch
            {
                28=>Sweep(wind),29=>Rotor(wind),
                30 or 31 or 32 or 33 or 34=>Animated(index),
                35=>Slipway(false),36=>Slipway(true),37=>Lift(),38=>Hold(),39=>ServiceSpan(wind),
                40=>Fan(),41=>Slats(),
                RefineryBay=>UnloadBay(far),OreChunk=>DischargedOre(),
                _=>Make((Kind)index,wind,far)
            };
        }
    }
    public sealed partial class FleetRenderer
    {
        // Small props share one mesh per part. No per-building GameObjects or animators.
        void Assembly(EntityState e,V pos,int faction,int team,float lift,int tick)
        {
            bool wide=Catalog.Get(e.kind).size==5;
            var frame=Use(wide?36:35,0,0,false);
            frame.Add(Matrix4x4.TRS(pos+V.up*.011f,Quaternion.identity,V.one));
            float run=tick*.116f+e.id*.879f;
            float half=wide?2.236f:1.294f;
            float slide=Mathf.Sin(run*.496f)*(half-.81f);
            float y=.564f+lift*.976f;
            for(int s=-1;s<=1;s+=2)
            {
                var point=pos+new V(slide*s,y,half*s);
                var rot=s==1?Quaternion.Euler(0,180,0):Quaternion.identity;
                Use(37,0,team,false).Add(Matrix4x4.TRS(point,rot,V.one));
                air.Weld(point+rot*new V(-.08f,-.185f,-.003f),run+s);
            }
        }
        void Production(EntityState e,ref Pose p,V pos,bool wind,int team,float dt)
        {
            if(!wind)
            {
                for(int j=-1;j<=1;j+=2)
                {
                    var at=pos+new V(j*.512f,2.217f,.968f);
                    float angle=Time.time*92+j*63+e.id;
                    if(e.train>0)angle+=Time.time*142.8f;
                    Use(40,0,0,false).Add(Matrix4x4.TRS(at,Quaternion.Euler(0,angle,0),V.one));
                }
            }
            float target=e.train>=783||e.blocked?1:0;
            p.shutter=Mathf.MoveTowards(p.shutter,target,dt*2.14f);
            if(p.shutter<.98f)
            {
                V door=pos+new V(0,.229f+(p.shutter*.976f),wind?-.728f:-.631f);
                Use(41,0,team,false).Add(Matrix4x4.TRS(door,Quaternion.identity,new V(wind?1.126f:1,1-p.shutter,1)));
            }
            if(e.train>0||e.blocked)
            {
                float pulse=ReduceFlash?.68f:.59f+.29f*Mathf.Cos(Time.time*4.69f);
                var color=e.blocked?Danger:Mint;
                air.Lamp(pos+new V(0,1.329f,wind?-.853f:-.816f),color,pulse,.68f);
                if(!HideSignals)
                {
                    var floor=pos+new V(0,.296f,-1.3f);
                    for(int n=0;n<3;n++)
                    {
                        float phase=Mathf.Repeat(Time.time*.76f+n*.332f,1);
                        var tail=floor+V.forward*(.363f-phase*1.143f);
                        var lead=tail-V.forward*.253f;
                        var line=Fade(color,Mathf.Sin(phase*Mathf.PI)*.81f);
                        fx.Beam(tail+V.right*.313f,lead,.078f,line);
                        fx.Beam(tail-V.right*.313f,lead,.078f,line);
                    }
                }
            }
        }
    }
}
