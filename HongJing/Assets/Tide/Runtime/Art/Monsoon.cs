using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    internal static partial class ModelYard
    {
        static readonly Color Silver=C(0xb5c4c8),Carbon=C(0x263039),Fabric=C(0xece4c7),Ochre=C(0xd78326);
        // A folded membrane tensioned between an inclined leading edge and two booms.
        // Its broad chevron remains visible in the strategic model. Each panel is double sided.
        static void Sail(Hull h,V heel,V head,V clew,float girth,bool reverse=false)
        {
            V chord=V.Lerp(heel,head,.37f)-clew;
            V camber=V.Cross(chord,head-heel).normalized;
            if(camber.z>0)camber=-camber;
            V Course(float u,float v)
            {
                V root=V.Lerp(heel,head,v);
                V end=V.Lerp(clew,head,v);
                float roll=(1-v)*(1-Mathf.Abs(2*u-1));
                return V.Lerp(root,end,u)+camber*(girth*roll*(1.34f-v*.42f));
            }
            int width=h.Far?1:4,segments=h.Far?3:5;
            for(int i=0;i<width;i++)
            {
                float x=i/(float)width,n=(i+1)/(float)width;
                float Arc(int j,float u)
                {
                    if(h.Far)return j==1?.248f:j==2?.518f:j/3f;
                    float a=.21f+Mathf.Abs(u-.54f)*.31f;
                    return j switch {1=>a,2=>a+.198f,3=>a+.232f,4=>.765f,5=>1f,_=>0};
                }
                for(int j=0;j<segments;j++)
                {
                    V a=Course(x,Arc(j,x)),b=Course(x,Arc(j+1,x));
                    V c=Course(n,Arc(j+1,n)),d=Course(n,Arc(j,n));
                    Color paint=j==0?TeamPaint:j==1&&reverse?Ochre:j==1?Fabric:
                        j==2&&!h.Far?Ochre:reverse?Fabric:TeamPaint;
                    h.Triangle(a,b,d,paint);
                    if(j+1!=segments)h.Triangle(b,c,d,paint);
                }
                if(!h.Far&&i>0)
                    h.Tube(Course(x,0),head,.011f,Carbon,5,.34f);
            }
            h.Rod(heel,head,girth*.63f,Silver,.397f);
            h.Rod(clew,head,girth*.258f,Gold,.432f);
            if(h.Far)return;
            h.Tube(heel,clew,girth*.284f,Carbon,6,.75f);
            h.Tube(heel,V.Lerp(heel,head,.32f),girth*.477f,Gunmetal,7,.68f);
            h.Tube(V.Lerp(heel,head,.81f),V.Lerp(heel,head,.89f),girth*.267f,Ochre,7,.94f);
            h.Tube(head-V.up*.027f,head+V.up*.044f,girth*.291f,Lamp,6);
        }
        // The old grey lighthouse is replaced here by a suspended navigation deck,
        // paired lateen fins and a central azimuth column.
        static void SailHarbour(Hull h)
        {
            if(!h.Far)Pier(h,5,true);
            else h.Pod(0,.013f,0,4.91f,.193f,4.91f,Iron,.98f,.32f);
            h.Plated(0,.179f,.009f,4.784f,.459f,4.593f,Carbon,.105f,.905f,.603f,.152f);
            h.Plated(0,.582f,.202f,4.384f,.573f,3.937f,Silver,.091f,.887f,.467f,.184f);
            h.Pod(0,1.032f,.36f,3.994f,.166f,3.731f,TeamPaint,.928f,.452f);
            h.Plated(0,.187f,-1.386f,2.278f,1.226f,1.76f,Pearl,.089f,.754f,.384f,.161f);
            if(!h.Far)
            {
                Gate(h,0,.213f,-2.075f,1.713f,1.117f);
                h.Pod(0,1.414f,-1.306f,1.285f,.067f,1.082f,Iron,.767f,.411f);
                h.Gantry(new V(-.887f,1.073f,2.146f),new V(.887f,1.073f,2.146f),.269f,.052f,Ochre);
            }
            for(int s=-1;s<=1;s+=2)
            {
                h.Pod(s*1.669f,.176f,-.224f,1.473f,1.134f,4.191f,Carbon,.612f,.783f,s*9,.31f);
                h.Pod(s*1.665f,.341f,-.227f,1.449f,.96f,4.139f,TeamPaint,.592f,.798f,s*9,.246f);
                h.Pod(s*1.749f,.772f,.028f,1.131f,.805f,3.513f,Silver,.716f,.784f,s*8,.276f);
                h.Plated(s*1.661f,1.39f,.328f,.879f,.244f,2.428f,Carbon,.051f,.894f,.48f,.082f);
                h.Tube(new V(s*1.592f,.649f,1.364f),new V(s*.548f,3.464f,.046f),.348f,Gunmetal,6,.712f);
                h.Rod(new V(s*1.627f,.928f,-.973f),new V(s*.43f,3.478f,.076f),.423f,TeamPaint,.63f);
                if(!h.Far)
                {
                    Louvers(h,s*1.624f,1.624f,-.264f,.389f,.753f,5);
                    h.Drum(s*1.706f,1.618f,.947f,.397f,.152f,.352f,Iron,9);
                    h.Drum(s*1.706f,1.77f,.947f,.337f,.104f,.256f,Ochre,9);
                    h.Pod(s*1.442f,.733f,-1.928f,.496f,.366f,.566f,Gunmetal,.739f,.346f,9*s,.045f);
                    h.Pod(s*1.388f,.847f,-2.164f,.333f,.088f,.096f,Porthole,.742f,.14f,10*s);
                    h.Fence(new V(s*2.039f,1.429f,.663f),new V(s*1.992f,1.429f,-.41f),.216f,Copper);
                    for(int j=0;j<4;j++)
                    {
                        float x=s*(1.377f+j*.167f);
                        h.Pod(x,.716f,-1.794f+j*.229f,.236f,.064f,.547f,Pearl,.802f,.415f,22*s);
                        h.Pod(x,.784f,-1.794f+j*.229f,.117f,.032f,.327f,Carbon,.873f,.198f,22*s);
                        h.Pod(s*2.202f,.347f,-.3f+j*.337f,.134f,.092f,.18f,j==2?Neon:Gunmetal);
                    }
                    for(int j=0;j<2;j++)
                    {
                        var p=new V(s*(1.889f+j*.119f),.58f,1.22f);
                        h.Pipe(p,p+V.up*.775f,.083f,Iron);
                        h.Pipe(p+V.up*.775f,new V(.556f*s,2.796f,.286f+j*.174f),.083f,Ochre);
                    }
                }
                V root=new V(1.549f*s,1.484f,.655f);
                V head=new V(1.847f*s,s>0?6.164f:5.743f,1.309f);
                V clew=new V(.358f*s,2.889f,.816f);
                Sail(h,root,head,clew,.182f,s<0);
                V tip=new V(2.382f*s,3.46f,.471f);
                Sail(h,new V(s*1.828f,1.186f,-1.314f),tip,root,.117f,true);
                h.Tube(root,head,.091f,Carbon,7,.315f);
                if(!h.Far)
                {
                    h.Rod(head,new V(.408f*s,4.044f,.31f),.019f,Coal);
                    h.Rod(head,new V(s*1.963f,1.469f,1.647f),.02f,Rim);
                    h.Rod(root,tip,.058f,Gunmetal);
                }
            }
            h.Drum(0,1.177f,.098f,1.235f,.767f,.961f,Gunmetal,8);
            h.Drum(0,1.919f,.098f,1.001f,.131f,.977f,Gold,8);
            h.Drum(0,2.05f,.098f,.938f,1.012f,.758f,TeamPaint,8);
            h.Drum(0,2.838f,.098f,.89f,.436f,1.257f,Body,8);
            h.Pod(0,3.256f,.082f,2.509f,.422f,2.947f,Pearl,1.086f,.781f,0,-.203f);
            h.Pod(0,3.662f,-.119f,2.74f,.202f,3.301f,TeamPaint,.959f,.753f);
            h.Pod(0,3.862f,-.12f,2.555f,.486f,3.092f,Glass,.771f,.813f,0,.199f);
            h.Pod(0,4.287f,.075f,2.212f,.122f,2.63f,Carbon,.894f,.676f);
            h.Pod(0,4.407f,.075f,1.923f,.123f,2.4f,Pearl,.76f,.676f);
            h.Pod(0,4.518f,.097f,1.313f,.205f,1.701f,TeamPaint,.875f,.729f);
            for(int s=-1;s<=1;s+=2)
            {
                h.Rod(new V(s*.791f,1.642f,-.565f),new V(s*.512f,3.34f,-.811f),.174f,Body,.583f);
                h.Rod(new V(s*.114f,3.951f,-1.525f),new V(s*1.164f,3.986f,-.59f),.083f,Porthole,.846f);
                if(h.Far)continue;
                h.Rod(new V(s*1.182f,3.992f,-.56f),new V(s*1.182f,3.992f,.221f),.081f,Porthole);
                h.Rod(new V(s*.62f,3.833f,-1.273f),new V(s*.535f,4.365f,-.993f),.069f,Iron);
                h.Rod(new V(s*1.232f,3.832f,-.646f),new V(s*1.027f,4.332f,-.39f),.072f,Rim);
                h.Fence(new V(s*.325f,3.847f,-1.55f),new V(s*1.228f,3.847f,-.61f),.153f,Copper);
                Aerial(h,new V(s*.777f,4.406f,.097f),s>0?1.038f:.824f,true);
            }
            h.Drum(-.127f,4.717f,-.042f,.384f,.262f,.291f,Iron,10);
            h.Drum(-.127f,4.979f,-.042f,.231f,.121f,.151f,Neon,9);
            h.Tube(new V(.254f,4.623f,.384f),new V(.568f,7.78f,.088f),.119f,Carbon,7,.317f);
            h.Drum(.568f,7.748f,.088f,.082f,.107f,.051f,Neon,7);
            if(!h.Far)
            {
                h.Pennant(new V(.539f,7.548f,.115f),1.123f,.617f,C(0xe17925));
                h.Rod(new V(.411f,6.312f,.199f),new V(1.849f,6.158f,1.307f),.027f,Iron);
                h.Rod(new V(.414f,6.312f,.199f),new V(-1.849f,5.74f,1.307f),.027f,Iron);
                h.Rod(new V(-.211f,6.606f,.176f),new V(1.062f,6.606f,.176f),.054f,Silver,.712f);
                Aerial(h,new V(-.198f,6.569f,.176f),.47f,true);
            }
        }
    }
}
