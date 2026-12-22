using System;
using Tide.Sim;
using UnityEngine;
namespace Tide.Client
{
    // The service road and pier paving are paint. Navigation always uses the original map cells.
    internal static class HarborRoute
    {
        // Arc-length samples for the service ramp behind the warehouses.
        // Both the shoulder and the painted stripes use this same curve.
        readonly struct RoadArc
        {
            public readonly Vector2 origin,step;
            public readonly float along,length,inverse;
            public RoadArc(Vector2 start,Vector2 end,float s)
            {
                origin=start;step=end-start;
                length=step.magnitude;
                along=s;inverse=1f/Mathf.Max(.0001f,step.sqrMagnitude);
            }
        }
        static RoadArc[] Spline()
        {
            Vector2[] nodes={
                new Vector2(8.17f,2.91f),new Vector2(8.31f,4.51f),new Vector2(8.24f,6.42f),
                new Vector2(7.46f,8.37f),new Vector2(6.907f,10.482f),new Vector2(6.04f,12.456f),
                new Vector2(4.63f,14.012f),new Vector2(2.87f,14.869f),new Vector2(.52f,15.242f),
                new Vector2(-2.82f,15.73f),new Vector2(-6.78f,16.462f),new Vector2(-12.3f,17.17f)
            };
            var arcs=new RoadArc[(nodes.Length-3)*5];
            Vector2 previous=nodes[1];
            float s=12.098f;
            int index=0;
            for(int i=1;i<nodes.Length-2;i++)
            {
                var a=nodes[i-1];var b=nodes[i];var c=nodes[i+1];var d=nodes[i+2];
                for(int j=1;j<=5;j++)
                {
                    float t=j/5f;
                    var p=b+.5f*t*(c-a+t*(2*a-5*b+4*c-d+t*(3*b-3*c+d-a)));
                    var arc=new RoadArc(previous,p,s);
                    s+=arc.length;arcs[index++]=arc;previous=p;
                }
            }
            return arcs;
        }
        static readonly RoadArc[] spur=Spline();
        static float Spur(float x,float z,ref float distance,ref float along)
        {
            if(z<4.53f||z>21.65f||x< -11f||x>14.5f)return 0;
            float best=45f,s=0;
            Vector2 p=new Vector2(x,z);
            foreach(var seg in spur)
            {
                var delta=p-seg.origin;
                float r=Mathf.Clamp01(Vector2.Dot(delta,seg.step)*seg.inverse);
                float d=(delta-r*seg.step).sqrMagnitude;
                if(d<best){best=d;s=seg.along+r*seg.length;}
            }
            float offset=Mathf.Sqrt(best)*1.089f;
            float k=Mathf.SmoothStep(0,1,(z-4.53f)/3.1f);
            float gap=Mathf.Abs(distance-offset);
            float blend=Mathf.Clamp01(1-gap/3.12f);
            // Smooth the outer curb without flattening both axes down to zero.
            // A plateau at zero becomes a solid yellow triangle in the lane shader.
            float inner=Mathf.Min(distance,offset);
            float rounded=inner-.71f*blend*blend*Mathf.SmoothStep(0,1,inner/1.81f);
            float fork=blend*Mathf.SmoothStep(0,1,(z-5.31f)*.32f);
            along=Mathf.Lerp(along,s,k*Mathf.SmoothStep(0,1,.5f+(distance-offset)*1.12f));
            distance=Mathf.Lerp(distance,Mathf.Max(0,rounded),k);
            return fork;
        }
        internal sealed class Route
        {
            public Texture2D field;
            public bool[] shoulder;
        }
        public static Texture2D Bake(MapData map,out bool[] shoulder,bool retainPixels=false)
        {
            var ready=new Route();
            foreach(int percent in Paint(map,ready,retainPixels)){}
            shoulder=ready.shoulder;
            return ready.field;
        }
        // Paint the same raster in the same order in both paths. The routine
        // only creates its Unity texture after the final scan line.
        internal static System.Collections.Generic.IEnumerable<int> Paint(MapData map,Route ready,bool retainPixels=false)
        {
            const int density=4;
            int w=map.width*density,h=map.height*density;
            var paint=new Color32[w*h];
            float mid=map.width*.5f-.5f;
            for(int p=0;p<map.capacity;p++)
            {
                float px=map.spawnX[p],pz=map.spawnZ[p];
                int quarter=p*4/map.capacity;
                if(map.capacity==2)quarter=p*2;
                if(map.capacity==8&&(p&1)==1)quarter=(p-1)/2;
                float reach=mid-map.spawnX[0];
                bool axial=px==mid||pz==mid;
                for(int j=0;j<h;j++)for(int i=0;i<w;i++)
                {
                    if(i==0&&(j&7)==0)yield return (p*h+j)*100/((map.capacity+1)*h);
                    int id=i+j*w;
                    float xx=(i+.5f)/density-.5f-px,zz=(j+.5f)/density-.5f-pz;
                    float x=quarter==0?xx:quarter==1?zz:quarter==2?-xx:-zz;
                    float z=quarter==0?zz:quarter==1?-xx:quarter==2?-zz:xx;
                    if(z< -11||z>reach+7||x< -11||x>reach+10)continue;
                    float ground=Mathf.Max(Mathf.Max(Mathf.Abs(x)-9.85f,Mathf.Abs(z)-8.96f),(Mathf.Abs(x)+Mathf.Abs(z)-16f)*.71f);
                    Color32 old=paint[id];
                    old.b=Math.Max(old.b,Encode(.56f-ground*.27f));
                    float cross,along;
                    if(x<2.2f&&z<1.15f)
                    {
                        cross=-z-4.3f;
                        along=x-2.2f;
                    }
                    else if(z<1.15f)
                    {
                        float qx=x-2.2f,qz=1.15f-z;
                        cross=Mathf.Sqrt(qx*qx+qz*qz)-5.45f;
                        along=5.45f*Mathf.Atan2(qx,qz);
                    }
                    else
                    {
                        float t=Mathf.Clamp01((z-1.15f)/(reach-1.15f));
                        float eased=t*t*(2f-t);
                        float slope=(4*t-3*t*t)*((axial?0:reach)-7.65f)/(reach-1.15f);
                        float beyond=Mathf.Max(0,z-reach);
                        float axis=7.65f+eased*((axial?0:reach)-7.65f)+slope*beyond;
                        cross=(x-axis)/Mathf.Sqrt(1+slope*slope);
                        along=z+7.41f+(axial?0:t*eased*(reach-7.65f)*.42f);
                    }
                    float distance=Mathf.Abs(cross);
                    float fork=map.id==0?Spur(x,z,ref distance,ref along):0;
                    if(distance<5 && (old.a==0||distance<Mathf.Abs(old.r/25.5f-5)))
                    {
                        old.r=Encode(.5f+distance*.1f);
                        old.g=Encode(.5f+.5f*Mathf.Cos(along*1.994f));
                        old.a=Encode(1f-fork*.51f);
                    }
                    paint[id]=old;
                }
            }
            for(int j=0;j<h;j++)for(int i=0;i<w;i++)
            {
                if(i==0&&(j&15)==0)yield return (map.capacity*h+j)*100/((map.capacity+1)*h);
                int id=i+w*j;
                var v=paint[id];
                // Filtering must approach the outside edge of the road. A
                // transparent black texel would interpolate over the centre line.
                if(v.a==0)v.r=255;
                float x=(i+.5f)/density-.5f-mid,z=(j+.5f)/density-.5f-mid;
                if(Mathf.Abs(x)<=12.4f&&Mathf.Abs(z)<=12.4f)
                {
                    float d=Mathf.Sqrt(x*x+z*z);
                    if(map.id<=1)
                    {
                        // Continue the common tangent through the median. The
                        // two service roads approach from opposite corners.
                        float m=(mid-18.65f)/(mid-12.15f);
                        float reach=Mathf.Abs(x-z*m)/Mathf.Sqrt(1+m*m);
                        float align=Mathf.SmoothStep(1,0,Mathf.InverseLerp(2.1f,8.4f,d));
                        float at=Mathf.Lerp(Mathf.Max(0,(v.r/255f-.5f)*10),reach,align);
                        v.r=Encode(.5f+.1f*at);
                        if(reach<4.92f&&d<6.91f)v.a=255;
                        if(d<5.3f)v.g=Encode(.5f+.5f*Mathf.Cos((z+x*m)*1.994f));
                    }
                    else if(map.id!=2&&d<11.6f)
                    {
                        // A circular apron joins the converging lanes without
                        // covering any bridge or changing the pathfinding grid.
                        float circle=Mathf.Abs(d-5.9f);
                        float road=Mathf.Max(0,(v.r/255f-.5f)*10);
                        float ramp=Mathf.Max(road,6.71f-d);
                        float merge=Mathf.Min(circle,ramp);
                        v.r=Encode(.5f+.1f*merge);
                        v.a=Encode(Mathf.Lerp(.523f,1,Mathf.Clamp01(Mathf.Abs(circle-ramp)*.49f)));
                        if(circle<=ramp)v.g=Encode(.5f+.5f*Mathf.Cos(18*Mathf.Atan2(z,x)));
                        v.b=Math.Max(v.b,Encode(Mathf.Clamp01((7.74f-d)*.45f)));
                    }
                }
                paint[id]=v;
            }
            var shoulder=new bool[map.width*map.height];
            for(int z=0;z<map.height;z++)
            for(int x=0;x<map.width;x++)
            {
                var sample=paint[(z*density+density/2)*w+x*density+density/2];
                shoulder[z*map.width+x]=(sample.a==0||sample.r>219)&&sample.b<181;
            }
            ready.shoulder=shoulder;
            var field=new Texture2D(w,h,TextureFormat.RGBA32,false,true)
                {name="码头服务道与场坪",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            ready.field=field;
            field.SetPixels32(paint);field.Apply(false,!retainPixels);
        }
        static byte Encode(float value)=>(byte)Mathf.Clamp((int)(value*255+.5f),0,255);
    }
}
