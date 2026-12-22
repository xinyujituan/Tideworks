using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
using System.Collections.Generic;

namespace Tide.Client
{
    internal sealed partial class Island
    {
        readonly List<Mesh> structures=new List<Mesh>(4);
        public IReadOnlyList<Mesh> Landmarks=>structures;
        readonly List<V> races=new List<V>(4);
        Mesh rotor;

        // A landmark belongs to the neutral coast, even in an old replay.
        // Reject it if the occupied patch has since become a route.
        void BuildLandmarks()
        {
            int m=map.width/2;
            void Pin(int a,int b,int radius,float yaw,bool broken=false)
            {
                int x=m+a,z=m+b;
                var type=map.id==4?TerrainKind.Cliff:TerrainKind.Water;
                for(int dz=-radius;dz<=radius;dz++)for(int dx=-radius;dx<=radius;dx++)
                {
                    if(!map.Inside(x+dx,z+dz)||map.cells[(z+dz)*map.width+x+dx]!=type)return;
                }
                var h=new Hull{Center=new V(x,0,z),Rotation=Quaternion.Euler(0,yaw,0)};
                var name=HarborWorks.Landmark(h,map.id,broken);
                if(h.Count==0)return;
                var geometry=h.Finish(name);
                relief.Add(geometry);
                structures.Add(geometry);
                if(map.id==5)races.Add(new V(x,.268f,z));
            }
            switch(map.id)
            {
                case 1:
                    Pin(-9,9,1,-12);
                    Pin(9,-9,1,166,true);
                    break;
                case 2:
                    Pin(0,0,7,42);
                    break;
                case 3:
                    for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2)
                        Pin(x*14,z*13,3,z<0?190:10,x!=z);
                    break;
                case 4:
                    for(int s=-1;s<=1;s+=2)
                    {
                        Pin(27*s,0,3,-12,s<0);
                        Pin(0,27*s,3,67,s>0);
                    }
                    break;
                case 5:
                    for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2)
                        Pin(x*32,z*32,3,x==z?0:90);
                    if(races.Count!=0)rotor=HarborWorks.TidalRotor();
                    break;
            }
        }
        void DrawCurrent()
        {
            if(rotor==null)return;
            // Only the water moves. This does not query any entity state.
            float a=Time.time*22.32f;
            for(int i=0;i<races.Count;i++)
            {
                var pivot=races[i];
                if(!GeometryUtility.TestPlanesAABB(frustum,new Bounds(pivot,new V(5,2,5))))continue;
                var q=Quaternion.Euler(0,a*(i%2==0?1:-1)+i*47,0);
                Graphics.RenderMesh(reliefParams,rotor,0,Matrix4x4.TRS(pivot,q,V.one));
                DrawCalls++;
            }
        }
    }

    internal static partial class HarborWorks
    {
        public static string Landmark(Hull h,int style,bool broken)
        {
            switch(style)
            {
                case 1: BrokenSpar(h,broken);return "断帆 • 潮门遗址";
                case 2: SunkenCaisson(h);return "锈礁 • 沉没的船坞";
                case 3: GlassJetty(h,broken);return "折光 • 导航棱镜";
                case 4: CloudHouse(h,broken);return "云塔 • 风向站";
                case 5: WaveRace(h);return "海眼 • 潮流井";
                default:return string.Empty;
            }
        }
        static void BrokenSpar(Hull h,bool shortSpar)
        {
            h.Drum(0,-.123f,0,1.322f,.411f,1.125f,Coal,12);
            h.Drum(0,.274f,0,1.137f,.329f,1.062f,Stained,12);
            h.Hoop(0,.61f,0,1.064f,.151f,Gold,12);
            h.Drum(0,.598f,0,.784f,.527f,.573f,Marine,10);
            h.Drum(0,1.117f,0,.59f,.117f,.562f,Outrigger,10);
            float y=shortSpar?2.91f:4.139f;
            V low=new V(-.285f,1.184f,0),high=new V(-.524f,y,.082f);
            h.Tube(low,high,.139f,Enamel,8,.65f);
            h.Tube(high,high+V.up*.242f,.044f,Coal);
            h.Tube(high+V.up*.242f,high+V.up*.352f,.063f,Lamp);
            for(int s=-1;s<=1;s+=2)
            {
                var foot=new V(.76f,.561f,s*.568f);
                h.Rod(foot,new V(-.339f,1.688f,.027f),.119f,Outrigger);
                h.Rod(new V(-.804f,.576f,s*.541f),high,.022f,WhiteStone);
            }
            var tip=new V(1.038f,1.451f,-.103f);
            var peak=high-V.up*.138f;
            h.Rod(low,tip,.116f,Outrigger);
            h.Rod(peak,tip,.041f,Gold);
            if(!shortSpar)
            {
                h.Kite(low+V.up*.22f,peak-V.up*.61f,tip,C(0xde6831));
                h.Kite(peak-V.up*.549f,peak,tip,Enamel);
                h.Kite(low,new V(-.397f,3.114f,.162f),new V(-1.121f,1.51f,.231f),Frost);
            }
            else
            {
                h.Kite(peak-V.up*.508f,peak,tip,C(0xe47638));
                h.Kite(low,low+V.up*.838f,tip,Stained);
                h.Rod(new V(.899f,.377f,.338f),new V(1.035f,1.637f,.073f),.101f,Rust);
            }
            for(int i=0;i<8;i++)
            {
                var p=Quaternion.Euler(0,i*45,0)*V.forward*.94f;
                h.Drum(p.x,.608f,p.z,.067f,.149f,.057f,Coal,6);
            }
        }

        // The old dock settled at an angle. Open ribs and the high stern
        // protrude through the water, with one remaining stack of containers.
        static void SunkenCaisson(Hull h)
        {
            var redLead=C(0x994730);
            var verdigris=C(0x397673);
            h.Rotation*=Quaternion.Euler(-6,0,7);
            h.Plated(0,-1.368f,0,4.424f,1.57f,12.282f,Coal,.127f,1.098f,.774f);
            h.Pod(0,.193f,0,4.87f,.181f,13.28f,redLead,.974f,.786f);
            h.Pod(0,.366f,0,4.443f,.062f,12.811f,Stained,.984f,.756f);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*2.22f;
                h.Gantry(new V(x,.479f,-3.445f),new V(x,.479f,3.477f),.276f,.063f,redLead);
                for(int j=0;j<9;j++)
                {
                    float z=-3.26f+j*.806f;
                    bool gap=(j==2||j==3)&&side>0;
                    var toe=new V(x,.318f,z);
                    var head=new V(side*(gap?2.59f:1.929f),gap?.811f:1.536f,z+.066f);
                    h.Rod(toe,head,.172f,Rust);
                    if(gap)continue;
                    h.Rod(head,head+new V(-.413f*side,.262f,.03f),.111f,redLead);
                    h.Rod(toe+V.up*.281f,head,.049f,Outrigger);
                }
                h.Fence(new V(1.174f*side,.419f,4.524f),new V(.452f*side,.419f,6.199f),.352f,Gold,.034f);
                for(int j=0;j<3;j++)
                    h.Drum(side*.972f,.401f,3.615f+j*.593f,.241f,.593f,.219f,Alloy,8);
            }
            for(int i=0;i<5;i++)
            {
                float x=-.856f+(i%2)*1.586f,z=i==4?1.845f:-2.283f+(i/2)*2.031f;
                float y=.416f;
                var paint=i==4?Gold:i==2?redLead:i==3?verdigris:Rust;
                h.Pod(x,y,z,1.465f,.813f,1.864f,paint,.982f,.06f);
                for(int j=-4;j<=4;j++)
                    h.Pod(x+j*.148f,y+.811f,z,.051f,.046f,1.774f,paint);
                for(int j=-3;j<=3;j++)h.Pod(x+j*.19f,y+.072f,z-.925f,.069f,.657f,.051f,Alloy);
            }
            h.Plated(.065f,.409f,4.345f,3.099f,1.175f,1.807f,Enamel,.119f,.866f);
            h.Plated(.065f,1.58f,4.29f,3.758f,.375f,1.609f,Coal,.058f,1.069f);
            h.Plated(.065f,1.947f,4.285f,4.236f,.216f,1.931f,verdigris);
            for(int j=-5;j<=5;j++)h.Pod(.065f+j*.32f,1.568f,3.472f,.031f,.415f,.049f,Enamel);
            var mast=new V(.243f,2.117f,4.381f);
            h.Tube(mast,mast+V.up*2.381f,.084f,Alloy,8,.46f);
            for(int s=-1;s<=1;s+=2)
            {
                var head=mast+new V(s*1.519f,1.032f,.009f);
                h.Rod(mast+V.up*.934f,head,.091f,Rust);
                h.Rod(head,mast+V.up*2.375f,.018f,WhiteStone);
                h.Rod(head,new V(s*1.122f,2.145f,3.836f),.022f,WhiteStone);
            }
            h.Tube(mast+V.up*2.371f,mast+V.up*2.504f,.073f,Lamp);
            h.Drum(-.457f,.497f,2.616f,.493f,2.283f,.389f,redLead,10);
            h.Drum(-.457f,2.771f,2.616f,.419f,.248f,.421f,Coal,10);
            h.Drum(-.457f,2.821f,2.616f,.434f,.082f,.435f,Gold,10);
        }

        static void GlassJetty(Hull h,bool low)
        {
            var jade=C(0x298a8b);
            float height=low?2.29f:3.651f;
            h.Pod(0,-.194f,0,4.633f,.593f,4.429f,Seam,.913f,.516f);
            h.Pod(0,.394f,0,4.311f,.183f,4.113f,WhiteStone,.945f,.562f);
            h.Drum(0,.559f,0,1.659f,.381f,1.473f,Alloy,8);
            h.Hoop(0,.947f,0,1.431f,.102f,Gold);
            h.Drum(0,.936f,0,.583f,height,.241f,Enamel,8);
            h.Drum(0,height+.934f,0,.341f,.149f,.309f,Pilot);
            var q=h.Rotation;
            for(int i=0;i<4;i++)
            {
                h.Rotation=q*Quaternion.Euler(0,i*90,0);
                h.Pod(0,.927f,.881f,1.183f,height-.554f,.578f,jade,.391f,.183f,0,-.292f);
                h.Pod(0,1.294f,1.141f,.761f,height-.816f,.062f,C(0x82c6c4),.357f,.053f,0,-.47f);
                h.Rod(new V(.456f,1.007f,1.213f),new V(.182f,height+.678f,.583f),.084f,Enamel);
                h.Rod(new V(-.456f,1.007f,1.213f),new V(-.182f,height+.678f,.583f),.084f,Enamel);
                h.Rod(new V(.019f,1.543f,1.111f),new V(.019f,height+.416f,.715f),.093f,Pilot);
                h.Pod(0,.57f,1.791f,1.225f,.28f,.486f,Coal);
                h.Pod(0,.821f,1.792f,.813f,.048f,.288f,Enamel);
                h.Drum(1.468f,.559f,1.15f,.194f,.689f,.132f,Seam,8);
                h.Drum(1.468f,1.239f,1.15f,.142f,.084f,.131f,Pilot,8);
            }
        }
        static void CloudHouse(Hull h,bool bent)
        {
            var white=C(0xd8ded9);
            float y=bent?3.746f:4.69f;
            h.Drum(0,0,0,2.038f,1.985f,1.812f,Alloy,10);
            h.Drum(0,1.965f,0,1.884f,.34f,1.825f,Outrigger,10);
            h.Hoop(0,2.312f,0,1.824f,.16f,Caution,10);
            h.Drum(0,2.297f,0,1.227f,y-2.294f,.708f,white,12);
            float band=(y-2.3f)*.44f;
            h.Drum(0,2.282f+band,0,1.032f,.186f,.989f,Rust,12);
            h.Drum(0,y,0,.911f,.23f,1.046f,Coal,12);
            h.Drum(0,y+.212f,0,1.048f,.139f,.961f,white,12);
            h.Drum(0,y+.34f,0,.93f,.316f,.89f,white,12,.23f);
            h.Drum(0,y+.654f,0,.89f,.376f,.631f,white,12,.23f);
            h.Drum(0,y+1.021f,0,.64f,.211f,.239f,white,12,.23f);
            var q=h.Rotation;
            for(int j=0;j<10;j++)
            {
                h.Rotation=q*Quaternion.Euler(0,j*36,0);
                h.Fence(new V(-.519f,2.299f,1.657f),new V(.519f,2.299f,1.657f),.378f,Caution,.036f);
                h.Rod(new V(0,2.283f,1.214f),new V(0,y,.696f),.091f,Stained);
                h.Pod(0,y+.061f,.985f,.163f,.076f,.053f,Lamp);
            }
            var a=new V(1.46f,2.201f,.299f);
            h.Tube(a,a+V.up*3.917f,.071f,Outrigger,8,.49f);
            h.Tube(a+V.up*3.89f,a+V.up*4.015f,.072f,Lamp);
            h.Kite(a+V.up*2.941f,a+V.up*3.564f,a+new V(1.284f,3.487f,.125f),Caution);
            h.Rod(a+V.up*.052f,a+V.up*3.283f+new V(-.047f,0,0),.028f,Gold);
        }
        static void WaveRace(Hull h)
        {
            var q=h.Rotation;
            for(int j=0;j<16;j++)
            {
                h.Rotation=q*Quaternion.Euler(0,j*22.5f,0);
                h.Pod(0,-.16f,2.761f,1.128f,.637f,.643f,Seam,.981f,.204f);
                h.Pod(0,.468f,2.761f,1.046f,.146f,.528f,j%4==0?Gold:WhiteStone,.967f,.211f);
                h.Pod(0,.404f,2.439f,.761f,.068f,.082f,Pilot);
                if(j%4==0)
                {
                    h.Pod(0,.599f,2.75f,.782f,.668f,.565f,Outrigger,.702f,.079f);
                    h.Pod(0,1.22f,2.741f,.572f,.086f,.442f,Gold);
                    h.Pod(0,1.291f,2.741f,.422f,.063f,.274f,Lamp);
                }
            }
            h.Drum(0,-.14f,0,.678f,1.056f,.53f,Alloy,14);
            h.Drum(0,.909f,0,.572f,.204f,.533f,Enamel,14);
            h.Hoop(0,1.117f,0,.441f,.078f,Caution,18);
        }
        public static Mesh TidalRotor()
        {
            var h=new Hull();
            for(int i=0;i<9;i++)
            {
                h.Rotation=Quaternion.Euler(0,i*40,0);
                h.Rod(new V(0,-.115f,.412f),new V(.126f,-.074f,2.221f),.132f,Coal);
                h.Pod(0,-.084f,1.467f,.572f,.231f,1.481f,Marine,.801f,.291f,19,.043f);
                h.Rod(new V(.169f,.106f,.654f),new V(.615f,.208f,2.092f),.091f,Frost);
                h.Pod(.214f,.142f,2.059f,.522f,.046f,.136f,i%3==0?Gold:WhiteStone,.953f,.093f,19);
            }
            return h.Finish("海眼 • 潮流转轮");
        }
    }
}
