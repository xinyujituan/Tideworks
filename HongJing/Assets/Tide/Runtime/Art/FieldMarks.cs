using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    internal static partial class ModelYard
    {
        // Large motifs keep the different jobs legible at command-card size.
        static void Resonator(Hull h,bool wind)
        {
            h.Drum(0,.503f,-.04f,.338f,.129f,.418f,Iron,12);
            h.Drum(0,.627f,-.04f,.418f,.143f,.467f,TeamPaint,16);
            h.Hoop(0,.771f,-.04f,.431f,.073f,wind?Copper:Pearl,18);
            h.Drum(0,.772f,-.04f,.357f,.031f,.326f,Coal,18);
            h.Hoop(0,.812f,-.04f,.319f,.052f,Lamp,21);
            h.Drum(0,.801f,-.04f,.237f,.036f,.201f,Body,16);
            h.Hoop(0,.839f,-.04f,.189f,.058f,Gold,18);
            h.Drum(0,.841f,-.04f,.115f,.077f,.077f,Lamp,12);
            for(int j=0;j<(wind?3:4);j++)
            {
                float a=j*(wind?2.0944f:1.5708f)+.7823f;
                var axis=new V(Mathf.Sin(a),0,Mathf.Cos(a));
                var pt=axis*.41f+new V(0,.736f,-.04f);
                if(wind)
                {
                    var tip=pt+axis*.18f+V.up*.32f;
                    h.Triangle(pt+V.Cross(axis,V.up)*.18f,pt-axis*.12f,tip,TeamPaint);
                    h.Rod(pt+V.Cross(axis,V.up)*.18f,tip,.035f,Gold);
                }
                else
                {
                    h.Pod(pt.x,.665f,pt.z,.124f,.187f,.123f,Pearl,.74f,.29f);
                    h.Pod(pt.x,.85f,pt.z,.074f,.036f,.078f,Iron);
                }
            }
        }
        static void SkyPrism(Hull h,bool wind)
        {
            h.Drum(0,.508f,-.065f,.31f,.151f,.32f,TeamPaint,10);
            h.Plated(0,.608f,-.081f,.769f,.147f,.388f,Iron,.041f,.91f,.191f);
            h.Pod(0,.697f,-.019f,.289f,.095f,.363f,Black);
            h.Pod(0,.719f,.161f,.162f,.056f,.038f,Porthole);
            for(int side=-1;side<=1;side+=2)
            {
                var foot=new V(side*.257f,.673f,-.047f);
                var elbow=new V(side*.358f,.963f,-.176f);
                var tip=elbow+new V(side*(wind?.244f:.081f),wind?.377f:.286f,.086f);
                h.Rod(foot,elbow,.215f,TeamPaint,.723f);
                h.Rod(elbow,tip,.167f,Pearl,.84f);
                h.Rod(elbow+V.forward*.082f,tip+V.forward*.077f,.056f,Neon,.827f);
                h.Pod(tip.x,tip.y-.03f,tip.z,.154f,.074f,.176f,Gunmetal);
                h.Pod(tip.x,tip.y+.042f,tip.z,.103f,.028f,.094f,Window);
                if(wind)
                {
                    var fin=elbow+new V(side*.14f,.04f,-.431f);
                    h.Triangle(elbow,tip,fin,TeamPaint);
                    h.Rod(fin,tip,.044f,Pearl);
                }
                else
                {
                    h.Pod(elbow.x,.894f,-.279f,.192f,.11f,.35f,Iron,.811f);
                    h.Pod(elbow.x,.98f,-.291f,.138f,.038f,.22f,Pearl);
                }
            }
        }
        static void SkatingCab(Hull h)
        {
            h.Plated(0,.463f,-.245f,.594f,.157f,.746f,Iron,.033f,.775f,.21f,.097f);
            h.Plated(0,.585f,-.301f,.519f,.116f,.598f,TeamPaint,.031f,.73f,.263f,.074f);
            h.Pod(0,.676f,-.286f,.213f,.052f,.439f,Coal,.786f);
            h.Pod(0,.72f,-.243f,.094f,.015f,.316f,Lamp);
            for(int j=-1;j<=1;j+=2)
            {
                var front=new V(j*.043f,.513f,.573f);
                var corner=new V(j*.394f,.507f,-.354f);
                var peak=new V(j*.158f,.751f,-.344f);
                var aft=new V(j*.341f,.687f,-.694f);
                h.Triangle(front,corner,peak,TeamPaint);
                h.Triangle(front,peak,new V(0,.603f,-.037f),Pearl);
                h.Triangle(corner,aft,peak,Gunmetal);
                h.Rod(corner,front,.073f,Body,.487f);
                h.Rod(aft,peak,.069f,TeamPaint);
                h.Rod(peak,front,.047f,Pearl,.612f);
                h.Pod(j*.241f,.658f,-.474f,.097f,.079f,.174f,Gold,.74f,.391f,-j*23);
            }
            var beak=new V(0,.573f,.391f);
            var ridge=new V(0,.613f,1.497f);
            h.Rod(beak,ridge,.119f,Iron,.66f);
            h.Rod(beak+V.up*.06f,ridge+V.up*.039f,.054f,Pearl,.612f);
            h.Rod(V.Lerp(beak,ridge,.219f)+V.up*.085f,V.Lerp(beak,ridge,.933f)+V.up*.068f,.039f,Neon,.734f);
            h.Pod(0,.554f,1.336f,.123f,.117f,.113f,TeamPaint);
        }
        static void Bulwark(Hull h,bool wind)
        {
            // Two shoulder pods separated by a dark saddle.
            for(int j=-1;j<=1;j+=2)
            {
                float x=j*(wind?.503f:.41f);
                float y=wind?1.149f:.613f;
                h.Plated(x,y,-.153f,wind?.514f:.413f,.235f,1.037f,Iron,.053f,.852f,.224f,-.071f);
                h.Plated(x,y+.146f,-.173f,wind?.538f:.394f,.157f,.925f,TeamPaint,.051f,.769f,.19f);
                h.Pod(x,y+.297f,-.169f,.244f,.027f,.71f,Pearl,.962f,.074f);
                h.Pod(x,y+.318f,-.049f,.185f,.021f,.204f,wind?Gold:TeamPaint);
                h.Pod(x,y+.201f,.312f,.281f,.093f,.074f,Coal);
                h.Pod(x,y+.222f,.351f,.159f,.043f,.026f,Porthole);
                for(int t=-1;t<=1;t++)
                    h.Pod(x+j*.181f,y+.073f,-.183f+t*.242f,.072f,.147f,.158f,Body,.857f,.18f);
                if(wind)
                {
                    V a=new V(x,y+.293f,-.227f),b=a+new V(j*.154f,.226f,-.394f);
                    h.Triangle(a,a-V.forward*.377f,b,TeamPaint);
                    h.Rod(a,b,.048f,Gold);
                }
            }
        }

        // Long outer pontoons leave a recognisable channel either side of the keel.
        static void Catamaran(Hull h,bool wind)
        {
            // A single central pod sits behind the noses of two full-length hulls.
            // The gaps are deliberately open, including the low detail mesh.
            h.Plated(0,.059f,-.134f,.414f,.214f,.954f,TeamPaint,.052f,.808f,.416f,-.021f);
            h.Pod(0,.221f,.045f,.323f,.187f,.534f,Glass,.617f,.535f,0,-.064f);
            h.Pod(0,.405f,.024f,.138f,.029f,.198f,Porthole);
            h.Pod(0,.218f,-.263f,.252f,.048f,.433f,Iron);
            for(int j=-1;j<=1;j+=2)
            {
                float x=.667f*j;
                float z=wind?.073f:-.096f;
                h.Plated(x,.024f,z+.114f,.392f,.248f,1.926f,Iron,.052f,.681f,.529f,-.042f);
                h.Plated(x,.216f,z+.177f,.361f,.131f,1.56f,TeamPaint,.048f,.832f,.32f);
                h.Pod(x,.244f,z+.835f,.313f,.104f,.258f,Pearl,.897f,.335f);
                h.Pod(x,.142f,z+1.036f,.167f,.059f,.064f,wind?Lamp:Window);
                h.Pod(x,.338f,z+.326f,.172f,.073f,.679f,Coal,.92f,.42f);
                h.Pod(x,.399f,z+.356f,.131f,.062f,.438f,Visor,.814f,.626f);
                h.Pod(x,.144f,z-.796f,.299f,.122f,.086f,Coal);
                h.Pod(x,.165f,z-.845f,.159f,.064f,.051f,wind?Lamp:Window);
                var a=new V(.071f*j,.132f,.121f);
                var b=new V(x,.161f,z+.078f);
                var c=new V(.124f*j,.168f,-.473f);
                var d=new V(x,.155f,z-.278f);
                h.Rod(a,b,.157f,TeamPaint,.771f);
                h.Rod(c,d,.117f,TeamPaint,.814f);
                h.Rod(a+V.up*.088f,b+V.up*.075f,.051f,Pearl);
                h.Rod(c+V.up*.071f,d+V.up*.061f,.047f,Iron);
                var nose=new V(x,.17f,z+.404f);
                var heel=new V(x,.106f,z-.608f);
                var tip=new V(j*1.226f,.118f,wind?.448f:-.263f);
                var trailing=tip+new V(-.081f*j,.126f,-.357f);
                var crest=new V(j*1.024f,.277f,wind?.031f:-.336f);
                h.Triangle(nose,heel,crest,TeamPaint);
                h.Triangle(heel,trailing,crest,Body);
                h.Triangle(crest,trailing,tip,wind?TeamPaint:Pearl);
                h.Triangle(nose,crest,tip,Pearl);
                h.Rod(tip,trailing,.068f,Gold,.655f);
                if(!h.Far)
                {
                    h.Rod(nose,tip,.064f,Gunmetal,.414f);
                    h.Rod(heel,trailing,.044f,TeamPaint);
                    for(int i=0;i<3;i++)h.Pod(x,.347f,z-.276f-i*.081f,.201f,.033f,.044f,Black);
                }
                V basePoint=new V(x,.239f,z-.442f);
                V high=basePoint+new V(j*.102f,.412f,-.351f);
                h.Triangle(basePoint+V.forward*.231f,basePoint-V.forward*.249f,high,TeamPaint);
                h.Rod(basePoint+V.forward*.231f,high,.046f,Pearl,.524f);
            }
        }
    }
}
