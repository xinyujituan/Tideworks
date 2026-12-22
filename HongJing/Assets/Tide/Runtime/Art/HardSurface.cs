using UnityEngine;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal sealed partial class Hull
    {
        public void Tube(V a,V b,float radius,Color c,int sides=7,float taper=1,bool capped=true,bool top=true)
        {
            var q=Quaternion.FromToRotation(V.up,b-a);
            for(int j=0;j<sides;j++)
            {
                float t=(j+.5f)*Mathf.PI*2/sides;
                var d=q*new V(Mathf.Sin(t)*radius,0,Mathf.Cos(t)*radius);
                lo[j]=a+d;hi[j]=b+d*taper;
            }
            Seal(sides,c,capped,top);
        }
        public void Plated(float x,float y,float z,float w,float height,float d,Color c,float bevel=.045f,float taper=.87f,float cut=.22f,float shift=0)
        {
            if(Far){Pod(x,y,z,w,height,d,c,taper,cut,0,shift);return;}
            float rim=Mathf.Min(bevel,Mathf.Min(height*.32f,Mathf.Min(w,d)*.21f));
            Pod(x,y,z,w,height-rim,d,c,taper,cut,0,shift);
            var paint=Color.Lerp(c,White,.17f);paint.a=c.a;
            Pod(x,y+height-rim,z+shift,w*taper,rim,d*taper,paint,1-rim*1.52f/Mathf.Min(w*taper,d*taper),cut);
        }
        public void Pipe(V a,V b,float radius,Color c)
        {
            if(Far){Rod(a,b,radius*1.87f,c);return;}
            Tube(a,b,radius,c,8);
            var v=(b-a).normalized*radius*.48f;
            Tube(a,a+v,radius*1.22f,Seam,8);
            Tube(b-v,b,radius*1.22f,Seam,8);
            if((b-a).magnitude>radius*8.3f)
            {
                var m=(a+b)*.5f;
                Tube(m-v*.58f,m+v*.58f,radius*1.1f,Rail,8);
            }
        }
        public void Gantry(V a,V b,float tall,float thick,Color c)
        {
            float length=(b-a).magnitude;
            Rod(a,b,thick,c);
            if(Far)return;
            var raise=V.up*tall;
            Rod(a+raise,b+raise,thick*.82f,c);
            int count=Mathf.Clamp(Mathf.CeilToInt(length/tall*1.35f),2,18);
            for(int j=0;j<count;j++)
            {
                var p=V.Lerp(a,b,(float)j/count);
                var next=V.Lerp(a,b,(j+1f)/count);
                Rod(j%2==0?p+raise:p,j%2==0?next:next+raise,thick*.55f,c);
            }
        }
        public void Fence(V a,V b,float height,Color c,float thick=.027f)
        {
            if(Far)return;
            var dy=V.up*height;
            int n=Mathf.Clamp(Mathf.CeilToInt((b-a).magnitude/.4f),1,15);
            for(int j=0;j<=n;j++)
            {
                V p=V.Lerp(a,b,(float)j/n);
                Rod(p,p+dy,thick,c);
            }
            Rod(a+dy,b+dy,thick,c);
            Rod(a+dy*.48f,b+dy*.48f,thick*.63f,c);
        }
        public void Thicket(V center,float radius,float h,int blades,Color c,int seed)
        {
            for(int j=0;j<blades;j++)
            {
                float rad=seed+.618034f*j*Mathf.PI*2;
                V v=new V(Mathf.Cos(rad),0,Mathf.Sin(rad)),w=V.Cross(v,V.up);
                V basePos=center+v*radius*(.55f+.39f*Mathf.Sin(j*19+seed));
                float len=h*(.71f+.3f*Mathf.Cos(rad*2.83f));
                var n=w*.025f;
                var top=basePos+new V(.11f,len,.023f)+v*len*.46f;
                Triangle(basePos+n,top,basePos-n,c);
                if(j%5==0)
                {
                    var fruit=n*.42f;
                    Triangle(top-fruit,top+V.up*.073f+v*.033f,top+fruit,C(0xda9752));
                }
            }
        }
        readonly V[] crown=new V[40],joint=new V[40];

        // Weathered basalt has a consistent bedding direction across adjacent
        // columns. The lower joint is cut into the actual contour. The inner
        // lip catches light when seen from above, even in a small window.
        void BasaltFace(V a,V b,V c,V d,Color tint,float bottom,float top)
        {
            int k=vertices.Count;
            var n=SurfaceNormal(b-a,c-a);
            var m=SurfaceNormal(c-a,d-a);
            var jointNormal=n+m;
            var seam=jointNormal.sqrMagnitude<.00001f?n:jointNormal.normalized;
            Vertex(a,seam,tint,bottom);Vertex(b,n,tint,top);
            Vertex(c,seam,tint,top);Vertex(d,m,tint,bottom);
            indices.Add(k);indices.Add(k+1);indices.Add(k+2);
            indices.Add(k);indices.Add(k+2);indices.Add(k+3);
        }
        void SaltLedge(float x,float y,float z,float radius,float tall,float length,float cant,float seed,Color c,int sides)
        {
            V centre=new V(x,y,z);
            V shear=new V(cant,0,.084f+Mathf.Sin(seed*5.3f)*.092f)*tall;
            float yaw=.441f+Mathf.Sin(seed*3.34f)*.362f;
            float sin=Mathf.Sin(yaw),cos=Mathf.Cos(yaw);
            float breakSide=Mathf.Sin(seed*27f)>.08f?1:-1;
            float slope=(.135f+.114f*Mathf.Sin(1.643f*seed))*breakSide;
            float spread=.69f+Mathf.Cos(seed*3.72f)*.138f;
            bool deep=radius>.465f && tall>.51f;
            // Lean plates along the same fault line. Stagger the cleft on
            // alternate sides so the silhouettes do not read as stacked boxes.
            float split=.285f+.182f*Mathf.Cos(seed)+.146f;
            for(int j=0;j<sides;j++)
            {
                float a=seed*.316f+j*(Mathf.PI*2/sides);
                float u=Mathf.Sin(a),v=Mathf.Cos(a);
                float scale=.95f+.126f*Mathf.Sin(j*7.735f+seed)+.065f*Mathf.Cos(j*2.29f-seed);
                float across=radius*u*scale*(deep?.793f:.876f);
                float along=length*v*scale*1.134f;
                V radial=new V(across*cos+along*sin,0,along*cos-across*sin);
                float top=tall*(.889f+slope*u+.081f*Mathf.Sin(a*4.42f+seed)+v*.144f);
                V shoulder=radial*spread*(.994f+.125f*Mathf.Cos(j*26.17f+seed));
                float scar=Mathf.Sin(a*3.793f+seed);
                lo[j]=centre+radial*1.09f-V.up*.024f;
                hi[j]=centre+shear*.731f+shoulder*1.24f+V.up*top*(.76f+.137f*scar);
                joint[j]=V.LerpUnclamped(lo[j],hi[j],split+.104f*v-.099f*u)
                    +radial*(.046f+.113f*Mathf.Sin(a*3.2f+seed*.618f));
                crown[j]=centre+shear+shoulder*(.723f+.14f*Mathf.Cos(a*4.71f+seed))+V.up*top;
            }
            V crest=centre+V.up*tall*(.963f+.033f*Mathf.Cos(seed))+shear;
            for(int j=0;j<sides;j++)
            {
                int k=(j+1)%sides;
                float f=.956f+.091f*Mathf.Cos(j*7.47f+seed);
                Color shade=new Color(c.r*f,c.g*f,c.b*f,c.a);
                Color lip=new Color(c.r*(f+.071f),c.g*(f+.061f),c.b*(f+.045f),c.a);
                if(deep)
                {
                    BasaltFace(lo[k],joint[k],joint[j],lo[j],shade,.19f,.724f);
                    BasaltFace(joint[k],hi[k],hi[j],joint[j],shade,.55f,.932f);
                }
                else BasaltFace(lo[k],hi[k],hi[j],lo[j],shade,.25f,.911f);
                BasaltFace(hi[k],crown[k],crown[j],hi[j],lip,.804f,.989f);
                V n=SurfaceNormal(crown[k]-crown[j],crest-crown[j]);
                int b=vertices.Count;
                Vertex(crown[j],n,lip,.948f);Vertex(crown[k],n,lip,.936f);Vertex(crest,n,lip,.997f);
                indices.Add(b);indices.Add(b+1);indices.Add(b+2);
            }
        }

        public void Crag(float x,float y,float z,float radius,float tall,float length,float cant,float seed,Color c,int sides=7)
        {
            if(radius>.338f&&tall>.244f&&c.a>.77f&&c.a<.91f)
            {
                SaltLedge(x,y,z,radius,tall,length,cant,seed,c,sides);
                return;
            }
            float r0=Mathf.Sin(seed*23);
            float lean=cant*tall;
            for(int j=0;j<sides;j++)
            {
                float a=(j+seed*.71f)*Mathf.PI*2/sides;
                var radial=new V(Mathf.Sin(a)*radius,0,Mathf.Cos(a)*length);
                float scale=.84f+.17f*Mathf.Cos(a*7.1f+seed);
                lo[j]=new V(x,y,z)+radial*scale;
                hi[j]=new V(x+lean,y+tall*(.84f+.16f*Mathf.Sin(a+seed)+.066f*Mathf.Sin(a*5.3f)),z+r0*tall*.16f)+
                    radial*scale*(.44f+.23f*Mathf.Cos(a*2.5f+seed));
            }
            V top=new V(x+lean,y+tall*1.07f,z+r0*tall*.16f);
            for(int j=0;j<sides;j++)
            {
                int k=(j+1)%sides;
                float f=.73f+.33f*Mathf.Cos(j*7.47f+seed);
                var shade=new Color(c.r*f,c.g*f,c.b*f,c.a);
                Triangle(lo[k],hi[k],hi[j],shade,false);
                Triangle(lo[j],lo[k],hi[j],shade,false);
                Triangle(hi[j],hi[k],top,c,false);
            }
        }
    }
}
