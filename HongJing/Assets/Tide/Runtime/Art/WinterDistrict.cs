using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Tide.Sim;
using Object=UnityEngine.Object;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    internal sealed partial class Island
    {
        WinterDistrict winter;
        internal int Houses=>winter?.Lots??0;
        internal int StreetObjects=>winter?.Placed??0;

        IEnumerable<int> SnowHarbor()
        {
            int w=map.width;
            var mask=winterChart=new Color32[w*w];
            occupiedYards=new byte[w*w];
            coast=new Texture2D(w,w,TextureFormat.RGBA32,false,true){name="雪汀港岸和积雪",wrapMode=TextureWrapMode.Clamp};
            route=new Texture2D(1,1,TextureFormat.R8,false,true){name="冬季道路解析绘制"};
            route.SetPixel(0,0,Color.black);route.Apply(false,true);
            for(int z=0;z<w;z++)
            {
                for(int x=0;x<w;x++)
                {
                    TerrainKind k=map.cells[x+w*z];
                    int count=0;
                    for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)
                        if(map.Inside(x+dx,z+dz)&&map.cells[x+dx+(z+dz)*w]==TerrainKind.Cliff)count++;
                    byte occ=(byte)(k==TerrainKind.Cliff?0:Mathf.Clamp(255-count*21,80,255));
                    mask[x+z*w]=new Color32(k==TerrainKind.Water?(byte)255:(byte)0,
                        (byte)Math.Min(255,count*54),0,occ);
                }
                if((z&7)==7)yield return 4+z/5;
            }
            coast.SetPixels32(mask);
            coast.Apply(false,false);
            winter=new WinterDistrict(output);
            foreach(int p in winter.Build(map))yield return 18+p*78/100;
        }
    }

    // A single tree or house is never a GameObject. Mesh assets remain shared
    // between loads. Visibility buffers are allocated once per mesh and per map.
    internal sealed partial class WinterDistrict:IDisposable
    {
        readonly Camera camera;
        readonly Material siding,grass;
        readonly Dictionary<string,Kit> lookup=new Dictionary<string,Kit>();
        readonly List<Kit> groups=new List<Kit>(20);
        readonly List<Mesh> fittings=new List<Mesh>(4);
        public int Lots{get;private set;}
        public int Placed{get;private set;}
        Light sun;
        Quaternion oldRotation;
        Color oldColor;
        float oldIntensity,oldShade;
        bool active;
        const float Unit=1f/6f;
        int parcel;
        struct Placement
        {
            internal Matrix4x4 matrix;
            internal Bounds box;
            internal int plot,parcel;
        }
        sealed class Kit
        {
            internal RenderParams rp;
            internal Mesh high,low;
            internal int[] supports;
            internal bool omitFar;
            internal ShadowCastingMode cast;
            internal List<Placement> items=new List<Placement>();
            readonly Matrix4x4[] batch=new Matrix4x4[384];
            public int Submit(Plane[] frustum,int quality,byte[] mask,Color32[] parcels)
            {
                int n=0,dc=0;
                if(quality!=0&&omitFar)return 0;
                if(supports!=null&&parcels!=null)
                    foreach(int anchor in supports)if(parcels[anchor].a==0)return 0;
                rp.shadowCastingMode=quality==0?cast:ShadowCastingMode.Off;
                Mesh m=quality==0?high:low;
                foreach(var item in items)
                {
                    if(!GeometryUtility.TestPlanesAABB(frustum,item.box))continue;
                    if(item.plot>0&&mask[item.plot-1]!=0)continue;
                    if(item.parcel>0&&parcels!=null&&parcels[item.parcel].a==0)continue;
                    batch[n++]=item.matrix;
                    if(n==batch.Length){dc+=Draw(n,m);n=0;}
                }
                if(n>0)dc+=Draw(n,m);
                return dc;
            }
            int Draw(int n,Mesh m)
            {
                if(SystemInfo.supportsInstancing)
                {
                    Graphics.RenderMeshInstanced(rp,m,0,batch,n);
                    return 1;
                }
                for(int i=0;i<n;i++)Graphics.RenderMesh(rp,m,0,batch[i]);
                return n;
            }
        }
        public WinterDistrict(Camera cam)
        {
            camera=cam;
            siding=new Material(Resources.Load<Shader>("Tide/FrostSurface"))
                {name="雪汀镇 / 货栈和住区",enableInstancing=SystemInfo.supportsInstancing};
            grass=new Material(siding){name="雪汀镇 / 芦芽和松枝"};
            grass.SetFloat("_Cull",0);
        }
        public void Activate()
        {
            if(active)return;
            active=true;
            sun=RenderSettings.sun;
            if(!sun)
            {
                foreach(var lamp in Object.FindObjectsByType<Light>())
                    if(lamp.type==LightType.Directional&&lamp.isActiveAndEnabled){sun=lamp;break;}
            }
            if(sun)
            {
                oldRotation=sun.transform.rotation;
                oldColor=sun.color;oldIntensity=sun.intensity;oldShade=sun.shadowStrength;
                sun.transform.rotation=frontier?Quaternion.Euler(38,-55,0):Quaternion.Euler(29,-64,0);
                sun.color=new Color(1f,.917f,.822f);sun.intensity=1.48f;sun.shadowStrength=.975f;
            }
        }
        Kit Group(string key,bool direct=false,Mesh custom=null)
        {
            if(lookup.TryGetValue(key,out Kit m))return m;
            bool foliage=key=="Reeds"||key=="Fir"||key.StartsWith("Deadwood",StringComparison.Ordinal);
            Mesh detailed=custom?custom:Resources.Load<Mesh>("Tide/Frost/"+key);
            if(!detailed)throw new InvalidOperationException("缺少冬港模型 "+key);
            Mesh proxy=direct||custom?detailed:Resources.Load<Mesh>("Tide/Frost/"+key+"_L");
            if(!proxy)throw new InvalidOperationException("缺少冬港远景 "+key);
            m=new Kit
            {
                high=detailed,low=proxy,omitFar=key.StartsWith("Deadwood",StringComparison.Ordinal)||custom!=null,
                cast=key=="Reeds"||key.StartsWith("SlabIce",StringComparison.Ordinal)?ShadowCastingMode.Off:ShadowCastingMode.On,
                rp=new RenderParams(foliage?grass:siding){camera=camera,receiveShadows=true,
                    shadowCastingMode=key=="Reeds"?ShadowCastingMode.Off:ShadowCastingMode.On,
                    lightProbeUsage=LightProbeUsage.Off,reflectionProbeUsage=ReflectionProbeUsage.Off}
            };
            groups.Add(m);lookup[key]=m;return m;
        }
        void Place(string key,float x,float z,float yaw=0,float scale=1,bool direct=false,float y=0,Mesh custom=null,int plot=0)
        {
            var k=Group(key,direct,custom);
            var m=Matrix4x4.TRS(new V(x,y,z),Quaternion.Euler(0,yaw,0),V.one*scale);
            var b=k.high.bounds;
            b.Encapsulate(k.low.bounds);
            var e=b.extents;
            float w=Mathf.Sqrt(e.x*e.x+e.z*e.z)*scale;
            k.items.Add(new Placement{matrix=m,plot=plot,parcel=parcel,box=new Bounds(m.MultiplyPoint3x4(b.center),
                new V(w*2+.14f,2*e.y*scale+.16f,w*2+.14f))});
            Placed++;
        }
        public IEnumerable<int> Build(MapData map)
        {
            var g=new System.Random(19851207);
            float Rand(float a,float b)=>Mathf.Lerp(a,b,(float)g.NextDouble());
            string[] trees={"Poplar","Fir","Aspen","Fir"};
            for(int id=0;id<SnowTown.Count;id++)
            {
                SnowTown.Lot l=SnowTown.At(id);
                parcel=l.z*map.width+l.x;
                float x=l.x+(l.w-1)*.5f,z=l.z+(l.d-1)*.5f;
                float angle=(l.d>l.w?90:0)+(l.reversed?180:0);
                int facing=l.reversed?-1:1;
                bool home=false;
                switch(l.site)
                {
                    case SnowTown.Site.Cottage:
                        Place((id%5) switch {0=>"Customs",1=>"Fisher",2=>"Saffron",3=>"Customs",_=>"Fisher"},x,z,angle);
                        home=true;break;
                    case SnowTown.Site.Workshop:
                        Place("Joinery",x,z,angle,Mathf.Max(l.w,l.d)>3?1.14f:1f);
                        home=true;break;
                    case SnowTown.Site.Depot:
                        Place("DryDock",x,z,angle,l.d<3?.742f:1);
                        home=true;break;
                    case SnowTown.Site.Watch:
                        Place("Ward",x,z,angle);home=true;break;
                    case SnowTown.Site.Boat:
                        for(int i=-1;i<=1;i++)
                        {
                            int style=(id+2*i+4)%4;
                            string crate=style==3?"Cargo":"Freight"+style;
                            float cx=x+.148f*i+(id%2==0?.094f:-.125f),cz=z+.759f*i;
                            Place(crate,cx,cz,angle+90+Rand(-3,3),1,style==3);
                            if(i==(id%2==0?-1:1))Place("Freight"+(id%3),cx,cz,angle+90,1,false,.423f);
                        }
                        Place("Mast",x+.817f*facing,z,angle,1,true);break;
                    case SnowTown.Site.Wall:
                        if(Wreck(id,l,x,z,angle))break;
                        for(int i=0;i<Mathf.Max(l.w,l.d);i++)
                            Place("Wall",l.x+(l.w>1?i:0),l.z+(l.d>1?i:0),angle,1,true);
                        Place("Seat",x+(l.d>l.w?.32f:0),z-(l.d>l.w?0:.32f),angle,1,true);
                        break;
                    case SnowTown.Site.Grove:
                        Place(Thicket[id%2],x,z,id*137.51f,.951f);
                        for(int ix=0;ix<l.w;ix++)for(int iz=0;iz<l.d;iz++)
                            Place(trees[g.Next(trees.Length)],l.x+ix+Rand(-.194f,.194f),l.z+iz+Rand(-.24f,.24f),
                                Rand(-180,180),Rand(.591f,1.19f));
                        break;
                }
                if(home)
                {
                    Lots++;
                    Garden(id,l,x,z,angle);
                    if(id%4!=2)
                        Place(id%3==0?"Fir":"Aspen",x+(l.w*.5f-.098f)*facing,z+(l.d*.5f-.174f)*facing,
                            Rand(0,360),Rand(.572f,.926f));
                    if(id%3==0)Place("Seat",x-(l.w*.5f-.104f)*facing,z,90+angle,1,true);
                }
                for(int j=0;j<l.w+l.d;j++)
                {
                    float px=j<l.w?l.x+j:x+Rand(.454f,.523f)*l.w*facing;
                    float pz=j<l.w?z-l.d*.493f*facing:l.z+j-l.w;
                    Place("Reeds",px+Rand(-.13f,.13f),pz+Rand(-.109f,.109f),Rand(0,360),Rand(.613f,1.382f));
                }
                if((id&1)==0)yield return 74*(id+1)/SnowTown.Count;
            }
            parcel=0;
            // Utility poles stand inside occupied parcels. The catenaries
            // run over streets and are high enough to clear the vehicles.
            foreach(int line in new[]{0,1})
            {
                V At(float x,float z)=>line==0?new V(x,0,z):new V(64-x,0,64-z);
                var taps=new[]{At(11.38f,22.04f),At(11.42f,27.18f),At(19.07f,27.11f),At(22.13f,27.81f),
                    At(28.11f,28.09f),At(34f,27.99f),At(39.12f,29),At(44.91f,28.24f),At(50.26f,28.22f)};
                Hull circuit=new Hull();
                var anchors=new int[taps.Length];
                for(int j=0;j<taps.Length;j++)
                {
                    var p=taps[j];
                    parcel=anchors[j]=Mathf.RoundToInt(p.z)*map.width+Mathf.RoundToInt(p.x);
                    Place("Mast",p.x,p.z,line*180,1,true);
                    if(j>0){Wires(circuit,taps[j-1],p);UtilitySpans++;}
                }
                parcel=0;
                string label="馈线"+line;
                Mesh mesh=circuit.Finish(label);
                fittings.Add(mesh);Place(label,0,0,0,1,true,0,mesh);
                lookup[label].supports=anchors;
                yield return 76+8*line;
            }
            foreach(int progress in Tidelands(map))yield return progress;
            for(int j=0;j<157;j++)
            {
                float x=Rand(4,60),z=Rand(3,60);
                if(Mathf.Abs(x-Mathf.Round(x/16)*16)<1.6f||Mathf.Abs(z-Mathf.Round(z/16)*16)<1.6f)continue;
                if(Mathf.Min(z,64-z)<9||Mathf.Min(x,64-x)<8||(x>18&&x<46&&z>18&&z<46))
                    Place("Reeds",x,z,Rand(0,360),Rand(.49f,1.181f));
            }
            yield return 100;
        }

        static void Wires(Hull h,V a,V b)
        {
            // Two dark wires. Geometry sits close to the true parabolic
            // catenary at this short span. No physics objects are created.
            for(int i=-1;i<=1;i+=2)
            {
                V f=new V(0,.992f,i*.097f),prev=a+f;
                for(int s=1;s<=9;s++)
                {
                    float t=s/9f;
                    V p=V.LerpUnclamped(a,b,t)+f-V.up*(.75f*t*(1-t));
                    V u=V.up*.0041f,v=V.Cross((p-prev).normalized,V.up)*.0031f;
                    Color c=new Color32(45,51,54,6);
                    h.Face(prev-u,prev+u,p+u,p-u,c);
                    h.Face(prev+u,prev-u,p-u,p+u,c);
                    h.Face(prev-v,prev+v,p+v,p-v,c);
                    h.Face(prev+v,prev-v,p-v,p+v,c);
                    prev=p;
                }
            }
        }
        public int Draw(Plane[] planes,bool low,Color32[] parcels=null)
        {
            int calls=0;
            int level=low||camera.orthographicSize>10.8f?1:0;
            foreach(var g in groups)calls+=g.Submit(planes,level,clearance,parcels);
            return calls;
        }
        public void Dispose()
        {
            if(active&&sun)
            {
                sun.transform.rotation=oldRotation;
                sun.color=oldColor;sun.intensity=oldIntensity;sun.shadowStrength=oldShade;
            }
            active=false;
            foreach(var m in fittings)Object.Destroy(m);
            fittings.Clear();lookup.Clear();groups.Clear();
            Object.Destroy(siding);Object.Destroy(grass);
        }
    }
}
