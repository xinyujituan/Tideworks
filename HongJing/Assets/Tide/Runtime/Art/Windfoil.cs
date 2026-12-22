using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal static partial class ModelYard
    {
        // Twin hydrofoils, illuminated keel, a sloping enclosed canopy.
        static void Skiff(Hull h,Kind k)
        {
            bool hauler=k==Kind.Harvester,repair=k==Kind.Mender;
            float width=hauler?.472f:repair?.474f:.335f;
            float length=hauler?1.616f:repair?1.436f:1.31f;
            float cab=hauler?.492f:repair?.29f:.029f;
            h.Plated(0,.146f,-.031f,width*1.872f,.234f,length*.976f,Carbon,.048f,.788f,.829f,-.051f);
            for(int s=-1;s<=1;s+=2)
            {
                float x=width*s;
                h.Pod(x,.09f,0,.221f,.108f,length*.872f,Iron,1.087f,.84f,s*5);
                h.Pod(x,.175f,.027f,.254f,.229f,length*.931f,TeamPaint,.679f,.876f,s*5,-.152f);
                h.Pod(x,.079f,-.012f,.192f,.035f,length*.806f,Neon,.962f,.729f,s*5);
                V heel=new V(x,.327f,-length*.18f);
                V peak=new V(x+width*s*.365f,hauler?1.042f:repair?.649f:.78f,-length*.409f);
                V tip=new V(x,.221f,-length*.454f);
                h.Triangle(heel,peak,tip,repair?Pearl:TeamPaint);
                if(!h.Far)
                {
                    h.Rod(heel,peak,.054f,Pearl,.428f);
                    h.Rod(peak,tip,.034f,Carbon,.47f);
                    h.Triangle(heel,V.Lerp(peak,heel,.471f),V.Lerp(peak,tip,.537f),Ochre);
                    h.Pod(x,.402f,-.243f,.143f,.037f,.491f,Body,.89f,.483f,s*5);
                    h.Pod(x,.198f,-length*.446f,.152f,.099f,.138f,Iron,.762f,.374f,s*5);
                    h.Pod(x,.221f,-length*.487f,.107f,.058f,.051f,Neon);
                    h.Pod(x,.292f,length*.382f,.145f,.042f,.109f,Lamp,.914f,.58f);
                    for(int j=0;j<3;j++)h.Pod(x,.385f,-.096f*j,.184f,.027f,.043f,Coal,.941f,.106f,17*s);
                }
            }
            h.Plated(0,.328f,cab,width*1.629f,.163f,hauler?.574f:.836f,Silver,.03f,.797f,.723f,-.076f);
            h.Pod(0,.479f,cab-.047f,width*1.16f,.174f,hauler?.448f:.661f,Visor,.714f,.782f,0,-.109f);
            h.Pod(0,.648f,cab-.161f,width*.989f,.065f,hauler?.246f:.416f,TeamPaint,.773f,.784f,0,-.016f);
            if(!h.Far)
            {
                h.Pod(0,.33f,length*.442f,.242f,.058f,.119f,TeamPaint,.881f,.563f,0,-.047f);
                h.Pod(0,.376f,length*.404f,.21f,.031f,.096f,Porthole);
                h.Pod(0,.516f,cab+.061f,width*.878f,.071f,.246f,C(0x3f8699),.684f,.736f,0,-.077f);
                for(int s=-1;s<=1;s+=2)
                    h.Rod(new V(s*width*.511f,.464f,cab+.085f),new V(s*width*.319f,.679f,cab-.191f),.024f,Body);
            }
            if(hauler)
            {
                h.Plated(0,.337f,-.301f,.864f,.326f,.957f,Ochre,.037f,1.03f,.36f,.019f);
                h.Pod(0,.661f,-.284f,.894f,.106f,.924f,Gold,.969f,.345f);
                h.Pod(0,.751f,-.284f,.762f,.032f,.808f,Coal,1,.284f);
                if(!h.Far)
                {
                    for(int j=-2;j<=2;j++)h.Pod(0,.607f,-.279f+j*.144f,.925f,.095f,.063f,Iron);
                    h.Pod(0,.415f,-.758f,.421f,.116f,.077f,TeamPaint,.891f);
                    h.Drum(-.201f,.714f,.368f,.061f,.137f,.044f,Lamp,7);
                }
            }
            else if(repair)
            {
                // Light support canopy and broad symbol still read when the
                // portrait is only forty-eight pixels wide.
                h.Plated(0,.349f,-.299f,.972f,.396f,.987f,Pearl,.064f,.934f,.274f);
                h.Pod(0,.74f,-.295f,.763f,.037f,.79f,C(0x087380),.962f,.261f);
                h.Pod(0,.779f,-.295f,.195f,.027f,.636f,White,.992f,.062f);
                h.Pod(0,.782f,-.295f,.636f,.029f,.197f,White,.992f,.062f);
                for(int s=-1;s<=1;s+=2)
                {
                    h.Pod(.487f*s,.467f,-.303f,.102f,.092f,.683f,Porthole);
                    h.Pod(.462f*s,.58f,-.137f,.121f,.077f,.283f,Window);
                }
            }
            else
            {
                h.Drum(0,.384f,-.442f,.183f,.104f,.161f,TeamPaint,8);
                h.Drum(0,.487f,-.442f,.144f,.111f,.107f,Carbon,8);
                h.Drum(0,.598f,-.442f,.072f,.066f,.051f,Porthole,7);
                if(!h.Far)Aerial(h,new V(.142f,.367f,-.411f),.584f,false);
            }
        }
        public static Mesh Hold()
        {
            var h=new Hull();
            for(int j=-1;j<=1;j++)
            for(int i=-1;i<=1;i++)
            {
                float r=(i*j+2)*.232f;
                float x=.198f*i,z=.218f*j;
                float peak=.124f+.091f*Mathf.Abs(Mathf.Cos(i*6.97f+j*1.587f))+(i==0?.087f:0);
                h.Crag(x,-.026f,z,.153f,peak,.137f,.29f,r,i==j?Ochre:Gold,5);
                h.Crag(x+.056f,.012f,z-.029f,.06f,peak*.88f,.071f,-.163f,r,Lamp,5);
            }
            return h.Finish("舱内潮晶");
        }
        static void WindSeeker(Hull h)
        {
            h.Pod(0,.102f,.06f,.471f,.197f,1.231f,TeamPaint,.787f,.813f,0,-.144f);
            h.Pod(0,.299f,-.055f,.302f,.156f,.719f,Visor,.51f,.911f,0,-.141f);
            h.Pod(0,.134f,.557f,.174f,.121f,.161f,Lamp,.761f,.383f);
            for(int s=-1;s<=1;s+=2)
            {
                V nose=new V(0,.186f,.55f),tail=new V(0,.149f,-.413f),joint=new V(.696f*s,.081f,-.264f);
                h.Triangle(nose,joint,tail,Pearl);
                h.Triangle(tail,joint,new V(.856f*s,.137f,.149f),TeamPaint);
                h.Rod(nose,joint,.061f,TeamPaint,.771f);
                h.Rod(tail,joint,.043f,Silver,.674f);
                float x=.514f*s;
                h.Drum(x,.042f,-.052f,.278f,.171f,.228f,Gunmetal,10);
                h.Drum(x,.209f,-.052f,.238f,.083f,.209f,TeamPaint,10);
                h.Drum(x,.292f,-.052f,.178f,.024f,.159f,Coal,10);
                h.Hoop(x,.32f,-.052f,.163f,.041f,Neon,12);
                V fin=new V(.166f*s,.287f,-.308f);
                h.Triangle(fin+V.forward*.166f,fin+new V(.186f*s,.314f,-.164f),fin-V.forward*.226f,TeamPaint);
                if(h.Far)continue;
                h.Drum(x,.308f,-.052f,.072f,.071f,.03f,Rim,8);
                h.Pod(.15f*s,.191f,-.519f,.123f,.084f,.18f,Carbon);
                h.Pod(.15f*s,.205f,-.617f,.081f,.043f,.064f,Neon);
                h.Rod(joint,new V(.856f*s,.137f,.149f),.047f,Gold,.616f);
            }
        }
    }
}
