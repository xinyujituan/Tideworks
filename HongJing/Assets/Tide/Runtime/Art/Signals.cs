using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal sealed class Signals:IDisposable
    {
        readonly Mesh mesh;
        readonly Material overlay;
        readonly RenderParams draw;
        readonly List<V> verts=new List<V>(32768);
        readonly List<Color32> tints=new List<Color32>(32768);
        readonly List<int> faces=new List<int>(49152);
        public bool Submitting=>verts.Count>0;
        readonly V forward;
        public Signals(Camera camera,bool foreground=false)
        {
            mesh=new Mesh{name="行军线 · 选择圈 · 信号",indexFormat=IndexFormat.UInt32};
            mesh.MarkDynamic();
            overlay=new Material(Resources.Load<Shader>("Tide/Signal"));
            if(foreground)
            {
                overlay.SetFloat("_DepthTest",(float)CompareFunction.Always);
                // Draw after ground feedback but before canvas elements.
                overlay.renderQueue=(int)RenderQueue.Transparent-1;
            }
            forward=Quaternion.Euler(40,-33,0)*V.forward;
            draw=new RenderParams(overlay){camera=camera};
        }
        public void Quad(V a,V b,V c,V d, Color32 color)
        {
            int i=verts.Count;verts.Add(a);verts.Add(b);verts.Add(c);verts.Add(d);
            tints.Add(color);tints.Add(color);tints.Add(color);tints.Add(color);
            faces.Add(i);faces.Add(i+1);faces.Add(i+2);
            faces.Add(i);faces.Add(i+2);faces.Add(i+3);
        }
        public void Beam(V a,V b,float width,Color color)
        {
            V n=Vector3.Cross(b-a,V.up).normalized*width*.5f;
            Quad(a-n,a+n,b+n,b-n,color);
        }
        public void ScreenBeam(V a,V b,float width,Color color)
        {
            var cross=V.Cross(b-a,forward);
            if(cross.sqrMagnitude<1e-10f)return;
            V n=cross.normalized*(width*.5f);
            Quad(a-n,a+n,b+n,b-n,color);
        }
        public void Brackets(V p,float radius,float bold,Color color)
        {
            for(int j=0;j<4;j++)
            {
                V a=j<2?V.right:V.left,b=(j&1)==0?V.forward:V.back;
                var corner=p+(a+b)*(radius*.806f);
                Beam(corner,corner-a*radius*.325f,bold,color);
                Beam(corner,corner-b*radius*.325f,bold,color);
            }
        }
        public void Tile(V p,float r,Color color)
        {
            var a=V.right*r;var b=V.forward*r;
            Quad(p-a-b,p-a+b,p+a+b,p+a-b,color);
        }
        static V RingVector(float t)=>new V(Mathf.Cos(t),0,Mathf.Sin(t));
        public void Ring(V p,float r,float band,Color color,int n=24,bool dashed=false)
        {
            float d=Mathf.PI*2/n;
            V a=V.right;
            for(int j=1;j<=n;j++)
            {
                V b=RingVector(j*d);
                if(!dashed||j%2==1) Quad(p+a*r,p+b*r,p+b*(r-band),p+a*(r-band),color);
                a=b;
            }
        }
        public void Sectors(V p,float r,float width,Color color)
        {
            // Four short arcs at the perimeter keep the aircraft silhouette free.
            for(int k=0;k<4;k++)
            {
                float heading=k*(Mathf.PI*.5f);
                V a=RingVector(heading-.215f);
                for(int j=1;j<=6;j++)
                {
                    V b=RingVector(heading-.215f+j*(.43f/6));
                    Quad(p+a*r,p+b*r,p+b*(r-width),p+a*(r-width),color);
                    a=b;
                }
            }
        }
        public void Arc(V p,float r,float band,Color color,float part,int n)
        {
            float stop=Mathf.Clamp01(part)*n;
            V a=RingVector(Mathf.PI*.5f);
            for(int i=0;i<stop;i++)
            {
                V b=RingVector(Mathf.PI*(.5f-2*Mathf.Min(i+1,stop)/n));
                Quad(p+a*r,p+b*r,p+b*(r-band),p+a*(r-band),color);
                a=b;
            }
        }
        public void Paint()
        {
            if(verts.Count==0)return;
            mesh.Clear();
            mesh.SetVertices(verts);mesh.SetColors(tints);mesh.SetTriangles(faces,0);
            mesh.bounds=new Bounds(new V(64,0,64),new V(420,40,420));
            Graphics.RenderMesh(draw,mesh,0,Matrix4x4.identity);
            verts.Clear(); tints.Clear();faces.Clear();
        }
        public void Dispose(){UnityEngine.Object.Destroy(mesh);UnityEngine.Object.Destroy(overlay);}
    }
}
