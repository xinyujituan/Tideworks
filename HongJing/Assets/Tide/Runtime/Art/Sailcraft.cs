using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal static partial class ModelYard
    {
        static void Slipstream(Hull h)
        {
            h.Pod(0,.137f,0,.645f,.169f,1.486f,Coal,.77f,.64f,0,-.176f);
            h.Plated(0,.266f,-.072f,.66f,.221f,1.316f,TeamPaint,.04f,.66f,.82f,-.119f);
            h.Pod(0,.491f,-.187f,.393f,.104f,.58f,Glass,.697f,.76f,0,-.069f);
            h.Pod(0,.599f,-.214f,.309f,.042f,.36f,TeamPaint);
            for(int j=-1;j<=1;j+=2)
            {
                float x=j*.382f;
                h.Pod(x,.11f,-.042f,.308f,.149f,1.414f,Gunmetal,.932f,.937f,j*8);
                h.Pod(x,.072f,-.04f,.261f,.054f,1.359f,Neon,.964f,.86f,j*8);
                h.Plated(x,.257f,-.026f,.32f,.188f,1.334f,TeamPaint,.023f,.727f,.833f,-.213f);
                h.Pod(x,.437f,-.283f,.204f,.048f,.416f,Iron,.831f,.32f);
                if(!h.Far)
                {
                    h.Pod(x,.447f,-.098f,.217f,.035f,.087f,Pearl);
                    h.Triangle(new V(x,.398f,-.116f),new V(x+j*.21f,.813f,-.591f),new V(x,.226f,-.65f),TeamPaint);
                    h.Rod(new V(x,.411f,-.152f),new V(x+j*.215f,.817f,-.591f),.039f,Pearl);
                    h.Pod(x,.261f,.514f,.171f,.039f,.161f,Lamp,.971f);
                }
            }
            h.Pod(0,.403f,.214f,.241f,.078f,.393f,Pearl,.846f,.72f,0,-.107f);
            h.Rod(new V(0,.399f,.249f),new V(0,.399f,1.179f),.134f,Iron,.471f);
            h.Rod(new V(0,.444f,.491f),new V(0,.439f,1.091f),.052f,Neon,.581f);
        }
        static void FlightDeck(Hull h,Kind k,bool wind)
        {
            bool scout=k==Kind.Wisp,broad=k==Kind.Tempest;
            h.Scale=scout?.96f:broad?1.17f:1.032f;
            if(broad){Catamaran(h,wind);return;}
            var lead=wind?TeamPaint:Pearl;
            var tip=wind?Lamp:Porthole;
            if(scout)
            {
                h.Drum(0,.06f,0,.274f,.19f,.326f,Iron,10);
                h.Drum(0,.237f,0,.334f,.13f,.229f,TeamPaint,10);
                h.Drum(0,.366f,0,.194f,.112f,.074f,Visor,9);
                h.Pod(0,.138f,.275f,.209f,.104f,.161f,tip);
                for(int i=0;i<3;i++)
                {
                    float angle=(i*120+(wind?60:0))*Mathf.Deg2Rad;
                    V p=new V(Mathf.Cos(angle)*.686f,.176f,Mathf.Sin(angle)*.686f);
                    h.Rod(V.up*.205f,p,.096f,Body,.561f);
                    h.Drum(p.x,.105f,p.z,.281f,.096f,.274f,Iron,12);
                    h.Drum(p.x,.196f,p.z,.282f,.048f,.256f,TeamPaint,12);
                    h.Hoop(p.x,.245f,p.z,.211f,.036f,tip);
                    h.Drum(p.x,.244f,p.z,.189f,.026f,.16f,Coal,8);
                    if(!h.Far)
                    {
                        h.Drum(p.x,.266f,p.z,.073f,.064f,.036f,Body,8);
                        for(int j=0;j<5;j++)
                        {
                            float b=1.257f*j;
                            h.Rod(p+V.up*.1f,p+new V(.166f*Mathf.Cos(b),.102f,.166f*Mathf.Sin(b)),.028f,Rim);
                        }
                    }
                }
                return;
            }
            h.Plated(0,.032f,.023f,broad?.61f:.392f,.224f,broad?1.817f:1.73f,TeamPaint,.044f,.611f,.838f,-.194f);
            h.Pod(0,.193f,.244f,.291f,.152f,.787f,Gunmetal,.793f,.672f,0,-.128f);
            h.Pod(0,.323f,.279f,.233f,.089f,.499f,Visor,.714f,.83f,0,-.117f);
            h.Pod(0,.329f,.415f,.157f,.04f,.174f,C(0x428697));
            h.Pod(0,.255f,-.442f,.299f,.055f,.604f,lead,.875f,.323f);
            for(int j=-1;j<=1;j+=2)
            {
                float half=broad?1.16f:1.012f;
                float sweep=wind?.316f:broad?-.225f:-.546f;
                var inside=new V(.092f*j,.149f,.476f);
                var aft=new V(.129f*j,.108f,-.56f);
                var outer=new V(half*j,.026f,sweep);
                var trailing=outer-new V(.059f*j,0,broad?.329f:.143f);
                V ridge=V.Lerp(aft,outer,.553f)+V.up*.092f;
                h.Triangle(inside,aft,ridge,TeamPaint);
                h.Triangle(inside,ridge,outer,lead);
                h.Triangle(ridge,aft,trailing,TeamPaint);
                h.Triangle(ridge,trailing,outer,Gunmetal);
                h.Rod(inside,outer,.054f,lead,.389f);
                h.Rod(outer,trailing,.046f,tip);
                float x=j*(broad?.652f:.227f);
                h.Pod(x,.094f,-.219f,broad?.294f:.161f,.207f,broad?1.329f:1.014f,Iron,.772f,.712f);
                h.Pod(x,.242f,-.186f,broad?.266f:.156f,.103f,broad?.948f:.536f,TeamPaint,.79f,.571f,0,-.054f);
                h.Pod(x,.118f,broad?-.904f:-.728f,broad?.223f:.118f,.093f,.066f,tip);
                var basePt=new V(j*.164f,.245f,-.572f);
                V peak=basePt+new V(j*(wind?.283f:.126f),broad?.435f:.351f,-.209f);
                h.Triangle(basePt+V.forward*.26f,basePt-V.forward*.17f,peak,TeamPaint);
                if(!h.Far)
                {
                    h.Rod(basePt+V.forward*.26f,peak,.039f,Pearl,.472f);
                    h.Rod(V.Lerp(outer,inside,.184f),V.Lerp(trailing,aft,.162f),.031f,Gold);
                    for(int n=0;n<3;n++)h.Pod(x,.349f,-.358f-n*.076f,.123f,.018f,.033f,Black);
                }
            }
        }
    }
}
