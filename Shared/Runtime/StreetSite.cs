using System;
using System.Collections.Generic;

namespace Tide.Sim
{
    // One immutable source for rendering, building placement and vehicle clearance.
    // A site reserves a single street tile, regardless of fog, zoom or device quality.
    public readonly struct StreetSite
    {
        public readonly int x, z, yaw;
        public readonly bool tree;
        private StreetSite(int x,int z,int yaw,bool tree)
        {
            this.x=x; this.z=z; this.yaw=yaw; this.tree=tree;
        }

        internal static StreetSite[] Survey(MapData board)
        {
            if (board.id==6) return Array.Empty<StreetSite>(); // Mast footings are in SnowTown lots.
            int w=board.width, mid=w/2;
            bool frontier=board.id==Frontier.Id;
            var sites=new List<StreetSite>(frontier ? 240 : 8*board.capacity);
            var excluded=new bool[w*w];
            void Keep(int x,int z,int size)
            {
                for(int j=Math.Max(0,z-size);j<=Math.Min(w-1,z+size);++j)
                    for(int i=Math.Max(0,x-size);i<=Math.Min(w-1,x+size);++i)
                        excluded[j*w+i]=true;
            }

            // Keep both mine entries, starting columns, the inner ore ring and
            // every garrison's four exit lanes free for the largest ground hull.
            for(int i=0;i<board.capacity;i++)
            {
                int x=board.spawnX[i], z=board.spawnZ[i];
                int dx=Math.Sign(mid-x), dz=Math.Sign(mid-z);
                if(dx==0)dx=dz;
                if(dz==0)dz=-dx;
                Keep(x,z,frontier ? 16 : 7);
                Keep(x-6*dx,z+7*dz,4);
                Keep(x+9*dx,z-5*dz,3);
                Keep(x+9*dx,z+4*dz,2);
                if(board.Expanded)
                {
                    board.Expansion(i,true,out int ux,out int uz);
                    Keep(ux,uz,3);
                    board.Expansion(i,false,out ux,out uz);
                    Keep(ux,uz,3);
                }
                else Keep(mid+(x-mid)*2/5,mid+(z-mid)*2/5,3);
            }
            Keep(mid+6,mid-6,3); Keep(mid-6,mid+6,3);
            Keep(mid,mid,3);
            if(frontier)
                foreach(int plot in Frontier.HouseCells) Keep(plot%w,plot/w,2);

            for(int n=2;n<=board.capacity;n*=2)
                if(TideLine.Supports(board.id,n))
                    for(int j=0;j<TideLine.Count;j++)
                    {
                        var station=TideLine.Site(board.id,n,0,1,j,board.Expanded);
                        Keep(station.x,station.z,TideLine.Radius);
                    }

            bool Free(int x,int z)
            {
                if(x<2||x>=w-2||z<2||z>=w-2||excluded[z*w+x])return false;
                if(board.cells[z*w+x]!=TerrainKind.Ground)return false;
                if(frontier && (Frontier.Road(x,z)||Frontier.Industrial(x,z)))return false;
                // No isolated posts across bridges, causeways or one-tile cuts.
                for(int j=-1;j<=1;j++)
                    for(int i=-1;i<=1;i++)
                        if(board.cells[(z+j)*w+x+i]!=TerrainKind.Ground)return false;
                return true;
            }
            void Place(int x,int z,int bearing,bool tree=false)
            {
                board.cells[z*w+x]=TerrainKind.Fixture;
                sites.Add(new StreetSite(x,z,bearing,tree));
                Keep(x,z,tree ? 3 : 2);
            }
            void Turn(ref int x,ref int z)
            {
                int old=x; x=z; z=w-1-old;
            }
            if(!frontier)
            {
                for(int i=0;i<board.capacity;i++)
                {
                    int q=i*4/board.capacity;
                    void Lamp(int dx,int dz,int bearing)
                    {
                        for(int j=0;j<q;j++){int old=dx;dx= -dz;dz=old;}
                        int x=board.spawnX[i]+dx,z=board.spawnZ[i]+dz;
                        if(Free(x,z))Place(x,z,bearing-90*q);
                    }
                    Lamp(-7,-8,23); Lamp(0,-8,0); Lamp(6,-9,-42);
                    Lamp(13,-1,-88); Lamp(15,5,-66); Lamp(4,9,103);
                    Lamp(11,14,126); Lamp(-1,10,154);
                }
                return sites.ToArray();
            }
            // Quarter turns must succeed together so each side has matching cover.
            bool Quartet(int x,int z,int bearing,bool tree)
            {
                if(Math.Max(Math.Abs(x-mid),Math.Abs(z-mid))<5)return false;
                for(int q=0;q<4;q++)
                {
                    if(!Free(x,z))return false;
                    Turn(ref x,ref z);
                }
                for(int q=0;q<4;q++)
                {
                    Place(x,z,bearing+90*q,tree);
                    Turn(ref x,ref z);
                }
                return true;
            }
            void Curb(int x,int z,int bearing)
            {
                for(int d=0;d<=5;d++)
                    for(int j=-d;j<=d;j++)
                        for(int i=-d;i<=d;i++)
                            if((Math.Abs(j)==d||Math.Abs(i)==d)&&Quartet(x+i,z+j,bearing,false))return;
            }
            Curb(68,75,-90); Curb(76,78,0); Curb(79,82,90);
            Curb(84,74,90); Curb(92,81,-90);
            Curb(54,37,0); Curb(58,41,180); Curb(80,31,180); Curb(93,28,0);
            Curb(23,32,135); Curb(40,56,-45); Curb(44,54,135);
            Curb(85,12,90); Curb(91,26,-90);
            int placed=0;
            uint seed=0x5273a8e1;
            int RandomInt(int cap)
            {
                seed=unchecked(seed*1664525u+1013904223u);
                return (int)((seed>>8)%(uint)cap);
            }
            // Sparse solid trunks with a continuous open buffer. Understorey
            // and grass are soft. No dependence on Unity's PerlinNoise or RNG.
            for(int i=0;i<512 && placed<48;i++)
            {
                int x=3+RandomInt(mid-6),z=3+RandomInt(mid-6);
                if(x>mid-26 && z>mid-26)continue;
                if(Quartet(x,z,RandomInt(360),true))placed++;
            }
            return sites.ToArray();
        }
    }
}
