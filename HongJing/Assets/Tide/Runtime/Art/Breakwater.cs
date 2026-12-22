using UnityEngine;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    internal static partial class HarborWorks
    {
        // Small foliage and loose shale follow the shoulder, leaving the travel surface open.
        public static void Verge(Hull h,System.Func<float> rand,int seed,bool tall)
        {
            var ochre=C(0xcb9252);
            var rust=C(0xa54822);
            var frost=C(0xd8c685);
            var smoke=C(0x60614f);
            for(int j=0;j<(tall?12:6);j++)
            {
                float a=rand()*Mathf.PI*2, r=(.24f+rand())*.811f;
                V off=new V(r*Mathf.Cos(a),0,r*.7f*Mathf.Sin(a));
                float size=(rand()*.129f+.062f)*(tall?1.22f:.88f);
                h.Crag(off.x,-.012f,off.z,size*1.39f,size*.69f,size,-.25f,a,j%3==0?Chalk:Slate,5);
                if((j&1)==1)continue;
                Color tint=Color.Lerp(j%3==0?rust:smoke,j%3==1?frost:ochre,rand());
                h.Thicket(off,size*.8f,(rand()*.17f+.103f)*(tall?1.5f:1),9,tint,seed+j);
            }
            if(!tall)return;
            // Branches of rusty sea lavender, two-height leaf sprays.
            for(int j=0;j<9;j++)
            {
                float a=rand()*6.28f,r=rand()*.32f;
                V foot=new V(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r);
                V tip=foot+new V(foot.x+.05f,rand()*.24f+.17f,foot.z*.61f);
                V side=V.Cross(tip-foot,V.up).normalized*.032f;
                var light=Color.Lerp(rust,ochre,rand());
                h.Triangle(foot+side,foot-side,tip,smoke);
                for(int i=0;i<3;i++)
                {
                    var basePos=V.Lerp(foot,tip,.45f+.21f*i);
                    h.Triangle(basePos-side,basePos+side,basePos+V.up*.064f+side*(i%2==0?2:-2),light);
                }
            }
        }

        public static void Breakwater(Hull h,int id,System.Func<float> rand)
        {
            float l=.45f+rand()*.6f;
            for(int j=0;j<4;j++)
            {
                float x=rand()*1.5f-.72f,z=-.808f-rand()*1.29f;
                float size=l*(.465f+rand()*.33f);
                float height=(.67f+rand()*.94f)*size;
                h.Crag(x,-.116f,z,size,height,size*.861f,-.211f,id+j*25,j%2==0?Basalt:Slate);
                h.Crag(x+.364f,-.046f,z+.099f,size*.564f,height*.634f,size*.54f,-.344f,1.57f+j,Chalk,6);
                if(j%2==1)h.Thicket(new V(x-.146f,0,z+.303f),.156f,.348f,16,Straw,id+j);
            }
        }

        public static void QuayShed(Hull h,float yaw)
        {
            h.Rotation=Quaternion.Euler(0,yaw,0);
            h.Pod(0,-.081f,-1.56f,3.19f,.289f,2.13f,Alloy,.975f,.064f);
            h.Pod(0,.206f,-1.557f,3.143f,.057f,2.107f,WhiteStone,.96f,.053f);
            h.Pod(0,.26f,-1.583f,2.98f,.049f,1.939f,Coal,.97f,.08f);
            for(int j=0;j<3;j++)
            {
                float x=-.778f+j*.775f;
                int rows=j==0?2:1;
                for(int n=0;n<rows;n++)
                {
                    float y=.306f+n*.58f;
                    var paint=j==0?(n==0?C(0x346273):C(0xcca269)):j==2?C(0x517b7b):C(0xad5927);
                    h.Pod(x,y,-1.546f,.713f,.549f,1.47f,paint,.984f,.046f);
                    for(int s=-1;s<=1;s+=2)
                    {
                        h.Pod(x+s*.312f,y,-1.551f,.053f,.574f,1.496f,Alloy);
                        h.Pod(x+s*.137f,y+.052f,-.798f,.03f,.461f,.053f,WhiteStone);
                    }
                    for(int t=-4;t<=4;t++)h.Pod(x,y+.548f,-1.54f+t*.145f,.598f,.027f,.055f,Color.Lerp(paint,Slate,.42f));
                    h.Pod(x,y+.379f,-.797f,.167f,.076f,.031f,WhiteStone);
                }
            }
            h.Rod(new V(-1.468f,.46f,-.63f),new V(-1.468f,.46f,-2.481f),.061f,Gold);
            for(int j=-1;j<=1;j+=2)
            {
                h.Pod(j*1.466f,.251f,-1.451f,.127f,.233f,.153f,Coal);
                h.Pod(j*1.466f,.485f,-1.451f,.151f,.077f,.162f,Lamp);
                h.Pod(j*1.349f,.104f,-2.594f,.152f,.266f,.169f,Rust);
            }
            h.Rotation=Quaternion.identity;
        }

        public static Mesh ArcLamp()
        {
            var h=new Hull();
            h.Plated(0,.03f,0,.336f,.199f,.395f,Alloy,.05f);
            h.Pod(0,.2f,0,.174f,.363f,.181f,Coal,.96f);
            h.Pod(0,.276f,0,.183f,.107f,.193f,Gold);
            h.Drum(0,.549f,0,.061f,1.253f,.035f,Alloy,8);
            h.Drum(0,.559f,0,.071f,.063f,.068f,WhiteStone,8);
            h.Drum(0,1.519f,0,.063f,.132f,.06f,Coal,8);
            h.Rod(new V(0,1.69f,0),new V(0,1.886f,.154f),.081f,Alloy);
            h.Pod(0,1.758f,.194f,.382f,.071f,.288f,Coal);
            h.Pod(0,1.828f,.194f,.343f,.139f,.264f,Lamp,.982f);
            h.Pod(0,1.962f,.194f,.417f,.093f,.35f,Gun,.843f);
            for(int j=-1;j<=1;j+=2)h.Pod(.171f*j,1.808f,.194f,.038f,.184f,.303f,Gun);
            return h.Finish("航道夜灯");
        }
        static Color Gun=>C(0x47525a);
    }
}
