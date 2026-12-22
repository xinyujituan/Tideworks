using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    internal sealed partial class Island
    {
        // Includes only the managed data arrays in the temporary strip
        // builders. Neither Unity mesh storage nor native driver memory.
        internal long ScratchBytes {get;private set;}
        internal long ScratchAllocated {get;private set;}
        internal int Expansions {get;private set;}

        // Raster order and the sequence of random samples are invariant. The
        // materialised geometry is sorted by the original (column,row) key.
        System.Collections.Generic.IEnumerable<int> Sculpt(ExchangeTrace.Load loading,bool readable)
        {
            int w=map.width,h=map.height;
            coast=new Texture2D(w,h,TextureFormat.RGBA32,false,true){name="海图",wrapMode=TextureWrapMode.Clamp};
            var colors=new Color32[w*h];
            const int cell=18;
            int columns=(w+cell-1)/cell,rows=(h+cell-1)/cell;
            var builders=new Hull[columns];
            var finished=new Mesh[columns*rows];
            Hull Chunk(int x,int z)
            {
                int index=x/cell;
                var b=builders[index]??(builders[index]=new Hull(true){Far=true});
                b.Center=new V(x,0,z);
                return b;
            }
            var random=new System.Random(map.id+510);
            var roads=new HarborRoute.Route();
            foreach(int percent in HarborRoute.Paint(map,roads,readable))yield return 3+percent*13/100;
            route=roads.field;
            bool[] shoulder=roads.shoulder;
            loading?.Mark("roads");
            float Noise()=> (float)random.NextDouble();
            bool Sea(int x,int z) => !map.Inside(x,z)|| map.cells[z*w+x]==TerrainKind.Water;
            for(int row=0;row<rows;row++)
            {
                int first=row*cell,end=Mathf.Min(h,first+cell);
                for(int z=first;z<end;z++)for(int x=0;x<w;x++)
                {
                    int i=z*w+x;
                    if((i&7)==0)yield return 16+(int)((row+.806f*(z-first+(float)x/w)/(end-first))*80/rows);
                    TerrainKind tile=map.cells[i];
                    bool bridge=tile==TerrainKind.Bridge,tide=tile==TerrainKind.Tide;
                    int border=0;
                    if(Sea(x-1,z)) border++;if(Sea(x+1,z)) border++;
                    if(Sea(x,z+1)) border++;if(Sea(x,z-1)) border++;
                    byte wave=(byte)(tile==TerrainKind.Water||tide?255:bridge?0:border>0?42:0);
                    // Share the fourth channel between land contact shadow and
                    // static shore distance. Only decorate open water, never the
                    // playable approach to a bridge or the tidal crossing.
                    byte shelf=(byte)(tile==TerrainKind.Cliff?10:border>0?165:255);
                    if(tile==TerrainKind.Water)
                    {
                        bool diagonal=!Sea(x-1,z-1)||!Sea(x+1,z-1)||!Sea(x-1,z+1)||!Sea(x+1,z+1);
                        bool second=!Sea(x-2,z)||!Sea(x+2,z)||!Sea(x,z-2)||!Sea(x,z+2);
                        shelf=(byte)(border<4?0:diagonal?90:second?173:255);
                    }
                    colors[i]=new Color32(wave,(byte)(tide?255:0),(byte)(bridge?255:0),shelf);
                    var decor=Chunk(x,z);
                    if(tile==TerrainKind.Cliff)
                    {
                        float cut=1;
                        if(map.id==0)
                        {
                            float a=Mathf.Min(x,w-1-x),b=Mathf.Min(z,h-1-z);
                            if((x<w/2)==(z<h/2))
                            {
                                float d=Mathf.Abs(a-12f)*.119f+Mathf.Abs(b-22.5f)*.196f;
                                cut=Mathf.SmoothStep(.334f,1,Mathf.InverseLerp(.21f,1.32f,d));
                            }
                        }
                        decor.Parcel=true;
                        HarborWorks.Bank(decor,Noise,cut);
                        decor.Parcel=false;
                    }
                    else if(bridge && border>0)
                    {
                        if(Sea(x,z-1)||Sea(x,z+1))
                        {
                            float dz=Sea(x,z-1)?-.4f:.4f;
                            decor.Pod(0,.01f,dz,1,.17f,.17f,x%5==0?Amber:Seam);
                        }
                        if(Sea(x-1,z)||Sea(x+1,z))
                        {
                            float dx=Sea(x-1,z)?-.4f:.4f;
                            decor.Pod(dx,.01f,0,.17f,.17f,1,z%5==0?Amber:Seam);
                        }
                    }
                    else if(tile==TerrainKind.Ground && border>0)
                    {
                        bool pier=false;
                        for(int j=0;j<map.spawnX.Length;j++)
                            if(Mathf.Abs(x-map.spawnX[j])<=9&&Mathf.Abs(z-map.spawnZ[j])<=9){pier=true;break;}
                        bool Hard(int i0)=>pier&&((i0%17>=5 && i0%17<=13) || (i0>5&&i0<14)||
                            map.id==0&&(i0>=13&&i0<19||i0>=46&&i0<=51));
                        if(Sea(x-1,z))HarborWorks.SeaWall(decor,90,z,Noise,Hard(z));
                        if(Sea(x+1,z))HarborWorks.SeaWall(decor,-90,z,Noise,Hard(z));
                        if(Sea(x,z-1))HarborWorks.SeaWall(decor,0,x,Noise,Hard(x));
                        if(Sea(x,z+1))HarborWorks.SeaWall(decor,180,x,Noise,Hard(x));
                        if(pier&&z%15==8&&Sea(x-1,z)&&Sea(x-1,z+1)&&Sea(x-1,z-1))
                        {
                            HarborWorks.QuayShed(decor,90);
                            if(x==2&&z+8<h)HarborWorks.Terminal(decor,90);
                        }
                        if(pier&&z%15==8&&Sea(x+1,z)&&Sea(x+1,z+1)&&Sea(x+1,z-1))
                        {
                            HarborWorks.QuayShed(decor,-90);
                            if(x==w-3&&z+8<h)HarborWorks.Terminal(decor,-90);
                        }
                    }
                    else if(tile==TerrainKind.Ground)
                    {
                        bool rim=false,cleared=false;
                        for(int j=0;j<map.spawnX.Length;j++)
                        {
                            int dx=x-map.spawnX[j],dz=z-map.spawnZ[j];
                            if(Mathf.Abs(dx)<8&&Mathf.Abs(dz)<8){cleared=true;continue;}
                            if(dx*dx+dz*dz<189)rim=true;
                        }
                        if(!cleared&&shoulder[i])
                        {
                            bool on(int u,int v)=>map.Inside(u,v)&&map.cells[u+v*w]==TerrainKind.Cliff;
                            bool foot=on(x-1,z)||on(x+1,z)||on(x,z+1)||on(x,z-1);
                            float n=Mathf.PerlinNoise(x*.39f+map.id*13.3f,z*.365f+81);
                            if(foot||rim&&n>.472f||n>.735f&&Noise()>.47f)
                            {
                                HarborWorks.Verge(decor,Noise,x*3+z,foot||n>.674f);
                                continue;
                            }
                        }
                        if(shoulder[i]&&Noise()<(rim?.123f:.048f))
                        {
                            float v=Noise()*.061f;
                            for(int j=0;j<6;j++)
                            {
                                float size=.025f+Noise()*.09f+v;
                                decor.Crag(Noise()*.91f-.46f,.002f,Noise()*.91f-.46f,size,size*.68f,size*.86f,-.21f,Noise()*9,C(0x8a776b,.84f),5);
                            }
                            if(rim&&Noise()>.25f)decor.Thicket(new V(.08f,.018f,.08f),.18f,.272f,14,C(Noise()<.6f?0xa86a2cu:0x87673au),x+z);
                        }
                    }
                }
                for(int j=0;j<map.spawnX.Length;j++)
                {
                    if(map.spawnZ[j]/cell!=row)continue;
                    var pad=Chunk(map.spawnX[j],map.spawnZ[j]);
                    HarborWorks.Berth(pad,map.spawnX[j]<=map.width/2?0:180);
                    HarborWorks.FreightStrip(pad,aprons[j].origin,aprons[j].turn);
                }
                for(int column=0;column<columns;column++)
                {
                    yield return 16+(int)((row+.81f+.19f*column/columns)*80/rows);
                    var c=builders[column];
                    if(c==null||c.Count==0)continue;
                    var m=c.Finish("堤岸 • 泊位 • 通行标");
                    // Keep ownership as soon as a mesh exists. Cancelling a room
                    // during this upload must release each completed block.
                    relief.Add(m);
                    finished[column*rows+row]=m;
                    c.ReuseStrip();
                }
            }
            foreach(var c in builders)
            {
                if(c==null)continue;
                ScratchBytes+=c.LiveBytes;ScratchAllocated+=c.BytesReserved;Expansions+=c.Growths;
            }
            int original=relief.Count;
            relief.Clear();
            foreach(var m in finished)if(m)relief.Add(m);
            if(original!=relief.Count)throw new System.InvalidOperationException("岸线区块数量不一致");
            loading?.Mark("terrain-and-mesh");
            yield return 96;
            for(int j=0;j<map.spawnX.Length;j++)
            {
                int yaw=j*4/map.capacity*90;
                V start=new V(map.spawnX[j],0,map.spawnZ[j]);
                var turn=Quaternion.Euler(0,-yaw,0);
                void Post(float x,float z,float bearing)
                {
                    V p=start+turn*new V(x,0,z);
                    int ix=Mathf.RoundToInt(p.x),iz=Mathf.RoundToInt(p.z);
                    if(!map.Inside(ix,iz)||map.cells[iz*w+ix]!=TerrainKind.Ground)return;
                    lanterns.Add(Matrix4x4.TRS(p,turn*Quaternion.Euler(0,bearing,0),V.one));
                }
                Post(-7.02f,-7.56f,23); Post(2.44f,-7.58f,0);Post(8.26f,-5.38f,-42);
                Post(11.37f,-.47f,-88);
                if(map.id==0)
                {
                    Post(14.698f,4.37f,-66);
                    Post(4.202f,8.09f,103);
                    Post(12.041f,13.51f,126);
                }
                else
                {
                    Post(11.89f,5.71f,-78);
                    Post(6.62f,8.38f,103);Post(10.55f,13.81f,123);
                }
                Post(-3.37f,7.73f,154);
            }
            coast.SetPixels32(colors);
            coast.Apply(false,!readable);
        }
    }
}
