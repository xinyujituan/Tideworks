using UnityEngine;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal sealed partial class Hull
    {
        // A fixed luff, stitched seams and a split fly. Store distance to the mast in the
        // sculpted AO channel so the shader can move only the unsupported fabric.
        public void Pennant(V root,float w,float h,Color cloth)
        {
            cloth.a=.243f;
            Color gold=C(0xf8bc69,.243f);
            V Along(float p,float v)
            {
                float flutter=.123f*Mathf.Sin(p*7.8f+.61f*v)*p;
                float gap=(1-Mathf.Abs(v*2-1))*Mathf.Max(0,p-.71f)*.57f;
                return root+new V((p-gap)*w,-h*(v*.91f+p*.16f+p*.127f*Mathf.Sin(p*4.35f)),flutter+.014f*p);
            }
            void Fabric(V a,V b,V c,V d,float left,float right,Color color)
            {
                int i=Count;
                var n=V.Cross(b-a,c-a).normalized;
                Vertex(a,n,color,left);Vertex(b,n,color,left);Vertex(c,n,color,right);Vertex(d,n,color,right);
                indices.Add(i);indices.Add(i+1);indices.Add(i+2);indices.Add(i);indices.Add(i+2);indices.Add(i+3);
                Vertex(a,-n,color,left);Vertex(b,-n,color,left);Vertex(c,-n,color,right);Vertex(d,-n,color,right);
                indices.Add(i+4);indices.Add(i+6);indices.Add(i+5);indices.Add(i+4);indices.Add(i+7);indices.Add(i+6);
            }
            for(int a=0;a<9;a++)for(int b=0;b<4;b++)
            {
                float u=a/9f,r=(a+1)/9f,j=b*.25f,k=j+.25f;
                Fabric(Along(u,j),Along(u,k),Along(r,k),Along(r,j),.21f+.79f*u,.21f+.79f*r,
                    a==1||b==1&&a>1&&a<5?gold:cloth);
            }
        }
    }
    internal static partial class ModelYard
    {
        static void HarbourMast(Hull h,bool wind)
        {
            V hinge=new V(.488f,3.681f,.22f);
            h.Drum(hinge.x,hinge.y,hinge.z,.203f,.196f,.181f,Iron,9);
            h.Tube(hinge+V.up*.18f,hinge+V.up*1.38f,.104f,Body,10,.583f);
            h.Tube(hinge+V.up*1.37f,hinge+V.up*3.124f,.055f,Iron,8,.612f);
            h.Tube(hinge+V.up*.616f,hinge+V.up*.83f,.104f,TeamPaint,9,.92f);
            for(int j=0;j<3;j++)
            {
                float theta=j*2.094f+.63f;
                V d=new V(Mathf.Cos(theta),0,Mathf.Sin(theta));
                h.Rod(hinge+d*.333f+V.up*.019f,hinge+d*.041f+V.up*1.19f,.038f,Gunmetal);
                h.Rod(hinge+d*.242f+V.up*.353f,hinge+d*.023f+V.up*2.215f,.017f,Body);
            }
            for(int j=0;j<3;j++)
            {
                var location=hinge+V.up*(1.21f+j*.325f);
                float size=.398f-j*.059f;
                h.Rod(location-V.right*size,location+V.right*size,.043f,Gunmetal);
                h.Rod(location-V.right*size,location-V.right*size+V.up*.173f,.036f,j==0?Neon:Iron);
                h.Rod(location+V.right*size,location+V.right*size+V.up*.188f,.034f,j==0?Neon:Body);
                h.Drum(location.x,location.y,location.z,.089f,.113f,.079f,j==2?Orange:Rim,8);
            }
            var pennant=hinge+V.up*2.938f;
            h.Pennant(pennant,1.234f,.608f,wind?C(0xff802f):C(0xd75028));
            h.Drum(hinge.x,hinge.y+3.102f,hinge.z,.076f,.127f,.047f,Neon,8);
            h.Drum(hinge.x,hinge.y+3.231f,hinge.z,.056f,.032f,.046f,Iron,8);
            Aerial(h,new V(.639f,3.71f,-.218f),1.863f,true);
            Aerial(h,new V(-.472f,3.714f,.563f),1.184f,false);
        }

        static void AuxiliaryWing(Hull h,float s,bool wind)
        {
            float x=s*2.123f;
            for(int i=0;i<3;i++)
            {
                float z=-1.634f+i*1.19f;
                h.Plated(x,.181f,z,.652f,1.245f,.767f,Gunmetal,.074f,.671f,.22f,.146f);
                h.Plated(x,.258f,z,.665f,1.084f,.645f,Pearl,.068f,.66f,.38f,.109f);
                h.Pod(x,.311f,z-.251f,.339f,.304f,.179f,Iron,.855f,.26f,0,.057f);
                h.Pod(x,.528f,z-.297f,.232f,.067f,.101f,Neon);
                h.Pod(s*2.386f,.372f,z+.012f,.126f,.364f,.511f,TeamPaint,.835f,.106f,0,.019f);
                h.Pod(x,1.331f,z+.09f,.376f,.074f,.433f,Body);
                h.Pod(x,1.407f,z+.09f,.231f,.039f,.283f,Iron);
            }
            float frame=s*1.914f;
            V stop=new V(frame,1.642f,-.98f);
            h.Pipe(stop-V.up*.386f,stop,.083f,Iron);
            h.Pipe(stop,stop+V.forward*1.521f,.082f,Iron);
            h.Pipe(stop+V.forward*1.521f,stop+new V(-.76f*s,.546f,1.521f),.081f,Iron);
            h.Fence(new V(s*1.334f,1.244f,-1.476f),new V(s*1.334f,1.244f,.003f),.217f,Copper);
            for(int j=0;j<2;j++)
            {
                float barrel=s*(1.567f+j*.354f);
                h.Drum(barrel,1.426f,-1.214f,.149f,.044f,.148f,Coal,9);
                h.Drum(barrel,1.47f,-1.214f,.133f,.153f,.117f,Body,9);
                h.Drum(barrel,1.623f,-1.214f,.113f,.03f,.103f,wind?Orange:Iron,8);
                h.Drum(barrel,1.654f,-1.214f,.062f,.017f,.057f,Black,7);
            }
        }
    }
}
