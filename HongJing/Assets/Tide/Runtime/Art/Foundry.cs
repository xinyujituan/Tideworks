using Tide.Sim;
using UnityEngine;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal static partial class ModelYard
    {
        static readonly Color Pearl=C(0xd7d6c9), Coal=C(0x19212b,RubberFinish), Gunmetal=C(0x3d4754,SteelFinish), Body=C(0x8f989c),
            Copper=C(0xc57a30,SteelFinish), Rim=C(0x9aa8b1,SteelFinish), Porthole=C(0x2ec4dc,0), SignalRed=C(0xf43b10,0), Neon=C(0xff892b,0),
            Gold=C(0xebb036), Concrete=C(0x586066), Black=C(0x10151b,RubberFinish), Rubber=C(0x151a23,RubberFinish);
        static void Pier(Hull h,float span,bool wind)
        {
            float r=span*.5f;
            h.Plated(0,0,0,span*.992f,.144f,span*.992f,Concrete,.04f,.992f,wind?.35f:.18f);
            h.Pod(0,.144f,0,span*.953f,.041f,span*.953f,Gunmetal,.998f,.18f);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*(r-.21f);
                h.Pod(x,.175f,0,.128f,.106f,span*.66f,Rim,.89f);
                for(int j=-1;j<=1;j+=2)
                {
                    float z=j*(r-.43f);
                    h.Plated(x*.96f,.18f,z,.29f,.24f,.4f,Gunmetal,.025f,.74f,.2f);
                    h.Pod(x*.96f,.42f,z,.106f,.075f,.16f,Neon);
                    h.Pod(side*(r-.49f),.17f,j*(r-.21f),.47f,.08f,.137f,Rail);
                }
            }
            h.Pod(0,.016f,-r+.014f,1.4f,.182f,.52f,Body,.96f,.1f);
            for(int i=-4;i<=4;i++)h.Pod(i*.131f,.201f,-r+.02f,.073f,.008f,.34f,i%2==0?Copper:Seam,1,.1f,24);
        }
        static void Louvers(Hull h,float x,float y,float z,float w,float d,int count)
        {
            h.Plated(x,y,z,w,.055f,d,Black,.019f,.98f);
            for(int i=0;i<count;i++)
                h.Pod(x,y+.05f,z-d*.433f+i*.86f*d/(count-1),w*.885f,.037f,.44f*d/count,Rim,.84f,.01f,0,.024f);
        }
        static void Gate(Hull h,float x,float y,float z,float w,float height,bool closed=true)
        {
            h.Plated(x,y,z,w,height,.29f,Gunmetal,.04f,.90f,.13f);
            h.Pod(x,y,z-.091f,w*.75f,height*.8f,.17f,Black,.96f);
            if(closed)
                for(int i=0;i<7;i++)h.Pod(x,y+.054f+i*height*.096f,z-.195f,w*.67f,height*.079f,.049f,i==0?Copper:Iron,.99f,.03f);
            for(int s=-1;s<=1;s+=2)
            {
                h.Pod(s*w*.43f+x,y,z-.08f,w*.131f,height*.9f,.24f,Ash,.81f,.08f,0,.063f);
                h.Pod(s*w*.395f+x,y+.061f,z-.211f,.051f,height*.31f,.045f,Neon);
            }
            h.Pod(x,y+.785f*height,z-.201f,w*.75f,height*.147f,.31f,Seam);
            for(int j=-2;j<=2;j++)h.Pod(x+j*w*.104f,y+.851f*height,z-.36f,w*.083f,.045f,.025f,Porthole);
        }
        static void Deckhouse(Hull h,float x,float y,float z,float width,float d,float tall,bool wind)
        {
            h.Plated(x,y,z,width,tall*.29f,d,Gunmetal,.06f,.968f);
            h.Plated(x,y+tall*.26f,z,width*.975f,tall*.72f,d*.967f,Pearl,.074f,.88f,wind?.31f:.16f);
            h.Pod(x,y+.59f*tall,z,width*.969f,tall*.181f,d*.945f,TeamPaint,.96f,.16f);
            h.Pod(x,y+.986f*tall,z,width*.72f,.052f,d*.72f,Coal,.95f,.25f);
            h.Plated(x,y+tall+ .048f,z,width*.65f,.08f,d*.65f,Body,.032f,.96f,.218f);
            for(int j=-1;j<=1;j++)
            {
                h.Pod(x+width*.47f,y+.078f,z+j*d*.27f,.15f,tall*.78f,.11f,Iron,.82f,.21f);
                h.Pod(x-width*.47f,y+.078f,z+j*d*.27f,.15f,tall*.78f,.11f,Iron,.82f,.21f);
                h.Pod(x+j*width*.194f,y+.643f*tall,z-d*.48f,width*.149f,.066f,.043f,Porthole);
            }
        }
        static void Aerial(Hull h,V pos,float height,bool beacon)
        {
            h.Drum(pos.x,pos.y,pos.z,.069f,height*.46f,.048f,Gunmetal,7);
            h.Tube(pos+V.up*(height*.44f),pos+V.up*height,.027f,Iron,6,.52f);
            h.Drum(pos.x,pos.y+height*.44f,pos.z,.058f,.068f,.058f,Copper,7);
            if(beacon)
            {
                h.Drum(pos.x,pos.y+height*.94f,pos.z,.054f,.085f,.041f,Neon,8);
                h.Drum(pos.x,pos.y+height*.94f+.086f,pos.z,.046f,.025f,.034f,Rim,8);
            }
        }
        static void RingRail(Hull h,V c,float radius,float height,int sides,Color color)
        {
            for(int j=0;j<sides;j++)
            {
                float t=j*2*Mathf.PI/sides,q=(j+1)*2*Mathf.PI/sides;
                V a=c+radius*new V(Mathf.Cos(t),0,Mathf.Sin(t)),b=c+radius*new V(Mathf.Cos(q),0,Mathf.Sin(q)),v=V.up*height;
                h.Rod(a,a+v,.021f,Gunmetal);h.Rod(a+v,b+v,.02f,color);
                h.Rod(a+v*.44f,b+v*.44f,.014f,Iron);
            }
        }
        static void Lighthouse(Hull h,bool wind)
        {
            Pier(h,5,wind);
            h.Plated(0,.18f,.13f,4.64f,.58f,3.99f,Iron,.08f,.968f,.21f);
            h.Plated(0,.52f,.04f,3.72f,.91f,3.51f,Body,.068f,.92f,.29f);
            h.Plated(0,.66f,1.19f,3.35f,1.12f,1.49f,Pearl,.071f,.88f,.25f);
            h.Pod(0,1.36f,1.12f,3.23f,.19f,1.61f,TeamPaint,.98f,.2f);
            h.Pod(0,1.76f,1.14f,2.27f,.171f,.94f,Iron);
            for(int s=-1;s<=1;s+=2)
            {
                AuxiliaryWing(h,s,wind);
                float x=1.702f*s;
                Deckhouse(h,x,.186f,-.316f,1.23f,2.92f,1.124f,wind);
                Louvers(h,x,1.434f,-.076f,.58f,.93f,7);
                Gate(h,x,.189f,-1.68f,1.035f,.924f);
                h.Plated(x,.63f,1.36f,1.2f,.74f,1.17f,Pearl,.045f,.87f);
                h.Pod(x,.88f,1.36f,1.205f,.23f,1.19f,TeamPaint,.957f,.19f);
                h.Fence(new V(2.172f*s,1.368f,1.72f),new V(2.172f*s,1.368f,1.074f),.224f,Copper);
                h.Fence(new V(x-.44f,1.378f,1.86f),new V(x+.44f,1.378f,1.86f),.227f,Copper);
                h.Drum(x,1.371f,1.334f,.358f,.064f,.32f,Seam,10);
                h.Drum(x,1.435f,1.334f,.26f,.098f,.26f,Rim,10);
                h.Drum(x,1.533f,1.334f,.21f,.03f,.201f,Coal,10);
                for(int j=0;j<7;j++)h.Rod(new V(x,1.572f,1.334f),new V(x+.199f*Mathf.Cos(j*.898f),1.572f,1.334f+.199f*Mathf.Sin(j*.898f)),.031f,Iron);
                for(int j=0;j<2;j++)
                {
                    float z=.46f+j*.33f;
                    V root=new V(s*2.053f,1.25f,z),top=root+V.up*.57f;
                    h.Pipe(root,top,.079f,Rail);
                    h.Pipe(top,new V(s*1.847f,1.984f,z),.078f,Iron);
                    h.Pipe(new V(s*1.847f,1.984f,z),new V(s*.789f,1.984f,z),.078f,Iron);
                    h.Tube(new V(s*1.356f,1.984f,z),new V(s*1.39f,1.984f,z),.096f,j==0?Copper:Rim,8);
                }
                h.Gantry(new V(.971f*s,1.23f,-1.64f),new V(.99f*s,1.23f,.24f),.193f,.041f,Copper);
                h.Plated(.879f*s,.19f,-1.479f,.55f,1.019f,.99f,Body,.065f,.71f);
                h.Pod(.89f*s,.39f,-1.948f,.25f,.49f,.068f,TeamPaint,.93f);
                h.Pod(.87f*s,.256f,-2.005f,.13f,.22f,.058f,Neon);
                h.Fence(new V(2.1f*s,1.345f,-.987f),new V(2.1f*s,1.345f,-.32f),.18f,Copper);
                h.Drum(s*1.089f,1.69f,1.389f,.226f,.519f,.196f,Iron,12);
                h.Drum(s*1.089f,2.21f,1.389f,.204f,.081f,.189f,Copper,12);
                Aerial(h,new V(s*1.089f,2.263f,1.389f),s>0?.62f:.9f,s<0);
            }
            h.Plated(0,.19f,-1.373f,1.87f,1.24f,1.515f,Pearl,.064f,.847f);
            Gate(h,0,.19f,-2.122f,1.64f,1.084f);
            h.Fence(new V(-.65f,1.445f,-1.937f),new V(.65f,1.445f,-1.937f),.156f,Copper);
            h.Plated(0,1.442f,-1.497f,1.071f,.16f,.491f,Iron,.037f,.913f);
            h.Pod(0,1.599f,-1.477f,.817f,.023f,.21f,TeamPaint);
            var pivot=new V(.08f,0,-.132f);
            h.Center=pivot;
            h.Drum(0,1.15f,0,1.559f,.363f,1.479f,Gunmetal,16);
            h.Drum(0,1.513f,0,1.47f,.104f,1.464f,Body,16);
            h.Drum(0,1.617f,0,1.461f,.077f,1.416f,TeamPaint,16);
            h.Drum(0,1.69f,0,1.416f,.142f,1.403f,Glass,16);
            for(int j=0;j<16;j++)
            {
                float a=j*22.5f,t=a*Mathf.Deg2Rad,si=Mathf.Sin(t),co=Mathf.Cos(t);
                h.Pod(si*1.378f,1.724f,co*1.378f,.252f,.066f,.091f,Porthole,.99f,.18f,a);
            }
            h.Drum(0,1.825f,0,1.429f,.115f,1.357f,Rim,16);
            // Tapered ceramic plates with a continuous diagonal identification stripe.
            // The drum sits inside the panels so that narrow joins remain visible at grazing angles.
            h.Drum(0,1.94f,0,1.345f,2.223f,.79f,Coal,16);
            for(int j=0;j<16;j++)
            {
                V Angular(float angle) => new V(Mathf.Sin(angle),0,Mathf.Cos(angle));
                float inc=Mathf.PI*2/16, a=inc*(j-.5f);
                V left=Angular(a+.004f),right=Angular(a+inc-.004f);
                V Profile(V side,float k)=>side*Mathf.Lerp(1.391f,.816f,k)+V.up*(1.94f+k*2.187f);
                float l=.405f+Mathf.Sin(j*inc*2)*.27f,r=.405f+Mathf.Sin((j+1)*inc*2)*.27f;
                void Band(float u,float v,float x,float y,Color color,float shadow)
                {
                    h.Face(Profile(right,v),Profile(right,y),Profile(left,x),Profile(left,u),color,shadow);
                }
                Band(0,0,l,r,j%4==0?C(0xbdbbad):Pearl,.14f);
                Band(l,r,l+.216f,r+.216f,TeamPaint,.76f);
                Band(l+.216f,r+.216f,1,1,j%4==1?C(0xc7c6bd):Pearl,.86f);
                V divider=Angular(a);
                h.Rod(Profile(divider,0),Profile(divider,1),.021f,Gunmetal);
                h.Rod(Profile(divider,.074f),Profile(divider,.136f),.061f,j%4==3?Copper:Iron);
                if(j%4==0)
                {
                    var dir=Angular(a+inc*.5f);
                    h.Tube(Profile(dir,.02f),Profile(dir,.18f),.06f,Gunmetal,6);
                    h.Tube(Profile(dir,.037f),Profile(dir,.069f),.066f,Neon,6);
                }
            }
            h.Center=pivot+V.up*.96f;
            h.Drum(0,3.118f,0,.8f,.087f,.9f,Gunmetal,16);
            h.Drum(0,3.204f,0,.915f,.071f,.923f,Body,16);
            h.Drum(0,3.275f,0,.865f,.259f,.949f,Coal,16);
            for(int j=0;j<16;j++)
            {
                float a=j*22.5f,t=a*Mathf.Deg2Rad;
                h.Pod(Mathf.Sin(t)*.897f,3.287f,Mathf.Cos(t)*.897f,.264f,.206f,.087f,j%4==3?Glass:Porthole,1.081f,.11f,a);
                h.Pod(Mathf.Sin(t)*.92f,3.286f,Mathf.Cos(t)*.92f,.02f,.251f,.098f,Seam,1,.12f,a);
            }
            h.Drum(0,3.534f,0,.991f,.092f,1.028f,TeamPaint,16);
            h.Drum(0,3.626f,0,1.064f,.063f,1.031f,Iron,16);
            h.Drum(0,3.689f,0,.908f,.021f,.88f,Coal,16);
            RingRail(h,new V(0,3.697f,0),.978f,.228f,16,Copper);
            h.Drum(-.207f,3.7f,.09f,.45f,.164f,.407f,Body,12);
            h.Drum(-.207f,3.864f,.09f,.323f,.174f,.279f,Iron,12);
            h.Drum(-.207f,4.038f,.09f,.221f,.107f,.211f,Neon,12);
            HarbourMast(h,wind);
            h.Center=pivot;
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*1.457f;
                h.Drum(x,1.439f,-.102f,.147f,.361f,.13f,Gunmetal,9);
                h.Tube(new V(x,1.785f,-.102f),new V(x,2.395f,-.102f),.078f,Iron,8);
                h.Tube(new V(x,2.22f,-.102f),new V(x,2.3f,-.102f),.098f,SignalRed,9);
                h.Drum(x,2.395f,-.102f,.102f,.076f,.085f,Neon,8);
                Aerial(h,new V(s*1.07f,1.615f,-1.34f),s<0?1.46f:1.08f,true);
            }
            if(wind)
            {
                h.Kite(new V(-1.994f,1.45f,1.075f),new V(-1.882f,3.515f,1.024f),new V(-2.57f,1.912f,.104f),TeamPaint);
                h.Kite(new V(-1.762f,1.658f,1.045f),new V(-1.715f,3.043f,1.016f),new V(-1.137f,2.022f,.607f),Orange);
            }
            h.Center=V.zero;
        }
        public static Mesh Sweep(bool wind)
        {
            var h=new Hull();
            h.Rod(V.zero,V.up*.26f,.093f,Gunmetal);
            h.Rod(V.up*.21f,new V(0,.29f,.209f),.066f,Iron);
            h.Rod(new V(-.51f,.243f,.09f),new V(.51f,.243f,.09f),.058f,Coal);
            for(int j=-3;j<=3;j++)
            {
                var p=new V(j*.146f,.185f,.071f+j*j*.014f);
                h.Rod(p,p+new V(0,.415f,-.182f),.141f,j==0?TeamPaint:Pearl);
                h.Rod(p+V.up*.088f,p+new V(0,.337f,-.107f),.146f,wind?Copper:Body);
            }
            return h.Finish("总枢旋转阵列");
        }
        static void Stack(Hull h,float x,float y,float z,float r,float tall)
        {
            h.Drum(x,y,z,r,tall*.124f,r,Coal,12);
            h.Drum(x,y+.124f*tall,z,r,tall*.77f,r,Pearl,12);
            h.Drum(x,y+tall*.894f,z,r,tall*.104f,r*.61f,Body,12);
            h.Drum(x,y+tall*.998f,z,r*.61f,.045f,r*.61f,Iron,12);
            h.Drum(x,y+tall*1.025f,z,r*.26f,.07f,r*.24f,Coal,10);
            h.Drum(x,y+tall*.36f,z,r+.019f,tall*.166f,r+.019f,TeamPaint,12);
            foreach(float k in new[]{.13f,.70f,.87f})h.Drum(x,y+tall*k,z,r+.024f,.039f,r+.024f,Iron,12);
            h.Rod(new V(x+r,y,z),new V(x+r,y+tall,z),.056f,Copper);
            h.Rod(new V(x+r,y,z+.188f),new V(x+r,y+tall,z+.188f),.035f,Rim);
            for(int i=0;i<8;i++)h.Rod(new V(x+r,y+i*tall/8,z),new V(x+r,y+i*tall/8,z+.188f),.024f,Iron);
        }
        static void Crate(Hull h,float x,float y,float z,float w,float d,Color c)
        {
            h.Pod(x,y,z,w,.35f,d,c,.998f,.05f);
            for(int j=-2;j<=2;j++)
            {
                h.Pod(x+j*w*.167f,y+.349f,z,w*.052f,.028f,d*.93f,Body);
                h.Pod(x+j*w*.167f,y+.035f,z-d*.496f,w*.051f,.292f,.039f,Gunmetal);
            }
            h.Pod(x,y+.043f,z-d*.523f,w*.88f,.047f,.021f,Amber);
        }
        static void Refinery(Hull h,bool wind)
        {
            Pier(h,3,wind);
            Stack(h,-.741f,.18f,.342f,.656f,2.059f);
            Stack(h,.209f,.18f,.796f,.483f,1.797f);
            h.Pipe(new V(-.737f,1.953f,.355f),new V(-.737f,2.447f,.355f),.071f,Iron);
            h.Pipe(new V(-.737f,2.447f,.355f),new V(.214f,2.447f,.795f),.071f,Rail);
            h.Pipe(new V(.214f,2.447f,.795f),new V(.214f,1.61f,.795f),.071f,Iron);
            for(int i=0;i<2;i++)
            {
                float x=-.784f+i*.343f;
                h.Drum(x,.18f,1.117f,.152f,1.86f,.14f,Iron,9);
                h.Drum(x,2.04f,1.117f,.139f,1.114f,.091f,Body,9);
                h.Drum(x,2.978f,1.117f,.119f,.085f,.116f,Orange,8);
                h.Drum(x,3.141f,1.117f,.114f,.16f,.119f,Black,8);
            }
            Deckhouse(h,-.663f,.181f,-.822f,1.29f,.87f,1.14f,wind);
            Gate(h,-.679f,.18f,-1.241f,1.133f,1.012f);
            Louvers(h,-.629f,1.445f,-.838f,.565f,.402f,4);
            h.Plated(.782f,.183f,.548f,.99f,.56f,1.416f,TeamPaint,.066f);
            Crate(h,.46f,.193f,-.791f,.525f,.913f,Gold);
            Crate(h,1.035f,.18f,-.79f,.484f,.914f,Orange);
            Crate(h,.752f,.544f,-.735f,.648f,.786f,Copper);
            h.Drum(.904f,.739f,.64f,.43f,.161f,.418f,Gunmetal,10);
            for(int i=-1;i<=1;i+=2)
            {
                h.Gantry(new V(.91f+i*.274f,.86f,.64f),new V(.944f+i*.126f,1.996f,.638f),.114f,.072f,Iron);
                h.Gantry(new V(.917f+i*.11f,2.075f,.932f),new V(.929f+i*.079f,2.514f,-1.46f),.179f,.067f,TeamPaint);
                h.Rod(new V(.91f+i*.129f,2.13f,1.165f),new V(.925f+i*.041f,2.836f,.53f),.039f,Rim);
                h.Rod(new V(.925f+i*.041f,2.836f,.53f),new V(.914f+i*.105f,2.678f,-1.473f),.025f,Iron);
                h.Rod(new V(.931f+i*.051f,2.576f,-1.296f),new V(.931f+i*.051f,1.728f,-1.296f),.019f,Coal);
            }
            h.Plated(.915f,1.74f,.808f,.594f,.416f,.779f,Pearl,.045f,.989f);
            h.Pod(.922f,1.964f,.67f,.62f,.137f,.589f,Glass);
            h.Pod(.922f,1.983f,.331f,.431f,.058f,.109f,Porthole);
            h.Pod(.949f,2.495f,-1.45f,.262f,.19f,.152f,Gold);
            h.Pod(.949f,2.694f,-1.45f,.092f,.074f,.073f,Lamp);
            Crate(h,.933f,1.392f,-1.291f,.604f,.376f,Gold);
            RingRail(h,new V(-.741f,2.247f,.342f),.597f,.202f,12,Gold);
            h.Pipe(new V(-1.267f,1.13f,-.278f),new V(-1.267f,2.031f,-.278f),.064f,Iron);
            h.Pipe(new V(-1.267f,2.031f,-.278f),new V(-.581f,2.031f,-.278f),.065f,Rim);
            h.Fence(new V(.408f,.739f,1.131f),new V(1.199f,.739f,1.131f),.232f,Copper);
            if(wind)Spar(h,-.58f,2.317f,.34f,1.526f,true);
        }
    }
}
