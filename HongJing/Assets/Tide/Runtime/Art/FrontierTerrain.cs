using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Tide.Sim;
using UnityEngine;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    internal sealed partial class Island
    {
        // The grid has no water. Leave the legacy coast packet format and the
        // six shoreline map assets unchanged, including their old replay hashes.
        IEnumerable<int> FrontierGround()
        {
            int w=map.width;
            var data=Resources.Load<TextAsset>("Tide/FrontierStreets");
            if(!data)throw new InvalidOperationException("缺少北境走廊路网");
            using(var raw=new MemoryStream(data.bytes,false))
            using(var header=new BinaryReader(raw))
            {
                if(header.ReadUInt32()!=0x31545246||header.ReadInt32()!=w||header.ReadInt32()!=8||
                    header.ReadInt32()!=w*w*256)throw new InvalidDataException("北境路网尺寸不符");
                var field=new byte[w*w*256];
                int next=0;
                using(var stream=new GZipStream(raw,CompressionMode.Decompress))
                {
                    while(next<field.Length)
                    {
                        int n=stream.Read(field,next,Math.Min(262144,field.Length-next));
                        if(n==0)throw new InvalidDataException("路网不完整");
                        next+=n;
                        yield return 4+next*17/field.Length;
                    }
                    if(stream.ReadByte()!=-1)throw new InvalidDataException("路网尾部异常");
                }
                route=new Texture2D(w*8,w*8,TextureFormat.RGBA32,false,true)
                    {name="北境交通线",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                route.LoadRawTextureData(field);
                route.Apply(false,true);
            }
            yield return 22;
            var mask=winterChart=new Color32[w*w];
            occupiedYards=new byte[w*w];
            coast=new Texture2D(w,w,TextureFormat.RGBA32,false,true){name="北境街区和掩体",wrapMode=TextureWrapMode.Clamp};
            bool Rock(int x,int z)=>map.Inside(x,z)&&map.cells[z*w+x]==TerrainKind.Cliff;
            for(int z=0;z<w;z++)
            {
                for(int x=0;x<w;x++)
                {
                    int count=0;
                    for(int v=z-1;v<=z+1;v++)
                    for(int u=x-1;u<=x+1;u++)
                        if(Rock(u,v))count++;
                    mask[x+z*w]=new Color32(Frontier.Industrial(x,z)?(byte)255:(byte)0,
                        0,0,(byte)Math.Max(64,255-27*count));
                }
                if(z%8==7)yield return 23+z*11/w;
            }
            coast.SetPixels32(mask);
            coast.Apply(false,false);
            winter=new WinterDistrict(output);
            var g=new System.Random(721776);
            float R(float a,float b)=>Mathf.Lerp(a,b,(float)g.NextDouble());
            // Contiguous rock strips are uploaded once. Only the cut facing
            // playable ground gets a second layer of rubble and tall scrub.
            const int pitch=14;
            var strip=new Hull(true){Far=true,Parcel=true};
            for(int v=0;v<w;v+=pitch)
            for(int u=0;u<w;u+=pitch)
            {
                bool any=false;
                for(int z=v;z<Math.Min(w,v+pitch);z++)
                for(int x=u;x<Math.Min(w,u+pitch);x++)
                {
                    if(!Rock(x,z))continue;
                    any=true;
                    bool west=!Rock(x-1,z),east=!Rock(x+1,z),south=!Rock(x,z-1),north=!Rock(x,z+1);
                    bool edge=west||east||south||north;
                    // Keep the inner joins wide. Exposed lips include diagonal
                    // approach cells and the lean of the upper rock course.
                    bool clipWest=west||!south&&!Rock(x-1,z-1)||!north&&!Rock(x-1,z+1);
                    bool clipEast=east||!south&&!Rock(x+1,z-1)||!north&&!Rock(x+1,z+1);
                    bool cut=edge||clipWest||clipEast;
                    float h=(cut?.137f:.497f)+Mathf.Clamp01(Mathf.PerlinNoise(x*.148f,z*.149f))*(cut?.631f:1.126f);
                    float l=clipWest?.475f:.695f,r=clipEast?.475f:.695f;
                    float b=south?.475f:.678f,t=north?.475f:.678f;
                    strip.Center=new V(x,0,z);
                    strip.Crag((r-l)*.5f,-.064f,(t-b)*.5f,cut?(l+r)*.5f:1.119f,h,cut?(b+t)*.5f:1.062f,
                        -.168f,R(0,7),C(g.Next(2)==0?0x716f62u:0x646058u,.732f),6);
                    if(edge)winter.Cutting(g,x,z,g.Next(4)==0);
                    else if(g.Next(12)==0)
                        strip.Crag(cut?0:.194f,-.056f,-.098f,cut?.465f:.527f,h*.678f,.584f,-.18f,R(0,8),C(0x8d8572,.833f),6);
                    if(g.Next(edge?3:7)==0)winter.Pine(g,x,z,h*.521f);
                }
                if(any)
                {
                    var ledge=strip.Finish("北境山脊 "+u+"-"+v);
                    ledge.UploadMeshData(true);
                    relief.Add(ledge);
                    strip.ReuseStrip();
                }
                yield return 34+(v*w+u*pitch)*34/(w*w);
            }
            // Only old replays have non-solid roadside accessories.
            if(!map.SolidStreets)for(int side=0;side<4;side++)
            {
                void Post(float x,float z,float yaw)
                {
                    var rot=Quaternion.Euler(0,90*side,0);
                    var p=new V(88,0,88)+rot*new V(x-88,0,z-88);
                    winter.IndexPost(p.x,p.z);
                    lanterns.Add(Matrix4x4.TRS(p,rot*Quaternion.Euler(0,yaw,0),V.one*.839f));
                }
                Post(70.95f,75.15f,-90);Post(76.25f,77.94f,0);Post(77.94f,82.37f,90);
                Post(86.42f,74.31f,90);Post(89.58f,81.74f,-90);
                Post(53.79f,37.40f,0);Post(58.37f,40.60f,180);
                Post(80.41f,31.60f,180);Post(93.12f,28.43f,0);
                Post(31.43f,33.76f,135);Post(39.57f,37.24f,-45);Post(43.62f,45.96f,135);
                Post(86.46f,11.91f,90);Post(89.57f,26.35f,-90);
            }
            foreach(int p in winter.FrontierDetails(map,g))yield return p;
        }
    }

    internal sealed partial class WinterDistrict
    {
        // Only the local seat's visible poses participate. Static props are
        // indexed once by their actual roots, including the offset from the plot.
        enum Cover : byte { Grass,Shrub,Tree,Fixture,Post }
        struct Footing
        {
            public int next;
            public float x,z,radius;
            public Cover kind;
            public bool garden;
        }
        struct TracePoint
        {
            public int id;
            public float x,z;
        }
        readonly List<Footing> footings=new List<Footing>();
        int[] buckets;
        readonly Dictionary<int,int> housePlots=new Dictionary<int,int>();
        readonly HashSet<int> liveLots=new HashSet<int>(),goneLots=new HashSet<int>();
        byte[] clearance;
        bool frontier;
        int postStart=-1,traceCount,traceTick=-1,traceSeat=-1;
        TracePoint[] previous=Array.Empty<TracePoint>(),current=Array.Empty<TracePoint>();
        static int NearIndex(float at)=>Mathf.Clamp(Mathf.RoundToInt(at),0,Frontier.Side-1);
        int MarkRoot(float x,float z,float radius,Cover kind,bool garden=false)
        {
            const int w=Frontier.Side;
            buckets??=new int[w*w];
            int cell=NearIndex(z)*w+NearIndex(x);
            footings.Add(new Footing{x=x,z=z,radius=radius,kind=kind,garden=garden,next=buckets[cell]});
            return buckets[cell]=footings.Count;
        }
        internal void IndexPost(float x,float z)
        {
            if(postStart<0)postStart=footings.Count;
            MarkRoot(x,z,.223f,Cover.Post);
        }
        internal bool PostVisible(int index)=>clearance[postStart+index]==0;

        void StreetFixture(string key,float x,float z,float yaw,float y)
        {
            // Keep the furniture on its own pavement. Once a block is
            // destroyed the same location is reachable by traffic again.
            float metres=key switch {
                "ValeSign"=>1.38f,"ValeUtility"=>1.62f,"ValeBench"=>1.55f,_=>1.69f};
            int plot=MarkRoot(x,z,metres/6,Cover.Fixture,true);
            Place(key,x,z,yaw,1,false,y,null,plot);
        }

        void Plant(string key,float x,float z,float yaw,float scale,float y=0,bool garden=false)
        {
            // Max horizontal distance of any vertex in either LOD, metres.
            float metres=key switch {
                "ValeOak"=>5.15f,"ValeMaple"=>4.55f,"ValePoplar"=>3.56f,
                "ValeHedge"=>2.76f,"ValeSedge"=>1.94f,_=>1.48f};
            Cover kind=key=="ValeHedge"?Cover.Shrub:metres>3?Cover.Tree:Cover.Grass;
            int plot=MarkRoot(x,z,metres*scale/6,kind,garden);
            Place(key,x,z,yaw,scale,false,y,null,plot);
        }

        void ClearPassage(float ax,float az,float bx,float bz,float radius,bool lot,bool home)
        {
            // All trees have radius <1.1 cells. The larger forward range
            // also covers the projection of a post in the fixed view.
            int x0=NearIndex(Mathf.Min(ax,bx)-Mathf.Max(radius+1.12f,1.7f));
            int x1=NearIndex(Mathf.Max(ax,bx)+Mathf.Max(radius+1.12f,3.1f));
            int z0=NearIndex(Mathf.Min(az,bz)-Mathf.Max(radius+1.12f,3.75f));
            int z1=NearIndex(Mathf.Max(az,bz)+Mathf.Max(radius+1.12f,1.7f));
            float vx=bx-ax,vz=bz-az,d2=vx*vx+vz*vz;
            float inv=d2>1e-7f?1/d2:0;
            for(int z=z0;z<=z1;z++)
            for(int x=x0;x<=x1;x++)
            for(int refId=buckets[z*Frontier.Side+x];refId!=0;)
            {
                int id=refId-1;
                var item=footings[id];
                refId=item.next;
                if(clearance[id]!=0||home&&item.garden||!lot&&item.kind==Cover.Grass)continue;
                float dx=ax-item.x,dz=az-item.z;
                bool hide;
                if(lot)
                {
                    // A tree well past a square corner can safely stay.
                    dx=Mathf.Max(0,Mathf.Abs(dx)-radius);
                    dz=Mathf.Max(0,Mathf.Abs(dz)-radius);
                    hide=dx*dx+dz*dz<=item.radius*item.radius;
                }
                else
                {
                    float u=Mathf.Clamp01(-(vx*dx+vz*dz)*inv);
                    dx+=vx*u;dz+=vz*u;
                    float span=radius+item.radius;
                    hide=dx*dx+dz*dz<=span*span;
                    if(!hide&&(item.kind==Cover.Tree||item.kind==Cover.Post))
                    {
                        float along=-.544639f*dx+.838671f*dz;
                        float across=Mathf.Abs(.838671f*dx+.544639f*dz);
                        hide=item.kind==Cover.Post ? along> -1.13f&&along<3.61f&&across<1.22f
                                                    : along>0&&along<2.57f&&across<item.radius+.29f;
                    }
                }
                if(hide)clearance[id]=1;
            }
        }
        internal void ResetSightlines()
        {
            traceCount=0;traceTick=traceSeat=-1;
        }
        internal bool OpenSightlines(Snapshot state)
        {
            if(clearance==null||traceTick==state.tick&&traceSeat==state.seat)return false;
            if(state.seat!=traceSeat||state.tick<traceTick)traceCount=0;
            Array.Clear(clearance,0,clearance.Length);
            if(state.UsesManeuvers)
            {
                // Rigid posts and trunks remain visible next to vehicles. Only
                // soft grass can be paved over. Fixtures on a house lot leave
                // with the building once its demolition has been observed.
                liveLots.Clear();
                if(traceSeat!=state.seat||traceTick>state.tick)goneLots.Clear();
                foreach(var e in state.Renderable())
                {
                    if(e.kind==Kind.House)liveLots.Add(NearIndex(e.z)*Frontier.Side+NearIndex(e.x));
                    if(e.kind==Kind.House || e.kind==Kind.Ore || Catalog.Get(e.kind).building)
                        ClearPassage(e.x,e.z,e.x,e.z,Catalog.Get(e.kind).size*.5f,true,e.kind==Kind.House);
                }
                for(int i=0;i<footings.Count;i++)
                {
                    var f=footings[i];
                    if(f.garden && housePlots.TryGetValue(i,out int cell))
                    {
                        if(state.fog[cell]==2 && !liveLots.Contains(cell))goneLots.Add(cell);
                        if(goneLots.Contains(cell))clearance[i]=1;
                    }
                    else if(f.kind==Cover.Tree || f.kind==Cover.Post)clearance[i]=0;
                }
                traceTick=state.tick; traceSeat=state.seat;
                return true;
            }
            if(current.Length<state.EntityCount)
                Array.Resize(ref current,Math.Max(state.EntityCount,Math.Max(128,current.Length*2)));
            int old=0,count=0;
            foreach(var e in state.Renderable())
            {
                var d=Catalog.Get(e.kind);
                if(d.air)continue;
                if(d.building||e.kind==Kind.Ore)
                {
                    ClearPassage(e.x,e.z,e.x,e.z,d.size*.5f,true,e.kind==Kind.House);
                    continue;
                }
                // Snapshots are sorted by entity id. Forget hidden or transported
                // units immediately, and never bridge a teleport or a replay seek.
                float ax=e.x,az=e.z;
                while(old<traceCount&&previous[old].id<e.id)old++;
                if(old<traceCount&&previous[old].id==e.id)
                {
                    var q=previous[old++];
                    float dx=q.x-e.x,dz=q.z-e.z;
                    if(dx*dx+dz*dz<=12f){ax=q.x;az=q.z;}
                }
                current[count++]=new TracePoint{id=e.id,x=e.x,z=e.z};
                ClearPassage(ax,az,e.x,e.z,CombinedArms.Infantry(e.kind)?.536f:1.042f,false,false);
            }
            var swap=previous;previous=current;current=swap;
            traceCount=count;traceSeat=state.seat;traceTick=state.tick;
            return true;
        }
        internal void Pine(System.Random rng,int x,int z,float y)
        {
            int k=rng.Next(8);
            string tree=k<=3?"ValeOak":k<=6?"ValePoplar":"ValeMaple";
            int yaw=rng.Next(360);
            float scale=rng.Next(79,128)*.01f;
            // Keep the usual RNG sequence. Only trim crowns at high altitude,
            // using the highest tip from either LOD of each species.
            float apex=k<=3?1.513f:k<=6?1.984f:1.343f;
            parcel=z*Frontier.Side+x;
            Plant(tree,x,z,yaw,Mathf.Min(scale,(2.685f-y)/apex),y);
            parcel=0;
        }
        internal void Cutting(System.Random rng,int x,int z,bool secondary)
        {
            int angle=rng.Next(360);
            // Both rubble and scrub stay within the blocked half-cell even
            // at the broadest yaw. Keep the random stream stable for old maps.
            float scale=.93f+rng.Next(12)*.01f;
            parcel=z*Frontier.Side+x;
            Place(secondary?"ValeScree":"ValeCrag",x,z,angle,Mathf.Min(scale,secondary?.934f:1.013f));
            if(rng.Next(3)==0)
                Plant("ValeHedge",x-.38f,z-.35f,angle,.93f);
            parcel=0;
        }
        internal IEnumerable<int> FrontierDetails(MapData map,System.Random g)
        {
            frontier=true;
            if(map.SolidStreets)foreach(var site in map.StreetSites)
            {
                if(!site.tree)continue;
                string tree=(site.x+site.z)%3==0?"ValeMaple":(site.x+site.z)%3==1?"ValePoplar":"ValeOak";
                // Each trunk stands at the centre of its blocked cell.
                parcel=site.z*map.width+site.x;
                Place(tree,site.x,site.z,site.yaw,.72f+(site.yaw%5)*.042f);
                parcel=0;
            }
            var reserved=new bool[map.width*map.height];
            foreach(int center in Frontier.HouseCells)
                for(int v=-1;v<=1;v++)for(int u=-1;u<=1;u++)
                    reserved[center+v*map.width+u]=true;
            float R(float a,float b)=>Mathf.Lerp(a,b,(float)g.NextDouble());
            for(int z=0;z<map.height;z++)
            {
                for(int x=0;x<map.width;x++)
                {
                    int cell=z*map.width+x;
                    if(reserved[cell]||!map.Walkable(x,z)||Frontier.Road(x,z)||Frontier.Industrial(x,z))continue;
                    bool verge=Frontier.Road(x-1,z)||Frontier.Road(x+1,z)||Frontier.Road(x,z-1)||Frontier.Road(x,z+1);
                    bool rim=!map.Walkable(x-1,z)||!map.Walkable(x+1,z)||!map.Walkable(x,z-1)||!map.Walkable(x,z+1);
                    float thicket=Mathf.PerlinNoise(x*.1875f+.177f,z*.175f+11.923f);
                    bool grove=thicket>.603f;
                    if(g.Next(rim?2:verge?4:grove?5:27)!=0)continue;
                    float cx=x+R(-.17f,.17f),cz=z+R(-.17f,.17f);
                    float angle=R(0,360);
                    if(!map.SolidStreets&&g.Next(rim||grove?4:verge?7:12)==0)
                    {
                        var tree=g.Next(10) switch {0 or 1=>"ValeMaple",2 or 3 or 4=>"ValePoplar",_=>"ValeOak"};
                        Plant(tree,cx,cz,angle,R(.596f,.981f));
                        Plant("ValeHedge",cx+.163f,cz-.261f,angle,R(.617f,.913f));
                    }
                    else if(g.Next(3)==0)
                        Plant("ValeHedge",cx,cz,angle,R(.636f,1.157f));
                    for(int i=0;i<(rim||verge?2:1);i++)
                        Plant(rim||grove&&i==1?"ValeSedge":"ValeVerge",cx+R(-.33f,.33f),cz+R(-.33f,.33f),
                            R(0,360),R(.638f,rim?1.273f:1.116f));
                }
                if((z&7)==7)yield return 71+z*15/map.height;
            }
            foreach(int cell in Frontier.HouseCells)
            {
                int beginPlot=footings.Count;
                float x=cell%map.width,z=cell/map.width;
                int index=(cell*147)%19;
                int shape=FleetRenderer.BlockAt(x,z);
                // The pavement and these fittings share the same 3x3 lot.
                const float sill=.28f/6;
                StreetFixture(index%3==1?"ValeBench":"ValePlanter",x-5.26f/6,z-7.58f/6,0,sill);
                if(shape!=1)StreetFixture("ValeSign",x+5.16f/6,z-7.58f/6,0,sill);
                else StreetFixture("ValeSign",x+7.773f/6,z-4.64f/6,-90,sill);
                StreetFixture("ValeUtility",x-7.773f/6,z-3.71f/6,90,sill);
                bool maple=index%4==2;
                Plant(maple?"ValeMaple":"ValePoplar",x+1.308f,z+1.308f,R(0,360),
                    maple?R(.414f,.46f):R(.516f,.587f),sill,true);
                // The service crates occupy the north-west corner and the
                // rear extension on block C reaches 6.99 m along the slab.
                Plant("ValeHedge",x+.35f,z+1.273f,R(-7,7),R(.467f,.536f),sill,true);
                Plant("ValeVerge",x-.42f,z+1.301f,90,.431f,sill,true);
                Lots++;
                if(map.SolidStreets)for(int q=beginPlot;q<footings.Count;q++)housePlots[q]=cell;
                if(Lots%6==0)yield return 86+Lots/5;
            }
            clearance=new byte[footings.Count];
            yield return 96;
        }
    }
}
