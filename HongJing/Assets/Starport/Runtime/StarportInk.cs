using UnityEngine;
using UnityEngine.UI;

namespace Starport
{
    internal enum Sign { Enlist, Spin, Profile, Reveal, Hide, Lock, Back, Check, Close, Play, More, Arrow, Refresh, Connection, Logout, ArrowLeft }
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class StarportInk:MaskableGraphic
    {
        internal Sign shape;
        internal float radius;
        internal bool solid,gradient;
        internal Color other;
        VertexHelper mesh;
        Vector2 center;
        float unit;
        Vector2 Map(float x,float y)=>center+new Vector2(x-16,16-y)*unit;
        Vector2 Normal(float deg)=>new Vector2(Mathf.Cos(deg*Mathf.Deg2Rad),Mathf.Sin(deg*Mathf.Deg2Rad));
        void Add(Vector2 p,Color c)=>mesh.AddVert(p,c,Vector2.zero);
        void Tri(Vector2 a,Vector2 b,Vector2 c,Color shade)
        {
            int k=mesh.currentVertCount;Add(a,shade);Add(b,shade);Add(c,shade);mesh.AddTriangle(k,k+1,k+2);
        }
        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color ca,Color cb)
        {
            int i=mesh.currentVertCount;
            Add(a,ca);Add(b,ca);Add(c,cb);Add(d,cb);
            mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i,i+2,i+3);
        }
        void Edge(Vector2 a,Vector2 b,float size,Color c)
        {
            Vector2 p=(b-a).normalized;
            var v=new Vector2(-p.y,p.x)*(.5f*size*unit);
            Quad(a+v,a-v,b-v,b+v,c,c);
        }
        void L(float x,float y,float x2,float y2,float w=2.1f)=>Edge(Map(x,y),Map(x2,y2),w,color);
        void Curve(float x,float y,float radius,float from=0,float to=360,float w=2.1f,bool fade=false)
        {
            int count=Mathf.CeilToInt((to-from)/10);
            var at=Map(x,y);
            for(int i=0;i<count;i++)
            {
                float a=(float)i/count,b=(float)(i+1)/count;
                var f=Normal(Mathf.Lerp(from,to,a))*unit;
                var g=Normal(Mathf.Lerp(from,to,b))*unit;
                Color c=color,d=color;
                if(fade){c.a*=a;d.a*=b;}
                Quad(at+f*(radius-w*.5f),at+f*(radius+w*.5f),at+g*(radius+w*.5f),at+g*(radius-w*.5f),c,d);
            }
        }
        void Card(Rect r)
        {
            float size=Mathf.Min(Mathf.Min(r.width,r.height)*.5f,radius);
            if(size<=0)
            {
                Quad(r.min,new Vector2(r.xMin,r.yMax),r.max,new Vector2(r.xMax,r.yMin),color,gradient?other:color);return;
            }
            int n=8;
            Add(center,color);
            for(int side=0;side<4;side++)
            {
                float x=side==0||side==3?r.xMax-size:r.xMin+size;
                float y=side<2?r.yMax-size:r.yMin+size;
                for(int i=0;i<=n;i++)Add(new Vector2(x,y)+Normal(90*(side+(float)i/n))*size,color);
            }
            int end=mesh.currentVertCount-1;
            for(int i=1;i<=end;i++)mesh.AddTriangle(0,i,i==end?1:i+1);
        }
        protected override void OnPopulateMesh(VertexHelper v)
        {
            v.Clear();mesh=v;
            var rect=rectTransform.rect;
            center=rect.center;
            unit=Mathf.Min(rect.width,rect.height)/32;
            if(solid){Card(rect);return;}
            switch(shape)
            {
                case Sign.Enlist:
                    Curve(12,9,5);Curve(12,26,10,10,180);L(25,12,25,22);L(20,17,30,17);break;
                case Sign.Spin:Curve(16,16,13,0,320,3,true);break;
                case Sign.Profile:Curve(16,10,6);Curve(16,27,11,0,180);break;
                case Sign.Lock:
                    Curve(16,12,6,0,180);L(7,12,25,12);L(7,11,7,27);L(25,11,25,27);L(7,27,25,27);L(16,17,16,22);break;
                case Sign.Hide:case Sign.Reveal:
                    L(3,16,10,9);L(10,9,22,9);L(22,9,29,16);L(29,16,22,23);L(22,23,10,23);L(10,23,3,16);
                    Curve(16,16,4);if(shape==Sign.Hide)L(5,4,27,28,2.6f);break;
                case Sign.Check:L(6,16,13.5f,23.5f,3.2f);L(12,23.5f,26,9,3.2f);break;
                case Sign.Close:L(7,7,25,25);L(25,7,7,25);break;
                case Sign.Play:Tri(Map(8,4),Map(8,28),Map(28,16),color);break;
                case Sign.More:L(6,12,16,22);L(16,22,26,12);break;
                case Sign.Arrow:case Sign.Logout:
                    L(6,16,27,16);L(18,7,27,16);L(18,25,27,16);
                    if(shape==Sign.Logout){L(4,4,4,28);L(4,4,13,4);L(4,28,13,28);}break;
                case Sign.Back:case Sign.ArrowLeft:
                    L(16,6,6,16);L(6,16,16,26);L(6,16,27,16);break;
                case Sign.Refresh:Curve(16,16,11,58,388);L(26,5,26,12);L(26,12,18,12);break;
                case Sign.Connection:
                    L(4,6,28,6);L(4,16,28,16);L(4,26,28,26);L(11,3,11,9,4);L(21,13,21,19,4);L(11,23,11,29,4);break;
            }
        }
    }
}
