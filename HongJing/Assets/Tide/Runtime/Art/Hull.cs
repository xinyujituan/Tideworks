using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Tide.Client.Palette;
using V = UnityEngine.Vector3;
namespace Tide.Client
{
    // Flat, closed hard-surface parts. The builder is only used when a model or a map is loaded.
    internal sealed partial class Hull
    {
        readonly List<V> vertices,normals;
        readonly List<Color32> colors;
        readonly List<Vector2> occlusion;
        readonly List<Vector4> trim;
        readonly List<int> indices;
        readonly bool scenery;
        internal long BytesReserved {get;private set;}
        internal int Growths {get;private set;}
        internal long LiveBytes=0;
        public Hull():this(false){}
        // Scenery is a single strip of static land. It never exports UV1
        // (panel trim). The optional foreground models keep their own UV1.
        internal Hull(bool strip)
        {
            scenery=strip;
            int size=strip?16384:2048;
            vertices=new List<V>(size);normals=new List<V>(size);
            colors=new List<Color32>(size);occlusion=new List<Vector2>(size);
            trim=strip?null:new List<Vector4>(size);
            indices=new List<int>(size*2);
            LiveBytes=BytesReserved=(long)size*(strip?44:60);
        }
        void ExpandStrip()
        {
            // Two XYZ vectors, four paint bytes, one UV pair and at most
            // two indices per vertex including both end caps. Measure
            // actual backing stores, excluding List and array headers.
            int count=vertices.Capacity*2;
            vertices.Capacity=count;
            normals.Capacity=count;
            colors.Capacity=count;
            occlusion.Capacity=count;
            indices.Capacity=count*2;
            LiveBytes=(long)count*44;
            BytesReserved+=LiveBytes;
            Growths++;
        }
        internal void ReuseStrip()
        {
            vertices.Clear();normals.Clear();colors.Clear();
            occlusion.Clear();indices.Clear();
            Scale=1;Center=V.zero;Rotation=Quaternion.identity;Far=true;
        }
        readonly V[] lo = new V[40], hi = new V[40];
        public bool Far;
        public int Count => vertices.Count;
        public V Center;
        // The same parcel coordinate on every face keeps overhanging rock
        // and scrub together when only one cell is demolished. Reserve y=0
        // for non-destructible meshes. Retain AO in the middle half of U.
        public bool Parcel;
        public float Scale=1;
        public Quaternion Rotation=Quaternion.identity;

        // Vector3.normalized treats triangles below 1e-5 square units as zero.
        // Fine trim can be smaller than that even when its screen area is appreciable.
        static V SurfaceNormal(V side,V axis)
        {
            var normal=V.Cross(side,axis);
            float area=normal.sqrMagnitude;
            return area>1e-20f?normal/Mathf.Sqrt(area):V.up;
        }
        void Vertex(V p, V normal, Color32 color,float ao,Vector4 detail=default)
        {
            if(scenery && vertices.Count==vertices.Capacity)ExpandStrip();
            if(scenery && Rotation.x==0 && Rotation.y==0 && Rotation.z==0 && Scale==1)
            {
                vertices.Add(Center+p);normals.Add(normal);
            }
            else
            {
                vertices.Add(Center + Rotation*(p*Scale));
                normals.Add(Rotation*normal);
            }
            colors.Add(color);
            occlusion.Add(Parcel ? new Vector2(Center.x+.25f+.5f*ao,Center.z+.5f) : new Vector2(ao,0));
            if(!scenery)trim.Add(detail);
        }

        public void Face(V a,V b,V c,V d,Color col,float dark=1f)
        {
            var n=SurfaceNormal(b-a,c-a);
            int k=vertices.Count;
            float w=(d-a).magnitude*Scale,h=(a-b).magnitude*Scale;
            Vertex(a,n,col,dark,new Vector4(0,0,w,h)); Vertex(b,n,col,1f,new Vector4(0,1,w,h));
            Vertex(c,n,col,1f,new Vector4(1,1,w,h)); Vertex(d,n,col,dark,new Vector4(1,0,w,h));
            indices.Add(k);indices.Add(k+1);indices.Add(k+2);
            indices.Add(k);indices.Add(k+2);indices.Add(k+3);
        }

        public void Triangle(V a,V b,V c,Color col,bool both=true)
        {
            var n=SurfaceNormal(b-a,c-a);
            int k=vertices.Count;
            Vertex(a,n,col,.45f); Vertex(b,n,col,1); Vertex(c,n,col,1);
            indices.Add(k);indices.Add(k+1);indices.Add(k+2);
            if(both) Triangle(c,b,a,col,false);
        }

        // Ring follows +Z towards +X. A split rim gives roofs a narrow ceramic bevel.
        void Seal(int count,Color col,bool bottom=false,bool top=true)
        {
            for(int j=0;j<count;j++)
            {
                int next=(j+1)%count;
                Face(lo[next],hi[next],hi[j],lo[j],col,.21f);
            }
            if(!top&&!bottom)return;
            var n=SurfaceNormal(hi[1]-hi[0],hi[count/2]-hi[0]);
            if(top)
            {
                int first=vertices.Count;
                for(int j=0;j<count;j++) Vertex(hi[j],n,col,1f);
                for(int j=1;j<count-1;j++) {indices.Add(first);indices.Add(first+j);indices.Add(first+j+1);}
            }
            if(!bottom) return;
            int b=vertices.Count;
            for(int j=count-1;j>=0;j--) Vertex(lo[j],-n,col,.18f);
            for(int j=1;j<count-1;j++) {indices.Add(b);indices.Add(b+j);indices.Add(b+j+1);}
        }

        public void Pod(float x,float y,float z,float w,float h,float d,Color col,float taper=.9f,float cut=.2f,float yaw=0,float lean=0)
        {
            w*=.5f; d*=.5f;
            float r=Mathf.Min(w,d)*Mathf.Clamp(cut,.01f,.92f);
            var q=Quaternion.Euler(0,yaw,0);
            var c=new V(x,y,z);
            int count = Far && cut<.35f ? 4 : 8;
            if(count==4)
            {
                lo[0]=new V(-w,0,d); lo[1]=new V(w,0,d);lo[2]=new V(w,0,-d);lo[3]=new V(-w,0,-d);
            }
            else
            {
                lo[0]=new V(-w+r,0,d);lo[1]=new V(w-r,0,d);lo[2]=new V(w,0,d-r);lo[3]=new V(w,0,-d+r);
                lo[4]=new V(w-r,0,-d);lo[5]=new V(-w+r,0,-d);lo[6]=new V(-w,0,-d+r);lo[7]=new V(-w,0,d-r);
            }
            for(int i=0;i<count;i++)
            {
                hi[i]=c+q*(lo[i]*taper+new V(0,h,lean)); lo[i]=c+q*lo[i];
            }
            Seal(count,col);
        }

        public void Drum(float x,float y,float z,float radius,float h,float top,Color col,int sides=12,float phase=0f)
        {
            if(Far) sides=Mathf.Min(7,sides);
            V a=new V(x,y,z);
            for(int j=0;j<sides;j++)
            {
                float t=(j+.5f)*Mathf.PI*2/sides+phase;
                V radial=new V(Mathf.Sin(t),0,Mathf.Cos(t));
                lo[j]=a+radial*radius;hi[j]=a+V.up*h+radial*Mathf.Max(top,.003f);
            }
            Seal(sides,col);
        }

        public void Rod(V a,V b,float width,Color col,float ratio=1)
        {
            var q=Quaternion.FromToRotation(V.up,b-a);
            for(int j=0;j<4;j++)
            {
                var d=q*new V(j==0||j==3?-width:width,0,j<2?width:-width)*.5f;
                lo[j]=a+d;hi[j]=b+d*ratio;
            }
            Seal(4,col,true);
        }
        public void Hoop(float x,float y,float z,float radius,float band,Color c,int sides=22)
        {
            if(Far) sides=10;
            for(int j=0;j<sides;j++)
            {
                float t=j*Mathf.PI*2/sides,t2=(j+1)*Mathf.PI*2/sides;
                V a=new V(Mathf.Sin(t),0,Mathf.Cos(t)),b=new V(Mathf.Sin(t2),0,Mathf.Cos(t2)),m=new V(x,y,z);
                Face(m+a*(radius-band),m+a*radius,m+b*radius,m+b*(radius-band),c);
            }
        }
        public void Kite(V bottom,V top,V tip,Color c)
        {
            V crease=(bottom+top+tip)/3f+V.forward*.09f;
            Triangle(bottom,top,crease,c);Triangle(top,tip,crease,c);
            Triangle(tip,bottom,crease,c);
            Rod(bottom,top,.038f,Seam);
        }

        public Mesh Finish(string name)
        {
            var mesh=new Mesh {name=name,indexFormat=vertices.Count>65000 ? IndexFormat.UInt32 : IndexFormat.UInt16};
            mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetColors(colors);
            mesh.SetUVs(0,occlusion);
            if(!Far&&!scenery)mesh.SetUVs(1,trim);
            mesh.SetTriangles(indices,0,true);
            if(scenery && indices.Capacity>vertices.Capacity*2)
                throw new System.InvalidOperationException("堤岸索引缓冲区超出预留，请核对网格计数");
            return mesh;
        }
    }
}
