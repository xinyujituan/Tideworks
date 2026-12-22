using System;
using Tide.Sim;

namespace Tide.Client
{
    // A perfectly valid pair of server frames may have a bad straight-line
    // tween, especially after packet loss. Test the two relative motions
    // over the *whole* interval. Never invent a new combat position.
    internal sealed class MotionClearance
    {
        struct Body
        {
            internal float x,z,dx,dz,r,bound;
            internal int next;
            internal bool pad,air,gun;
        }

        Body[] bodies = Array.Empty<Body>();
        int[] heads = Array.Empty<int>(), queue = Array.Empty<int>();
        int side, rows, n, pending;
        float maxGround, maxAir;
        const int Bin = 4;
        // Imported swept hulls retain at least three fixed units of clearance.
        // Keep 2/128 as an interpolation margin to avoid snapping at a tangent.
        const float Margin = 2f / CollisionRules.Tile;

        Snapshot terrainView;
        public void Begin(MapData map,int count,Snapshot view=null)
        {
            terrainView=view;
            side=(map.width+Bin-1)/Bin;
            rows=(map.height+Bin-1)/Bin;
            if(heads.Length<side*rows)heads=new int[side*rows];
            else Array.Clear(heads,0,side*rows);
            if(bodies.Length<count)
            {
                int size=Math.Max(128,(count+127)&~127);
                bodies=new Body[size];queue=new int[size];
            }
            n=pending=0;
            maxGround=maxAir=0;
        }

        public void Add(Kind kind,float x,float z,float beforeX,float beforeZ)
        {
            int i=n++;
            ref var b=ref bodies[i];
            var d=Catalog.Get(kind);
            b.pad=d.building||kind==Kind.Ore; b.air=d.air; b.gun=GunMount.Hinged(kind);
            b.x=x; b.z=z;
            b.r=b.pad?d.size*.5f:CollisionRules.Radius(kind)/(float)CollisionRules.Tile-Margin;
            b.dx=b.pad?0:beforeX-x; b.dz=b.pad?0:beforeZ-z;
            if(Math.Abs(b.dx)>3 || Math.Abs(b.dz)>3)b.dx=b.dz=0;
            b.bound=b.r+Math.Max(Math.Abs(b.dx),Math.Abs(b.dz));
            if(b.air)maxAir=Math.Max(maxAir,b.bound);
            else maxGround=Math.Max(maxGround,b.bound);
            int k=(int)z/Bin*side+(int)x/Bin;
            b.next=heads[k];heads[k]=i+1;
        }

        public bool Stationary(int i)=>bodies[i].dx==0 && bodies[i].dz==0;

        // A bay is centred on a whole X tile and a Z tile boundary. A truck
        // touches exactly three columns and two rows. Ignore mobile traffic
        // so an occupied bay keeps its markings while a truck is unloading.
        public bool BayClear(MapData map,Snapshot view,int x,float z)
        {
            int bottom=(int)Math.Floor(z);
            for(int iz=bottom;iz<=bottom+1;iz++)
            for(int ix=x-1;ix<=x+1;ix++)
            {
                if(!Demolition.Walkable(map,view,ix,iz,view.tideOpen))return false;
                if(view.blockedCells!=null&&Array.BinarySearch(view.blockedCells,iz*map.width+ix)>=0)return false;
            }
            float reach=maxGround+1;
            int left=Math.Max(0,(int)(x-reach)/Bin),right=Math.Min(side-1,(int)(x+reach)/Bin);
            int low=Math.Max(0,(int)(z-reach)/Bin),high=Math.Min(rows-1,(int)(z+reach)/Bin);
            for(int j=low*side;j<=high*side;j+=side)
            for(int k=j+left;k<=j+right;k++)
            for(int h=heads[k]-1;h>=0;h=bodies[h].next-1)
            {
                ref var b=ref bodies[h];
                if(b.pad&&Math.Abs(x-b.x)<b.r+1&&Math.Abs(z-b.z)<b.r+1)return false;
            }
            return true;
        }

        // Distances are measured backwards, from the authoritative endpoint.
        static bool Crossing(float x,float z,float dx,float dz,float r)
        {
            float dot=x*dx+z*dz;
            if(dot>=0)return false;
            float q=dx*dx+dz*dz;
            float t=dot<=-q?1:-dot/q;
            x+=dx*t; z+=dz*t;
            return x*x+z*z<r*r;
        }
        static bool Edge(float x,float z,float dx,float dz,float pad,float r)
        {
            if(dx==0)return false;
            float t=(pad-x)/dx;
            if(t>0 && t<=1 && Math.Abs(z+dz*t)<pad+r)return true;
            t=(-pad-x)/dx;
            return t>0 && t<=1 && Math.Abs(z+dz*t)<pad+r;
        }
        static bool Pad(float x,float z,float dx,float dz,float size,float r)
        {
            float ax=Math.Max(0,Math.Abs(x+dx)-size);
            float az=Math.Max(0,Math.Abs(z+dz)-size);
            if(ax*ax+az*az<r*r || Edge(x,z,dx,dz,size,r) || Edge(z,x,dz,dx,size,r))return true;
            return Crossing(x-size,z-size,dx,dz,r)||Crossing(x+size,z-size,dx,dz,r)||
                   Crossing(x-size,z+size,dx,dz,r)||Crossing(x+size,z+size,dx,dz,r);
        }

        // Clip only the gun axis, from the turret to the muzzle. Each round
        // body has a supporting line normal to the separation vector. A pair
        // of long guns share the perpendicular bisector. Tiles/buildings use
        // the closest point on the rectangular footprint. The sleeve radius
        // expands each forbidden half-plane so this covers the whole tube.
        static float ClipGun(float len,float ex,float ez,float ax,float az,float dx,float dz,
            float pad,float radius,bool pair,float sleeve)
        {
            if(pad>0)
            {
                dx=dx>pad?dx-pad:dx< -pad?dx+pad:0;
                dz=dz>pad?dz-pad:dz< -pad?dz+pad:0;
            }
            float dot=dx*ax+dz*az;
            if(dot<=0)return len;
            float distance2=dx*dx+dz*dz;
            float offset=dx*ex+dz*ez;
            float line=(pair ? .5f : 1f)*distance2-offset;
            float slack=line-len*dot;
            float inset=radius+sleeve;
            if(slack>0 && slack*slack>=distance2*inset*inset)return len;
            float room=line-(float)Math.Sqrt(distance2)*inset;
            return Math.Min(len,room/dot);
        }

        public float GunReach(MapData map,int i,float alpha,float ex,float ez,
            float ax,float az,float sleeve,float maxLength)
        {
            ref var a=ref bodies[i];
            float time=1-alpha;
            float x=a.x+a.dx*time,z=a.z+a.dz*time;
            float envelope=maxLength+sleeve+Math.Abs(ex)+Math.Abs(ez);
            float reach=envelope*2+maxGround;
            int left=Math.Max(0,(int)(x-reach)/Bin), right=Math.Min(side-1,(int)(x+reach)/Bin);
            int low=Math.Max(0,(int)(z-reach)/Bin), high=Math.Min(rows-1,(int)(z+reach)/Bin);
            float allowed=maxLength;
            for(int j=low*side;j<=high*side;j+=side)
            for(int k=j+left;k<=j+right;k++)
            for(int h=heads[k]-1;h>=0;h=bodies[h].next-1)
            {
                if(h==i)continue;
                ref var b=ref bodies[h];
                if(b.air)continue;
                float extent=b.gun?envelope*2:envelope+b.r;
                float dx=b.x+b.dx*time-x,dz=b.z+b.dz*time-z;
                if(Math.Abs(dx)>extent||Math.Abs(dz)>extent)continue;
                allowed=ClipGun(allowed,ex,ez,ax,az,dx,dz,b.pad?b.r:0,b.pad?0:b.r,b.gun,sleeve);
            }
            // Low water and shoals do not obstruct a gun. Cliff tops do.
            int x0=Math.Max(0,(int)Math.Ceiling(x-envelope-.5f));
            int x1=Math.Min(map.width-1,(int)(x+envelope+.5f));
            int z0=Math.Max(0,(int)Math.Ceiling(z-envelope-.5f));
            int z1=Math.Min(map.height-1,(int)(z+envelope+.5f));
            for(int iz=z0;iz<=z1;iz++)
            for(int ix=x0;ix<=x1;ix++)
                if((map.cells[iz*map.width+ix] is TerrainKind.Cliff or TerrainKind.Fixture)&&!Demolition.Cleared(terrainView,iz*map.width+ix))
                    allowed=ClipGun(allowed,ex,ez,ax,az,ix-x,iz-z,.5f,0,false,sleeve);
            return allowed;
        }

        void Snap(int i)
        {
            if(Stationary(i))return;
            bodies[i].dx=bodies[i].dz=0;
            bodies[i].bound=bodies[i].r;
            queue[pending++]=i;
        }
        public int Resolve(MapData map,bool tideOpen)
        {
            for(int i=0;i<n;i++)
            {
                if(Stationary(i))continue;
                ref var b=ref bodies[i];
                if(!b.air)
                {
                    int x0=Math.Max(0,(int)Math.Floor(Math.Min(b.x,b.x+b.dx)-b.r+.5f));
                    int x1=Math.Min(map.width-1,(int)Math.Floor(Math.Max(b.x,b.x+b.dx)+b.r+.5f));
                    int z0=Math.Max(0,(int)Math.Floor(Math.Min(b.z,b.z+b.dz)-b.r+.5f));
                    int z1=Math.Min(map.height-1,(int)Math.Floor(Math.Max(b.z,b.z+b.dz)+b.r+.5f));
                    for(int z=z0;z<=z1;z++)
                    for(int x=x0;x<=x1;x++)
                        if(!Demolition.Walkable(map,terrainView,x,z,tideOpen) && Pad(b.x-x,b.z-z,b.dx,b.dz,.5f,b.r))Snap(i);
                }
                if(!Stationary(i))Inspect(i,false);
            }
            // A changed tween can now be in a follower's way. Each body can be
            // pinned at most once, so even a tightly packed column terminates.
            for(int q=0;q<pending;q++)Inspect(queue[q],true);
            return pending;
        }

        void Inspect(int i,bool pinned)
        {
            ref var a=ref bodies[i];
            float reach=a.bound+(a.air?maxAir:maxGround);
            int left=Math.Max(0,(int)(a.x-reach)/Bin), right=Math.Min(side-1,(int)(a.x+reach)/Bin);
            int low=Math.Max(0,(int)(a.z-reach)/Bin), high=Math.Min(rows-1,(int)(a.z+reach)/Bin);
            for(int j=low*side;j<=high*side;j+=side)
            for(int k=j+left;k<=j+right;k++)
            for(int h=heads[k]-1;h>=0;h=bodies[h].next-1)
            {
                if(h==i)continue;
                ref var b=ref bodies[h];
                if(a.air!=b.air || (pinned?Stationary(h):h<i && !Stationary(h)))continue;
                float x=a.x-b.x,z=a.z-b.z, size=a.bound+b.bound;
                if(Math.Abs(x)>size || Math.Abs(z)>size)continue;
                bool hit=b.pad?Pad(x,z,a.dx,a.dz,b.r,a.r):Crossing(x,z,a.dx-b.dx,a.dz-b.dz,a.r+b.r);
                if(!hit)continue;
                Snap(h);
                if(!pinned){Snap(i);return;}
            }
        }
    }
}
