using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal static partial class ModelYard
    {
        static void MotorPool(Hull h,Kind k,bool wind,bool lower=false)
        {
            bool ore=k==Kind.Harvester, scout=k==Kind.Scout, heavy=k==Kind.Bastion||k==Kind.Rook, service=k==Kind.Mender;
            bool wheels=ore||scout||service;
            h.Scale=ore?1.09f:heavy?1.143f:scout?.975f:1.028f;
            float w=ore?1.01f:scout?.77f:heavy?1.017f:.94f,d=ore?1.61f:scout?1.23f:heavy?1.518f:1.44f;
            if(k==Kind.Lancer){w=.768f;d=1.627f;}
            if(k==Kind.Guard){w=.986f;d=1.334f;}
            if(k==Kind.Bastion){w=1.174f;d=1.58f;}
            if(wind&&!wheels)w*=.916f;
            h.Plated(0,.088f,-.035f,w*.807f,.199f,d*.924f,Coal,.026f,.954f,.22f);
            for(int s=-1;s<=1;s+=2)
            {
                float x=w*.425f*s;
                if(wheels)
                {
                    int count=ore?3:2;
                    for(int i=0;i<count;i++)
                    {
                        float z=i==0?.323f*d:i==1?-.331f*d:-.057f*d;
                        float rad=ore?.187f:.165f;
                        var a=new V(x-s*.11f,rad,z);var b=new V(x+s*.111f,rad,z);
                        h.Tube(a,b,rad,Rubber,12);
                        h.Tube(b,b+V.right*(s*.026f),rad*.69f,Gunmetal,9);
                        h.Tube(b+V.right*s*.026f,b+V.right*s*.038f,rad*.376f,Body,8);
                        h.Pod(x,.321f,z,.227f,.103f,rad*2.3f,wind?TeamPaint:Pearl,.84f,.34f);
                    }
                }
                else
                {
                    h.Pod(x,.034f,0,.23f,.11f,d*.856f,Rubber,1.12f,.29f);
                    h.Pod(x,.138f,0,.249f,.156f,d*.991f,Rubber,.982f,.28f);
                    for(int side=-1;side<=1;side+=2)
                    {
                        var y=new V(x,.061f,d*.43f*side);
                        h.Rod(y,y+new V(0,.134f,d*.049f*side),.104f,Gunmetal);
                    }
                    for(int j=0;j<6;j++)
                    {
                        var a=new V(x+s*.107f,.146f,(j-2.5f)*d*.149f);
                        var b=a+V.right*s*.028f;
                        h.Tube(a,b,.099f,Gunmetal,8);
                        h.Tube(b,b+V.right*s*.012f,.051f,Rim,6);
                    }
                    for(int j=0;j<10;j++)h.Pod(x,.031f,(j-4.5f)*d*.093f,.266f,.035f,.065f,Iron);
                    h.Pod(x,.275f,-.018f,.241f,.077f,d*.948f,Gunmetal,.95f,.26f);
                    for(int i=0;i<4;i++)
                    {
                        float z=(i-1.5f)*d*.222f;
                        h.Plated(x,.293f,z,.224f,.093f,.208f*d,i==0||i==2?Pearl:TeamPaint,.025f,.946f,.23f);
                        h.Pod(x+s*.092f,.199f,z,.076f,.126f,.18f*d,i==1?TeamPaint:Body,.87f,.07f);
                        h.Pod(x+s*.141f,.23f,z,.017f,.071f,.143f*d,i==1?Neon:Coal,.97f,.008f);
                        h.Pod(x+s*.042f,.387f,z,.129f,.014f,.08f,Coal,.97f,.21f);
                        h.Rod(new V(x-s*.08f,.414f,z-.096f),new V(x-s*.08f,.414f,z+.089f),.023f,Body);
                    }
                }
                h.Pod(w*.32f*s,.249f,d*.43f,.152f,.127f,.225f,Coal);
                h.Pod(w*.32f*s,.304f,d*.5f,.086f,.052f,.052f,Lamp,.94f,.18f);
                h.Pod(w*.298f*s,.251f,-d*.481f,.108f,.054f,.09f,SignalRed);
                h.Pod(w*.3f*s,.191f,-d*.489f,.17f,.046f,.044f,Iron);
                h.Pod(w*.392f*s,.292f,-d*.468f,.086f,.121f,.061f,Body);
                h.Pod(w*.291f*s,.409f,-d*.37f,.137f,.053f,.19f,Iron,.98f,.15f);
            }
            h.Plated(0,.225f,0,w*.86f,.166f,d*.979f,wind?Gunmetal:TeamPaint,.036f,.88f,.35f,-.033f);
            h.Plated(0,.374f,-.029f,w*.746f,.094f,d*.762f,Iron,.024f,.916f,.34f,-.033f);
            if(scout||ore||service)
            {
                float z=ore?.411f:.118f;
                h.Plated(0,.335f,z,w*.932f,.217f,.551f,Pearl,.042f,.842f,.16f);
                h.Pod(0,.52f,z-.024f,w*.796f,.187f,.473f,Glass,.787f,.19f,0,-.048f);
                h.Pod(0,.545f,z+.171f,w*.57f,.085f,.075f,C(0x256270),.87f,.124f,0,-.032f);
                h.Plated(0,.69f,z-.059f,w*.742f,.056f,.44f,TeamPaint,.023f,.89f);
                h.Pod(0,.743f,z-.075f,.26f,.021f,.178f,Body);
                for(int s=-1;s<=1;s+=2)
                {
                    h.Rod(new V(s*w*.371f,.51f,z+.217f),new V(s*w*.302f,.715f,z+.084f),.037f,Body);
                    h.Rod(new V(s*w*.409f,.515f,z-.262f),new V(s*w*.329f,.694f,z-.236f),.04f,Pearl);
                    h.Pod(s*w*.462f,.419f,z,.047f,.082f,.256f,TeamPaint);
                    h.Pod(s*w*.384f,.451f,z-.272f,.034f,.079f,.081f,Rim);
                    h.Pod(s*w*.44f,.529f,z+.153f,.141f,.081f,.062f,Coal,.72f);
                    h.Rod(new V(s*w*.313f,.704f,z-.242f),new V(s*w*.291f,.753f,z+.062f),.032f,Iron);
                }
                h.Pod(0,.331f,d*.462f,.42f,.093f,.112f,Black);
                for(int i=-2;i<=2;i++)h.Pod(i*.073f,.33f,d*.497f,.019f,.089f,.054f,Rim);
                if(ore)
                {
                    h.Plated(0,.369f,-.317f,.917f,.39f,.924f,Copper,.043f,.998f,.13f);
                    h.Pod(0,.708f,-.317f,.959f,.062f,.937f,Gold);
                    h.Pod(0,.765f,-.316f,.805f,.021f,.827f,Coal);
                    for(int i=0;i<5;i++)
                    {
                        float z0=-.656f+.166f*i;
                        h.Pod(0,.39f,z0,.972f,.33f,.053f,Gold);
                        h.Pod(0,.781f,z0,.781f,.012f,.064f,Gunmetal);
                    }
                    h.Pod(0,.512f,-.784f,.77f,.079f,.051f,Iron);
                    h.Rod(new V(.313f,.723f,.38f),new V(.313f,.951f,.365f),.033f,Coal);
                    h.Pod(.313f,.942f,.365f,.079f,.092f,.079f,Lamp);
                }
                else if(service)
                {
                    h.Plated(0,.377f,-.326f,.719f,.357f,.659f,TeamPaint,.073f,.914f,.222f);
                    h.Pod(0,.742f,-.374f,.113f,.024f,.383f,Pearl);
                    h.Pod(0,.742f,-.374f,.383f,.024f,.113f,Pearl);
                }
                else
                {
                    h.Pod(0,.392f,-.381f,w*.81f,.167f,.517f,Iron,.93f);
                    h.Pod(0,.553f,-.38f,.319f,.058f,.183f,Gunmetal);
                    h.Pod(0,.561f,-.518f,.365f,.045f,.12f,TeamPaint);
                    h.Tube(new V(.179f,.419f,-.638f),new V(.179f,.42f,-.714f),.162f,Rubber,12);
                    h.Tube(new V(.179f,.42f,-.712f),new V(.179f,.42f,-.728f),.078f,Body,8);
                    h.Pod(-.173f,.454f,-.629f,.162f,.165f,.114f,Copper,.835f);
                    h.Pod(-.193f,.64f,-.367f,.148f,.045f,.284f,Iron);
                    h.Drum(0,.722f,z-.174f,.122f,.086f,.084f,Gunmetal,9);
                    h.Drum(0,.805f,z-.174f,.088f,.044f,.081f,Porthole,9);
                    h.Rod(new V(.238f,.539f,-.435f),new V(.248f,.961f,-.61f),.025f,Iron,.37f);
                }
            }
            else
            {
                h.Plated(0,.299f,d*.333f,.695f,.167f,.44f,Pearl,.029f,.735f,.19f,-.138f);
                h.Pod(0,.277f,d*.495f,.45f,.037f,.062f,Coal,.852f,.211f);
                h.Pod(0,.191f,d*.461f,.497f,.098f,.146f,Body,.965f,.207f);
                h.Pod(0,.219f,d*.526f,.293f,.054f,.048f,Gunmetal);
                h.Pod(0,.355f,d*.446f,.271f,.073f,.079f,TeamPaint,.804f,.12f,0,-.059f);
                h.Rod(new V(-.224f,.447f,d*.246f),new V(-.201f,.465f,d*.349f),.053f,Iron);
                h.Pod(.16f,.437f,d*.356f,.117f,.042f,.19f,TeamPaint,.85f,.2f,0,-.056f);
                h.Pod(0,.443f,-d*.371f,.507f,.024f,.21f,Coal);
                for(int i=-3;i<=3;i++)h.Pod(.068f*i,.465f,-d*.371f,.029f,.024f,.175f,Rail);
                h.Drum(0,.437f,-.045f,.355f,.084f,.309f,Coal,12);
                if(!lower)Carriage(h,k,wind,w,heavy);
            }
            if(wind)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    V tail=new V(s*w*.31f,.413f,-d*.37f);
                    h.Triangle(tail,tail+new V(s*.056f,.317f,-.135f),tail+V.forward*.265f,Orange);
                }
            }
        }
        public static bool Turntable(Kind k,bool wind) => k==Kind.Surge||k==Kind.Weaver||k==Kind.Rook||
            !wind&&(k==Kind.Guard||k==Kind.Lancer||k==Kind.Bastion);
        public static Mesh Section(int index,bool wind)
        {
            var h=new Hull();
            var k=(Kind)(index%32);
            bool heavy=k==Kind.Bastion||k==Kind.Rook;
            if(index<96)MotorPool(h,k,wind,true);
            else
            {
                h.Scale=heavy?1.143f:1.028f;
                Carriage(h,k,wind,k==Kind.Bastion?1.174f:k==Kind.Guard?.986f:heavy?1.017f:.94f,heavy);
            }
            return h.Finish((index<96?"陶甲底盘 • ":"回转平台 • ")+Catalog.Get(k,wind?1:0).name);
        }
        static void Carriage(Hull h,Kind k,bool wind,float w,bool heavy)
        {
            if(k==Kind.Surge)Resonator(h,wind);
            else if(k==Kind.Weaver)SkyPrism(h,wind);
            else if(k==Kind.Lancer)SkatingCab(h);
            else if(k==Kind.Rook)
            {
                h.Plated(0,.538f,0,.829f,.185f,.74f,TeamPaint,.03f,.91f,.23f);
                if(wind)
                {
                    for(int j=-1;j<=1;j+=2)
                    {
                        V a=new V(.374f*j,.597f,.226f);
                        V b=new V(.531f*j,.561f,-.457f);
                        V c=new V(.562f*j,.974f,-.461f);
                        h.Triangle(a,b,c,TeamPaint);
                        h.Rod(a,c,.031f,Gold);
                    }
                }
                for(int s=-1;s<=1;s++)
                {
                    h.Rod(new V(s*.203f,.584f,-.434f),new V(s*.203f,.919f,.364f),.178f,s==0?TeamPaint:Pearl,.93f);
                    h.Rod(new V(s*.203f,.905f,.336f),new V(s*.203f,.939f,.413f),.157f,Iron);
                }
            }
            else
            {
                h.Plated(0,.484f,-.069f,w*(heavy?.889f:.777f),.196f,heavy?.913f:.799f,TeamPaint,.039f,.741f,.497f,-.093f);
                h.Pod(0,.661f,-.079f,.514f,.024f,.464f,Body,.981f,.32f);
                h.Pod(0,.531f,-.413f,w*.439f,.131f,.211f,Coal,.771f,.289f,0,-.024f);
                h.Pod(0,.562f,-.518f,w*.363f,.031f,.042f,TeamPaint);
                for(int k0=-2;k0<=2;k0++)h.Pod(k0*.071f,.653f,-.436f,.029f,.026f,.167f,Body,.931f,.13f);
                h.Rod(new V(-.281f,.645f,-.179f),new V(-.36f,.915f,-.312f),.022f,Iron,.34f);
                h.Plated(0,.672f,-.124f,heavy?.599f:.499f,.066f,.471f,Gunmetal,.023f,.84f,.34f);
                for(int s=-1;s<=1;s+=2)
                {
                    h.Plated(s*.279f,.501f,.034f,.161f,.155f,.393f,Pearl,.026f,.759f,.271f,-.097f);
                    h.Pod(s*.27f,.618f,-.013f,.131f,.061f,.156f,TeamPaint,.73f,.193f);
                    h.Pod(s*.292f,.498f,-.217f,.157f,.122f,.181f,Iron,.892f,.211f);
                    h.Pod(s*.312f,.534f,-.236f,.128f,.08f,.129f,k==Kind.Lancer?Copper:Body,.87f,.261f);
                    h.Pod(s*.223f,.583f,.241f,.081f,.069f,.054f,Porthole);
                }
                h.Drum(.071f,.737f,-.183f,.139f,.034f,.128f,Rim,10);
                h.Drum(.071f,.771f,-.183f,.098f,.04f,.091f,TeamPaint,9);
                h.Pod(-.112f,.728f,.015f,.16f,.071f,.127f,Coal);
                h.Pod(-.112f,.749f,.076f,.129f,.049f,.054f,Porthole);
                h.Rod(new V(.19f,.675f,-.313f),new V(.211f,.932f,-.381f),.018f,Iron,.663f);
                if(heavy)Bulwark(h,false);
                float size=heavy?1.283f:1.047f;
                int n=heavy?2:1;
                for(int j=0;j<n;j++)
                {
                    var line=new V(n==1?0:j==0?-.125f:.125f,.589f,0);
                    h.Tube(line+V.forward*.103f,line+V.forward*.44f,.088f,Iron,8,.846f);
                    h.Tube(line+V.forward*.406f,line+V.forward*size,.051f,Body,8,.787f);
                    h.Tube(line+V.forward*.519f,line+V.forward*.571f,.063f,Coal,8);
                    h.Tube(line+V.forward*.626f,line+V.forward*.716f,.06f,Rim,8);
                    h.Tube(line+V.forward*(size-.222f),line+V.forward*(size-.13f),.056f,TeamPaint,7);
                    h.Tube(line+V.forward*(size-.085f),line+V.forward*size,.061f,Gunmetal,7);
                }
            }
        }
    }
}
