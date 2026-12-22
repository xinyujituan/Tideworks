using System;
using System.Collections.Generic;
using Tide.Sim;
using UnityEngine;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    internal sealed partial class Island
    {
        Color32[] winterChart;
        byte[] occupiedYards;
        // Blue is unused by the static coast field. Keep map edges and
        // ambient occlusion intact. The source is the viewer's filtered state,
        // never the world, replay command list or a server collision map.
        void UpdateYards(Snapshot view)
        {
            int w=map.width;
            Array.Clear(occupiedYards,0,occupiedYards.Length);
            foreach(var e in view.Renderable())
            {
                bool mine=e.kind==Kind.Ore;
                var def=Catalog.Get(e.kind);
                if(!mine&&!def.building)continue;
                int cx=Mathf.RoundToInt(e.x),cz=Mathf.RoundToInt(e.z),r=mine?1:def.size/2;
                byte coverage=mine?(byte)164:(byte)255;
                for(int z=Math.Max(0,cz-r);z<=Math.Min(map.height-1,cz+r);z++)
                for(int x=Math.Max(0,cx-r);x<=Math.Min(w-1,cx+r);x++)
                    occupiedYards[z*w+x]=coverage;
            }
            bool changed=false;
            for(int i=0;i<winterChart.Length;i++)
            {
                byte value=map.cells[i]==TerrainKind.Cliff&&(parcels==null||parcels[i].a!=0)?(byte)202:occupiedYards[i];
                if(winterChart[i].b==value)continue;
                changed=true;winterChart[i].b=value;
            }
            if(!changed)return;
            coast.SetPixels32(winterChart);
            coast.Apply(false,false);
        }
    }

    internal sealed partial class WinterDistrict
    {
        public int EdgeSections {get;private set;}
        public int GardenCount {get;private set;}
        internal int UtilitySpans {get;private set;}
        static readonly string[] Families={"Hearth0","Hearth1","Hearth2"};
        static readonly string[] Banks={"Riprap0","Riprap1","Riprap2"};
        static readonly string[] Berths={"Quay0","Quay1"};
        static readonly string[] Ice={"SlabIce0","SlabIce1","SlabIce2","SlabIce3","SlabIce4","SlabIce5"};
        static readonly string[] Thicket={"Deadwood0","Deadwood1"};
        readonly List<(V position,int parcel)> flues=new List<(V,int)>(32);
        readonly List<V> harbourLights=new List<V>(12);
        int nextFlue;
        void Garden(int id,SnowTown.Lot lot,float x,float z,float angle)
        {
            if(lot.site==SnowTown.Site.Cottage)
            {
                Place(Families[(id+2)%3],x,z,angle);
                GardenCount++;
            }
            else if(lot.site==SnowTown.Site.Depot&&Math.Min(lot.w,lot.d)>=3)
            {
                Place("YardStore",x,z,angle);
                GardenCount++;
            }
            else if(lot.site==SnowTown.Site.Workshop&&Math.Max(lot.w,lot.d)==3)
            {
                Place(Families[(id+1)%3],x,z,angle);
                GardenCount++;
            }
            if(lot.site==SnowTown.Site.Cottage&&id%3!=1)
            {
                float width=(id%5==0||id%5==3)?14.1f:13.75f;
                float h=(width>=14?9.976f:7.354f);
                var at=Quaternion.Euler(0,angle,0)*new V(-width*.271f,h,1.08f);
                flues.Add((new V(x,0,z)+at*Unit,parcel));
            }
        }
        bool Wreck(int id,SnowTown.Lot lot,float x,float z,float angle)
        {
            if(Math.Max(lot.w,lot.d)<4||id%3==0)return false;
            Place("VergeWreck",x,z,angle);
            // Keep a concrete barrier on each remaining end of the cell strip.
            if(lot.d>lot.w)
            {
                Place("Wall",x,z-1.542f,angle,.902f,true);
                Place("Wall",x,z+1.542f,angle,.902f,true);
            }
            else
            {
                Place("Wall",x-1.542f,z,angle,.902f,true);
                Place("Wall",x+1.542f,z,angle,.902f,true);
            }
            return true;
        }
        IEnumerable<int> Tidelands(MapData map)
        {
            // Place a single six-metre face between each passable cell and
            // its wet neighbour. No ornamental object is added to pathfinding.
            int w=map.width,h=map.height;
            bool Water(int x,int z)=>map.Inside(x,z)&&map.cells[z*w+x]==TerrainKind.Water;
            bool Inland(int x,int z)=>map.Inside(x,z)&&map.cells[z*w+x]!=TerrainKind.Water;
            var rng=new System.Random(412333);
            float Rand(float a,float b)=>Mathf.Lerp(a,b,(float)rng.NextDouble());
            var reserve=new bool[w*h];
            void Section(int x,int z,int dx,int dz,float yaw)
            {
                if(!Inland(x+dx,z+dz))return;
                int u=Math.Min(x,w-1-x),v=Math.Min(z,h-1-z);
                bool quay=u<=6&&v>=21||v<=5&&u>=21&&u<=28||u==1&&v>=8&&v<18;
                int hash=(u*71+v*37+Math.Abs(dz)*53);
                float height=quay?0:Rand(-.019f,.009f);
                var model=quay?Berths[hash%2]:Banks[hash%3];
                Place(model,x+.5f*dx,z+.5f*dz,yaw,quay?1:Rand(.988f,1.071f),false,height);
                EdgeSections++;
                reserve[z*w+x]=true;
            }
            for(int z=0;z<h;z++)
            {
                for(int x=0;x<w;x++)
                {
                    if(!Water(x,z))continue;
                    Section(x,z,0,1,0);
                    Section(x,z,1,0,90);
                    Section(x,z,0,-1,180);
                    Section(x,z,-1,0,270);
                }
                if(z%8==7)yield return 86+z*7/h;
            }
            bool Clear(int x,int z,int rx,int rz)
            {
                for(int i=x-rx;i<=x+rx;i++)
                for(int j=z-rz;j<=z+rz;j++)
                    if(!Water(i,j)||reserve[j*w+i])return false;
                return true;
            }
            for(int side=0;side<2;side++)
            {
                int x=side==0?2:w-3,z=side==0?31:h-32;
                if(Clear(x,z,1,2))
                {
                    Place("WinterTender",x,z,side==0?4:184);
                    for(int i=x-1;i<=x+1;i++)for(int j=z-2;j<=z+2;j++)reserve[j*w+i]=true;
                }
                int beacon=side==0?2:h-3;
                foreach(int channel in new[]{26,37})
                {
                    int col=side==0?channel:w-1-channel;
                    if(!Clear(col,beacon,0,0))continue;
                    Place("ChannelBuoy",col,beacon,side*180);
                    reserve[beacon*w+col]=true;
                    harbourLights.Add(new V(col,.357f,beacon));
                }
            }
            for(int z=0;z<h;z++)
            {
                for(int x=0;x<w;x++)
                {
                    if(!Water(x,z)||reserve[w*z+x]||Rand(0,1)>.239f)continue;
                    float size=Rand(.358f,1.114f);
                    Place(Ice[rng.Next(Ice.Length)],x+Rand(-.114f,.114f),z+Rand(-.094f,.094f),Rand(0,360),size);
                }
            }
            yield return 96;
        }
        internal void Weather(Snapshot frame,Aerosols air,bool low)
        {
            if(low||camera.orthographicSize>13.6f)return;
            float flicker=.296f+.098f*Mathf.Sin(frame.tick*.152f);
            foreach(V at in harbourLights)
                air.Lamp(at,new Color(1,.229f,.098f),flicker,.183f,false);
            if(frame.tick<nextFlue-27)nextFlue=frame.tick;
            if(frame.tick<nextFlue)return;
            nextFlue=frame.tick+22;
            foreach(var flue in flues)
                if(!Demolition.Cleared(frame,flue.parcel))air.Exhaust(flue.position,false);
        }
    }
}
