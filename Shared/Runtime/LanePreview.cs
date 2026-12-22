using System;

namespace Tide.Sim
{
    // Builders and planners use the same visible information. A vehicle
    // node requires four free tiles, as in RoutePass.
    // Never ask the simulation for its obstacle grid or unrevealed objects.
    public sealed class LanePreview
    {
        const byte Free=0, Wall=1, Lot=2, Interior=3, Gate=4, Seen=5;
        readonly int width,height;
        readonly MapData board;
        readonly int[] queue,step;
        readonly byte[] high,low,cells;

        public LanePreview(MapData map)
        {
            board=map;width=map.width;height=map.height;
            queue=new int[width*height];
            step=new[]{-1,1,-width,width};
            cells=new byte[queue.Length];
            high=new byte[queue.Length]; low=new byte[queue.Length];
            for(int z=0;z<height;z++)
            for(int x=0;x<width;x++)
            {
                int tile=z*width+x;
                if(x+1==width||z+1==height)high[tile]=low[tile]=Wall;
                if(!map.Walkable(x,z,true))Block(high,tile);
                if(!map.Walkable(x,z,false))Block(low,tile);
            }
        }

        void Block(byte[] grid,int tile)
        {
            if((uint)tile>=(uint)grid.Length)return;
            int x=tile%width;
            grid[tile]=Wall;
            if(x>0)grid[tile-1]=Wall;
            if(tile>=width)
            {
                grid[tile-width]=Wall;
                if(x>0)grid[tile-width-1]=Wall;
            }
        }

        public bool Cuts(Snapshot view,Kind kind,int cx,int cz)
        {
            if(!view.UsesManeuvers||kind==Kind.None)return false;
            var r=Catalog.Get(kind).size/2;
            int left=cx-r-1,right=cx+r,bottom=cz-r-1,top=cz+r;
            if(left<0||bottom<0||right>=width-1||top>=height-1)return false;
            Array.Copy(view.tideOpen?high:low,cells,cells.Length);
            // One removed obstacle can release four two-cell lane nodes.
            // Neighbouring walls still need their full clearance.
            if(view.UsesFrontline && view.terrainDamage!=null)
            foreach(int value in view.terrainDamage)
            {
                if((value&255)!=255)continue;
                int k=value>>8;
                int cx0=k%width,cz0=k/width;
                for(int z=cz0-1;z<=cz0;z++)
                for(int x=cx0-1;x<=cx0;x++)
                {
                    if(x<1||z<1||x>=width-1||z>=height-1)continue;
                    if(Demolition.Walkable(board,view,x,z,view.tideOpen)&&
                       Demolition.Walkable(board,view,x+1,z,view.tideOpen)&&
                       Demolition.Walkable(board,view,x,z+1,view.tideOpen)&&
                       Demolition.Walkable(board,view,x+1,z+1,view.tideOpen))
                        cells[z*width+x]=Free;
                }
            }
            for(int i=0;i<view.EntityCount;i++)
            {
                ref readonly var e=ref view.entities[i];
                var d=Catalog.Get(e.kind);
                if(!d.building&&e.kind!=Kind.Ore)continue;
                int x=Rules.Snap(e.x),z=Rules.Snap(e.z),a=d.size/2;
                int start=Math.Max(0,x-a-1),end=Math.Min(width-1,x+a);
                for(int y=Math.Max(0,z-a-1);y<=z+a&&y<height;y++)
                    for(int j=start;j<=end;j++)cells[y*width+j]=Wall;
            }
            if(view.blockedCells!=null)foreach(int tile in view.blockedCells)Block(cells,tile);

            // Mark just the vehicle nodes lost when this footprint is placed.
            for(int z=bottom;z<=top;z++)
                for(int k=z*width+left;k<=z*width+right;k++)if(cells[k]==Free)cells[k]=Lot;
            for(int z=bottom;z<=top;z++)
                for(int k=z*width+left;k<=z*width+right;k++)
                    if(cells[k]==Lot&&CutsComponent(k))return true;
            return false;
        }

        // Each connected part of the removed nodes used to join its entrances.
        // Stop as soon as the first entrance can still reach all the others.
        bool CutsComponent(int start)
        {
            int count=1,entry=0,remaining=0;
            queue[0]=start;cells[start]=Interior;
            for(int i=0;i<count;i++)
            {
                int here=queue[i];
                for(int j=0;j<4;j++)
                {
                    int n=here+step[j];
                    if(n<0)continue;
                    if(cells[n]==Lot){cells[n]=Interior;queue[count++]=n;}
                    else if(cells[n]==Free){cells[n]=Gate;entry=n;remaining++;}
                }
            }
            if(remaining==0)return false;
            cells[entry]=Seen;queue[0]=entry;count=1;remaining--;
            for(int i=0;i<count&&remaining>0;i++)
            {
                int here=queue[i];
                for(int j=0;j<4;j++)
                {
                    int n=here+step[j];
                    if(n<0)continue;
                    if(cells[n]==Gate)remaining--;
                    else if(cells[n]!=Free)continue;
                    cells[n]=Seen;
                    queue[count++]=n;
                }
            }
            if(remaining!=0)return true;
            for(int i=0;i<count;i++)cells[queue[i]]=Free;
            return false;
        }
    }
}
