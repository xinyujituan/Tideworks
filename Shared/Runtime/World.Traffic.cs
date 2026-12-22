using System;
using System.Collections.Generic;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // Combat deliberately scans a frozen grid for the whole step. Traffic has
        // its own intrusive grid, updated immediately after every accepted motion.
        // No command or jam timeout is allowed to bypass the final clearance check.
        private Actor[] bodies;
        private byte[] nearWall;
        private const int GroundMax = U, AirMax = 230;
        private int wallEpoch;
        // Cache only proven static failures for automatic outbound trips.
        // The start lane and docking cell are exact. Building and tide changes
        // invalidate every hit via wallEpoch; moving obstacles are never cached.
        private struct ClosedLane
        {
            internal int epoch,origin,goal;
        }
        private ClosedLane[] closedOreLanes;
        private readonly List<Actor> dockWorkers = new List<Actor>();
        private int dockWorkerTick = -1;

        private void InitTraffic()
        {
            bodies = new Actor[length];
            nearWall = new byte[length];
        }

        private void LinkBody(Actor a)
        {
            int k = Index(a);
            a.bodyNext = bodies[k];
            bodies[k] = a;
        }

        private void UnlinkBody(Actor a)
        {
            int k = Index(a);
            Actor prev = null;
            for (Actor b = bodies[k]; b != null; b = b.bodyNext)
            {
                if (b == a)
                {
                    if (prev == null) bodies[k] = b.bodyNext;
                    else prev.bodyNext = b.bodyNext;
                    a.bodyNext = null;
                    return;
                }
                prev = b;
            }
            throw new InvalidOperationException("Unit is missing from the traffic grid");
        }

        // Cache the common open-ground case. A 3x3 neighbourhood suffices
        // for a mobile body of radius <= 1 tile, even at a cell boundary.
        private bool SolidClear(int x, int z, int r)
        {
            int cx = Cell(x), cz = Cell(z);
            if (cx < 1 || cz < 1 || cx >= width-1 || cz >= Map.height-1) return false;
            int k = cz * width + cx;
            byte tag = nearWall[k];
            if (tag == 0)
            {
                tag = 1;
                for (int j = k-width; j <= k+width; j+=width)
                    if (!Pass(j-1) || !Pass(j) || !Pass(j+1)) { tag=2; break; }
                nearWall[k] = tag;
            }
            if (tag == 1) return true;
            if (!Pass(k)) return false;
            int left = x - cx*U + Half, down = z - cz*U + Half;
            int right = U-left, up = U-down, rr = r*r;
            if (left < r && !Pass(k-1) || right < r && !Pass(k+1) ||
                down < r && !Pass(k-width) || up < r && !Pass(k+width)) return false;
            return (Dist(left,down)>=rr || Pass(k-width-1)) &&
                   (Dist(right,down)>=rr || Pass(k-width+1)) &&
                   (Dist(left,up)>=rr || Pass(k+width-1)) &&
                   (Dist(right,up)>=rr || Pass(k+width+1));
        }

        private bool SiteClear(int x, int z, int r)
        {
            int half = r * U + Half;
            int minX = Math.Max(0,x-r-1), maxX = Math.Min(width-1,x+r+1);
            int minZ = Math.Max(0,z-r-1), maxZ = Math.Min(Map.height-1,z+r+1);
            for (int iz = minZ; iz <= maxZ; iz++)
            for (int ix = minX; ix <= maxX; ix++)
            for (Actor b = bodies[iz*width+ix]; b != null; b = b.bodyNext)
                if (!b.d.air && b.alive && CollisionRules.HitsPad(b.x,b.z,b.bodyRadius,x*U,z*U,half)) return false;
            return true;
        }

        private Actor Blocker(Actor self, int x, int z, int r, bool air)
        {
            int reach = r + (air ? AirMax : GroundMax);
            int minX = Math.Max(0,Cell(x-reach+1)), maxX = Math.Min(width-1,Cell(x+reach-1));
            int minZ = Math.Max(0,Cell(z-reach+1)), maxZ = Math.Min(Map.height-1,Cell(z+reach-1));
            for (int j = minZ*width; j <= maxZ*width; j+=width)
            for (int i = j+minX; i <= j+maxX; i++)
            for (Actor b = bodies[i]; b != null; b = b.bodyNext)
            {
                if (b == self || b.d.air != air || !b.alive) continue;
                int d = r + b.bodyRadius;
                if (Dist(x-b.x,z-b.z) < d*d) return b;
            }
            return null;
        }

        private bool RoomAt(Kind kind, int x, int z, Actor ignore = null)
        {
            int r = CollisionRules.Radius(kind);
            bool air = Catalog.Get(kind).air;
            if ((uint)x > (width-1)*U || (uint)z > (Map.height-1)*U || !air && !SolidClear(x,z,r)) return false;
            return Blocker(ignore,x,z,r,air) == null;
        }

        // Shared by scenario deployment, launches, stress reinforcements and
        // emergency evacuation. Buildings never spawn units through a sealed wall.
        private int ClearCell(Kind kind, int x, int z, int limit, Actor ignore = null, bool[] excluded = null)
        {
            bool ground = !Catalog.Get(kind).air;
            for (int ring = 0; ring <= limit; ring++)
            {
                int best = -1, score = int.MaxValue;
                for (int iz = Math.Max(1,z-ring); iz <= Math.Min(Map.height-2,z+ring); iz++)
                {
                    int lo = Math.Max(1,x-ring), hi = Math.Min(width-2,x+ring);
                    int step = Math.Abs(iz-z) == ring ? 1 : Math.Max(1,2*ring);
                    if (step > 1 && x-ring < 1) lo = x+ring;
                    for (int ix = lo; ix <= hi; ix+=step)
                    {
                        int k = iz*width+ix, d = Dist(ix-x,iz-z);
                        if (d >= score || excluded!=null && excluded[k] ||
                            ground && occupancy[k] != 0 && (ignore == null || Index(ignore)!=k)) continue;
                        if (RoomAt(kind,ix*U,iz*U,ignore)) { score=d; best=k; }
                    }
                }
                if (best >= 0) return best;
            }
            return -1;
        }

        private void MoveBody(Actor a, int x, int z, bool evac = false)
        {
            int now = Index(a), k = Cell(z)*width+Cell(x);
            if (now != k)
            {
                UnlinkBody(a);
                if (!a.d.air) { --occupancy[now]; ++occupancy[k]; }
                a.lastCellTick = Tick;
            }
            if (evac) { a.stuck=0; a.dockId=0; a.steerTick=0; a.clearUntil=0; }
            else ++Movement;
            if (a.quietSince >= 0) a.quietSince = Tick;
            a.motionTick=Tick;
            a.settledGoal=0;
            a.x=x; a.z=z;
            if (now != k) LinkBody(a);
        }

        private bool TryDrive(Actor a, int mx, int mz, out Actor obstacle)
        {
            obstacle=null;
            if (mx==0 && mz==0) return false;
            int x=a.x+mx, z=a.z+mz;
            if ((uint)x > (width-1)*U || (uint)z > (Map.height-1)*U ||
                !a.d.air && !SolidClear(x,z,a.bodyRadius)) return false;
            obstacle=Blocker(a,x,z,a.bodyRadius,a.d.air);
            if (obstacle != null)
            {
                // Public move orders carry formation spacing even for a
                // single tank. Internal scatter and exit moves do not.
                if(!UsesManeuvers || a.order.op!=Op.Move || a.order.gap<=0 || !CollisionRules.CanCrush(a.kind) ||
                    !RunOver(a,obstacle,x,z,mx,mz))return false;
                obstacle=null;
            }
            MoveBody(a,x,z);
            return true;
        }

        // Snap a route endpoint to a reachable node. Check the same component
        // from both ends so an inaccessible pocket never wins by distance alone.
        private int RouteNode(int x, int z, int shift, int rings, int from)
        {
            int col=Clamp(Cell(x-shift),1,width-2), row=Clamp(Cell(z-shift),1,Map.height-2);
            int closest=-1, cost=int.MaxValue;
            for (int ring=0;ring<=rings;ring++)
            {
                for (int j=Math.Max(1,row-ring);j<=Math.Min(Map.height-2,row+ring);j++)
                for (int i=Math.Max(1,col-ring);i<=Math.Min(width-2,col+ring);i++)
                {
                    if (Math.Abs(i-col)!=ring && Math.Abs(j-row)!=ring) continue;
                    int k=j*width+i;
                    if (regions[k]==0) continue;
                    int d=Dist(i*U+shift-x,j*U+shift-z);
                    if (d>=cost || from>=0 && Portal(from,k)<0) continue;
                    closest=k; cost=d;
                }
                if (closest>=0) break;
            }
            return closest;
        }

        private bool ClearLine(int x,int z,int dx,int dz,int radius)
        {
            int n=Math.Max(Math.Abs(dx),Math.Abs(dz))/Half+1;
            for(int i=n;i>0;i--)
                if(!SolidClear(x+dx*i/n,z+dz*i/n,radius))return false;
            return true;
        }

        // Return a short, locally clear waypoint. A time-bounded route cache
        // avoids repeating all the ray samples for every vehicle in a column.
        private int TrafficWaypoint(Actor a,int tx,int tz,out int dx,out int dz)
        {
            dx=tx-a.x; dz=tz-a.z;
            if(a.d.air)return 1;
            // A hauler rounding a corner can be a few fixed-point units
            // inside the wall's tangent. Square up before driving along it.
            if(UsesLogistics && a.autoGather && a.unloading && a.dockId!=0 &&
                tx==a.dockX && tz==a.dockZ && dz!=0 && Math.Abs(dz)<=Half &&
                Math.Abs(dx)<=2*U && Math.Abs(a.x-tx)>Math.Abs(dz))
            {
                var site=Get(a.dockId);
                if(OwnRefinery(a,site) && Math.Abs(a.z-site.z)<Math.Abs(tz-site.z) &&
                    SolidClear(a.x,tz,a.bodyRadius))
                {
                    dx=0;
                    a.steerTick=0;
                    return 1;
                }
            }
            int goalKey=tz*((width-1)*U+1)+tx;
            if(a.steerTick>Tick && a.steerGoal==goalKey && a.steerEpoch==wallEpoch &&
                Dist(a.steerX-a.x,a.steerZ-a.z)>Half*Half)
            {
                dx=a.steerX-a.x; dz=a.steerZ-a.z;
                return 1;
            }
            int range=Dist(dx,dz);
            if(range<=Dist(10*U,0) && ClearLine(a.x,a.z,dx,dz,a.bodyRadius))
            {
                a.steerGoal=goalKey; a.steerEpoch=wallEpoch;
                a.steerTick=Tick+5; a.steerX=tx; a.steerZ=tz;
                return 1;
            }
            bool wide=a.bodyRadius>Half;
            int shift=wide?Half:0;
            graph=wide?laneGraph:footGraph;
            try
            {
                RefreshSectors();
                int here=RouteNode(a.x,a.z,shift,2,-1);
                if(here<0)return -1;
                bool remember=UsesManeuvers && a.autoGather && !a.unloading && a.cargo==0 &&
                    !a.order.fixedMine && a.orderCount==0 && a.dockId!=0 && a.dockId==a.order.target;
                int index=0,cell=0;
                if(remember)
                {
                    cell=Cell(tz-shift)*width+Cell(tx-shift);
                    index=(here*397 ^ cell)&255;
                    if(closedOreLanes!=null)
                    {
                        var miss=closedOreLanes[index];
                        if(miss.epoch==wallEpoch && miss.origin==here && miss.goal==cell)return -3;
                    }
                }
                int goal=RouteNode(tx,tz,shift,8,here);
                if(goal<0)
                {
                    if(remember)
                    {
                        if(closedOreLanes==null)closedOreLanes=new ClosedLane[256];
                        closedOreLanes[index]=new ClosedLane{epoch=wallEpoch,origin=here,goal=cell};
                    }
                    return -1;
                }
                if(goal==here)
                {
                    dx=goal%width*U+shift-a.x; dz=goal/width*U+shift-a.z;
                    return Dist(dx,dz)<=24*24 ? 0 : 1;
                }
                int gate=Portal(here,goal);
                int next=FlowStep(here,gate,a.unloading||a.order.op==Op.Retreat||a.routeWait>3);
                if(next==-2) return -2;
                if(next<0||next==here)return -1;
                int nx=next%width*U+shift, nz=next/width*U+shift;
                int hx=here%width*U+shift-a.x, hz=here/width*U+shift-a.z;
                if(Dist(hx,hz)>25 && !ClearLine(a.x,a.z,nx-a.x,nz-a.z,a.bodyRadius))
                { dx=hx; dz=hz; return 1; }
                a.steerGoal=goalKey; a.steerEpoch=wallEpoch;
                a.steerTick=Tick+4; a.steerX=nx; a.steerZ=nz;
                dx=nx-a.x; dz=nz-a.z;
                return 1;
            }
            finally { graph=footGraph; }
        }

        private static void CapVelocity(int dx, int dz, int speed, out int mx, out int mz)
        {
            int d=Dist(dx,dz);
            if (d<=speed*speed) { mx=dx; mz=dz; return; }
            int length=(int)Math.Sqrt(d);
            if(length*length<d)++length;
            mx=dx*speed/length; mz=dz*speed/length;
            // A lane can be exactly two tiles wide. Rounding a one-quantum
            // correction to zero forever prevents entering the centreline.
            if(dx!=0 && mx==0)mx=Math.Sign(dx);
            if(dz!=0 && mz==0)mz=Math.Sign(dz);
        }

        // The two directions of a head-on meeting take opposite physical
        // sides. Near a wall try the tangent, then the other side, then wait.
        // Only move the requester here, after normal right-of-way checks.
        private bool Sidestep(Actor a, Actor obstacle, int dx, int dz, int step)
        {
            if(a.avoidUntil<=Tick)
            {
                int side=1;
                if(obstacle!=null)
                {
                    int cross=dx*(obstacle.z-a.z)-dz*(obstacle.x-a.x);
                    if(Math.Abs(cross)>step*24)side=cross<0?1:-1;
                }
                a.avoidSide=side;
                a.avoidUntil=Tick+18;
            }
            for(int i=0;i<2;i++)
            {
                int side=i==0 ? a.avoidSide : -a.avoidSide;
                int x=-dz*side, z=dx*side;
                if (obstacle!=null)
                {
                    int vx=obstacle.x-a.x, vz=obstacle.z-a.z;
                    // Follow the outside of a disc. A unit directly behind a
                    // stopped column must be able to move a little backwards.
                    if (vx*dx+vz*dz>0)
                        CapVelocity(-vz*side,vx*side,step,out x,out z);
                }
                CapVelocity(x*2+dx,z*2+dz,step,out int sx,out int sz);
                if(TryDrive(a,sx,sz,out Actor first) || TryDrive(a,x,z,out Actor second))
                {
                    if(i!=0) { a.avoidSide=side; a.avoidUntil=Tick+18; }
                    return true;
                }
                // If a soldier wedged against a wall cannot move, request a
                // gap from the other shoulder. A first-hit collision query
                // alone would keep asking the same pinned soldier forever.
                if(UsesManeuvers && a.autoGather && a.stuck>=8 &&
                    (first!=null && first!=obstacle && YieldToVehicle(a,first,dx,dz) ||
                     second!=null && second!=obstacle && second!=first && YieldToVehicle(a,second,dx,dz)))
                    return true;
            }
            return false;
        }

        private int TrafficSpeed(Actor a,bool applyInjury=true)
        {
            int step=a.d.step;
            if(players[a.owner].tech==2)step+=step*15/100;
            if(applyInjury && UsesFieldDamage && FieldDamage.Limping(a.kind,a.hp,a.d.hp))step=step*3/5;
            return step;
        }

        private bool MoveInTraffic(Actor a,int tx,int tz,int tolerance,bool formation)
        {
            int step=TrafficSpeed(a);
            if(formation)
            {
                int sx=a.order.slotX, sz=a.order.slotZ;
                int fan=Math.Max(7*U,Math.Abs(sx)+Math.Abs(sz)+3*U);
                if(a.slotActive || a.order.gap>=196 || Dist(tx-a.x,tz-a.z)<fan*fan)
                {
                    a.slotActive=true;
                    tx=Clamp(tx+sx,0,(width-1)*U);
                    tz=Clamp(tz+sz,0,(Map.height-1)*U);
                }
                if(a.order.gap>U)tolerance=U/8;
            }
            int range=Dist(tx-a.x,tz-a.z);
            if(range<=tolerance*tolerance)return true;
            a.intentX=tx-a.x; a.intentZ=tz-a.z;
            if(a.retryTick>Tick)return false;
            if((a.pathLeft>0 || a.yieldTo!=0) && FollowBypass(a,step))return false;
            int route=TrafficWaypoint(a,tx,tz,out int dx,out int dz);
            if(route==-2){ ++DeferredRoutes; ++a.routeWait; return false; }
            a.routeWait=0;
            if(route<=0)
            {
                // The closest reachable lane node may still be outside the apron.
                if(route==0 && DelayedHauler(a) && PlanBypass(a,tx,tz,null) && FollowBypass(a,step))return false;
                if(a.autoGather){a.dockId=0; a.dockRetry=Tick+8; a.retryTick=Tick+5;}
                if(route==-1)++Deadlocks; // -3 reuses a static miss without another search.
                return true;
            }
            if (a.progressTick==0 || a.bestRange-range>U*U/3)
            {
                a.progressTick=Tick; a.bestRange=range;
            }
            if(Tick-a.progressTick>48 && Dist(a.x-a.stallOriginX,a.z-a.stallOriginZ)>Dist(2*U,0))
            {
                a.progressTick=Tick; a.stallOriginX=a.x; a.stallOriginZ=a.z;
            }
            if(Tick-a.progressTick>64)
            {
                a.steerTick=0; a.avoidUntil=0;
                a.stallOriginX=a.x; a.stallOriginZ=a.z; a.progressTick=Tick;
                if(a.stuck>0 && PlanBypass(a,tx,tz,null) && FollowBypass(a,step))return false;
                if(a.autoGather){a.dockId=0; a.dockRetry=Tick+17; return false;}
                if(formation && range<=Dist(Math.Max(3*U, a.bodyRadius*3),0) &&
                    (!Marching(a) || !RoomAt(a.kind,tx,tz,a) && !ClearingFootSlot(a,tx,tz)))return true;
            }
            CapVelocity(dx,dz,step,out int mx,out int mz);
            if(TryDrive(a,mx,mz,out Actor other))
            {a.stuck=0;return false;}
            a.steerTick=0;
            ++a.stuck;
            if(UsesManeuvers && formation && a.order.op==Op.Move && other!=null && other.autoGather &&
                a.bodyRadius==Half && range<=Dist(2*U,0) && a.owner==other.owner)return true;
            if(UsesManeuvers && other!=null && RequestPassage(a,other,mx,mz))return false;
            if(other!=null && PassOnFoot(a,other,step))return false;
            // A neighbour can block the next step while leaving the assigned
            // slot clear. Keep steering in that case.
            if(!a.autoGather && formation && other!=null && range<=Dist(a.bodyRadius+other.bodyRadius+step,0)
                && other.order.op==Op.None && !other.autoGather &&
                (!UsesManeuvers || !a.d.air && !Marching(a) || Dist(tx-other.x,tz-other.z)<Dist(a.bodyRadius+other.bodyRadius,0) &&
                 !ClearingFootSlot(a,tx,tz)))return true;
            // Queue behind a departing vehicle instead of weaving continuously.
            if(other!=null && a.stuck<=3 &&
                (other.x-other.stepStartX)*mx+(other.z-other.stepStartZ)*mz>0) return false;
            // Two loaded haulers can meet slightly off-centre at a tight bend.
            // Align a single axis first without reducing either hull's clearance.
            if(other==null || DelayedHauler(a) && other.autoGather && a.owner==other.owner &&
                a.unloading && other.unloading && mx!=0 && mz!=0 && Math.Min(Math.Abs(dx),Math.Abs(dz))<=Half)
            {
                Actor horiz=null,vert=null;
                if(mx!=0 && TryDrive(a,mx,0,out horiz) || mz!=0 && TryDrive(a,0,mz,out vert))return false;
                // A diagonal may hit the road edge first. Don't lose the
                // actual vehicle met on the remaining axis of a narrow lane.
                if(other==null && Marching(a))
                {
                    if(horiz!=null && RequestPassage(a,horiz,mx,0) ||
                       vert!=null && RequestPassage(a,vert,0,mz))return false;
                    other=horiz??vert;
                }
                if(other==null && UsesManeuvers && a.autoGather && Tick-a.lastCellTick>=2*Hz &&
                    (horiz!=null && CanClearHaulLane(a,horiz) && YieldToVehicle(a,horiz,mx,0) ||
                     vert!=null && CanClearHaulLane(a,vert) && YieldToVehicle(a,vert,0,mz)))return false;
            }
            if(CenterStalledHauler(a,step))return false;
            if((a.stuck>=2 || Tick-a.progressTick>=6) && PlanBypass(a,tx,tz,other) &&
                FollowBypass(a,step))return false;
            // The local search has no route yet. Stop orbiting a friendly
            // obstruction and retry with staggered timing as the lane changes.
            if(other!=null && Marching(a) && other.owner==a.owner && (other.idle || Tick-a.progressTick>=Hz))
            {
                if(a.stuck>1)a.retryTick=Tick+Hz/4+(a.id&3);
                return false;
            }
            if(Sidestep(a,other,mx,mz,step))return false;
            if(a.stuck>4)a.retryTick=Tick+2+(a.id&1);
            if(a.autoGather && a.stuck>=13){ a.dockId=0; a.dockRetry=Tick+18; a.stuck=0; }
            else if(a.stuck>=40 && formation)
            {
                if(range<=Dist(3*U,0) && (!Marching(a) || !RoomAt(a.kind,tx,tz,a) && !ClearingFootSlot(a,tx,tz)))
                {a.stuck=0;return true;}
                a.retryTick=Tick+5+(a.id&3);
            }
            return false;
        }

        private bool CenterStalledHauler(Actor a,int step)
        {
            if(!UsesManeuvers || !a.autoGather || a.stuck<2 ||
                Tick-a.motionTick<2*Hz || Tick-a.lastCellTick<3*Hz)return false;
            // Recentre on the last clear lane node. A small offset at a bend
            // can trap oncoming traffic in a pocket without space to turn.
            int dx=Cell(a.x-Half)*U+Half-a.x, dz=Cell(a.z-Half)*U+Half-a.z;
            if(dx==0 && dz==0)return false;
            CapVelocity(dx,dz,step,out int mx,out int mz);
            if(SolidClear(a.x+dx,a.z+dz,U) && Blocker(a,a.x+dx,a.z+dz,U,false)==null &&
                TryDrive(a,mx,mz,out _))return true;
            // At a right-angle bend the diagonal may touch the wall.
            if(dx==0 || dz==0)return false;
            if(TryDrive(a,Clamp(dx,-step,step),0,out _) || TryDrive(a,0,Clamp(dz,-step,step),out _))return true;
            // When a round hull rests against both a vehicle and the
            // corner of a wall, a tangent can fit where neither axis does.
            if(Tick-a.motionTick<4*Hz)return false;
            CapVelocity(Math.Sign(dx)*step,Math.Sign(dz)*step,step,out int sx,out int sz);
            return TryDrive(a,sx,sz,out _);
        }

        private bool DelayedHauler(Actor a) =>
            UsesManeuvers && a.autoGather && Tick-Math.Max(0,a.lastAction)>30*Hz;

        private bool OnApron(Actor a, Actor site)
        {
            int edge=site.d.size*Half;
            int dx=Math.Max(0,Math.Abs(a.x-site.x)-edge), dz=Math.Max(0,Math.Abs(a.z-site.z)-edge);
            // A stationary truck can extend its transfer arm half a tile.
            // This resolves a pinned worker with no legal room to sidestep
            // at the wall. The normal docking target and hull stay unchanged.
            int range=Dist(dx,dz);
            if(range<=Dist(a.bodyRadius+24,0))return true;
            if(!UsesManeuvers || !a.autoGather || a.stuck<4 || range>Dist(a.bodyRadius+Half,0))return false;
            // The extension fits inside a single apron cell. Require that
            // cell to be open, including at building and terrain corners.
            int n=site.d.size/2;
            int x=site.cx+(dx==0 ? Clamp(a.cx-site.cx,-n,n) : Math.Sign(a.x-site.x)*(n+1));
            int z=site.cz+(dz==0 ? Clamp(a.cz-site.cz,-n,n) : Math.Sign(a.z-site.z)*(n+1));
            return Map.Inside(x,z) && Pass(z*width+x);
        }

        // Reserve and release during a step by reading the live actor fields.
        // Build the roster once, lazily, rather than scanning every soldier
        // on the map for every possible service position. Newly produced
        // trucks cannot act or reserve a berth until the next step.
        private List<Actor> ReservationRoster()
        {
            if(!UsesManeuvers)return live;
            if(dockWorkerTick==Tick)return dockWorkers;
            dockWorkerTick=Tick;
            dockWorkers.Clear();
            for(int i=0;i<live.Count;i++)
                if(live[i].kind==Kind.Harvester)dockWorkers.Add(live[i]);
            return dockWorkers;
        }

        // Allocate a reachable work position on the perimeter, not the centre
        // of an ore pile. Opposing teams never learn the contents of this list.
        private void ApproachDock(Actor a,Actor site)
        {
            int edge=site.d.size*Half, reach=edge+a.bodyRadius;
            bool reserve=a.dockId!=site.id || a.dockEpoch!=wallEpoch;
            // A long bypass can become obsolete as soon as the other truck
            // pulls away. Sample a much shorter *clear* approach, staggered
            // across eight ticks. Never cut short a negotiated passing bay.
            bool shorten=UsesManeuvers && !reserve && a.pathLeft>=8 && a.yieldTo==0 &&
                ((Tick+a.id)&7)==0 && Dist(a,site)<=Dist(12*U,0);
            if(reserve || shorten)
            {
                var workers=ReservationRoster();
                int best=shorten ? Dist(Math.Min(10,a.pathLeft-3)*U,0) : int.MaxValue, bx=0, bz=0;
                int ux=a.x-site.x, uz=a.z-site.z;
                int n=site.d.size/2;
                bool flip=site.z>width*Half || site.z==width*Half && site.x>width*Half;
                for(int k=0;k<4;k++)
                for(int j=-n;j<=n;j++)
                {
                    int s=flip?-1:1;
                    int off=j*U*s, sign=(k<2?s:-s);
                    int x=site.x+((k&1)==0?off:reach*sign);
                    int z=site.z+((k&1)==0?reach*sign:off);
                    int price=Dist(x-a.x,z-a.z);
                    if (price>=best || !SolidClear(x,z,a.bodyRadius))continue;
                    Actor parked=Blocker(a,x,z,a.bodyRadius,false);
                    if (shorten && (parked!=null || !CanLeaveApron(a,x,z,false)))continue;
                    if (parked!=null && (!UsesManeuvers || !CanYield(a,parked)))price+=Dist(6*U,0);
                    if (a.dockRetry>Tick && a.dockX==x && a.dockZ==z)price+=Dist(7*U,0);
                    if(price>=best)continue;
                    for(int i=0;i<workers.Count;i++)
                    {
                        var b=workers[i];
                        if (b==a || b.dockId!=site.id || !b.autoGather || !b.alive)continue;
                        if(Dist(b.dockX-x,b.dockZ-z)<4*U*U){price+=Dist(8*U,0);break;}
                    }
                    if(price>=best)continue;
                    // A blocked service lane can still have an open berth on
                    // the other side. Prefer a direct approach to a long detour.
                    if(!shorten && Dist(ux,uz)<Dist(12*U,0) && !ClearLine(a.x,a.z,x-a.x,z-a.z,a.bodyRadius))
                        price+=Dist(4*U,0);
                    if(price>=best)continue;
                    best=price; bx=x; bz=z;
                }
                if(bx!=0)
                {
                    a.pathLeft=a.yieldTo=0;
                    a.dockId=site.id; a.dockX=bx; a.dockZ=bz; a.dockEpoch=wallEpoch;
                    a.progressTick=Tick; a.bestRange=Dist(a.x-bx,a.z-bz);
                    a.stallOriginX=a.x; a.stallOriginZ=a.z;
                    a.steerTick=0; a.avoidUntil=0;
                }
                else if(reserve)
                {
                    // Occupied bays only cost more. A completely empty list here
                    // means terrain or buildings block every service position.
                    if(UsesManeuvers && a.unloading && (site.kind==Kind.Core || site.kind==Kind.Depot))
                        site.noBerthEpoch=wallEpoch;
                    a.retryTick=Tick+12;
                    return;
                }
            }
            if(MoveInTraffic(a,a.dockX,a.dockZ,2,false) && !OnApron(a,site))
            {a.dockId=0; a.dockRetry=Tick+30;}
            // An unreachable remembered mine may outlive a nearby refill.
            // Reassign only empty automatic trips with no queued work.
            if(UsesManeuvers && a.autoGather && !a.unloading && a.cargo==0 &&
                !a.order.fixedMine && a.orderCount==0 && site.kind==Kind.Ore && Tick-a.lastAction>4*Hz)
            {
                if(a.dockId==0)
                {
                    var preferred=SelectServiceLane(a);
                    if(preferred!=null && preferred.id!=site.id)SetHarvest(a,preferred);
                    else if(a.retryTick>Tick)a.retryTick=Tick+Hz;
                }
                // A renewed pit can be far closer than the one assigned during
                // a shortage. Stagger checks, honour passing bays and require a
                // saving of both four tiles and one quarter of the journey.
                else if(a.yieldTo==0 && Tick-a.lastAction>8*Hz && (Tick+a.id)%(2*Hz)==0 &&
                        (a.stuck>0 || a.pathLeft>0 || Tick-a.progressTick>Hz))
                {
                    int far=Octile(a.x-site.x,a.z-site.z);
                    if(far<=40*U)return;
                    var near=NearestMine(a);
                    if(near==null || near==site || !Visible(a.owner,near))return;
                    int close=Octile(a.x-near.x,a.z-near.z);
                    if(close+40*U<=far && close*4<=far*3)SetHarvest(a,near);
                }
            }
        }

        // A unit must fit on the exit and have a clear approach from the pad.
        // When every exit is occupied the paid job waits, retaining its cost.
        private int TrafficExit(Actor producer,Kind kind)
        {
            if (kind==Kind.Rotor && UsesAirOps)
            {
                // A helicopter waiting for orders must leave both diagonal lanes clear.
                int side=producer.cx<width/2?1:-1;
                for(int ring=5;ring<=10;++ring)
                for(int j=0;j<=ring*2;++j)
                for(int i=0;i<4;++i)
                {
                    int t=(j%2==0?1:-1)*((j+1)/2);
                    int x=producer.cx+side*(i==0?ring:i==1?-ring:t);
                    int z=producer.cz+side*(i==2?ring:i==3?-ring:t);
                    if(SafeLoiter(producer.owner,kind,x*U,z*U))return z*width+x;
                }
                return -1;
            }
            if (Catalog.Get(kind).air) return ClearCell(kind,producer.cx,producer.cz,9);
            int r = producer.d.size/2+(CollisionRules.Radius(kind)>Half ? 2:1);
            int tx=Cell(producer.rallyX), tz=Cell(producer.rallyZ);
            bool flip=producer.z>width*Half || producer.z==width*Half && producer.x>width*Half;
            if(kind==Kind.Harvester && producer.rallyTarget==0 && producer.x==producer.rallyX && producer.z==producer.rallyZ)
            {
                var mine=SelectServiceLane(producer);
                if(mine!=null){tx=mine.cx;tz=mine.cz;}
            }
            int best=-1, score=int.MaxValue;
            for(int j=-r;j<=r;j++)
            for(int i=-r;i<=r;i++)
            {
                if(Math.Abs(i)!=r && Math.Abs(j)!=r)continue;
                int x=producer.cx+(flip?-i:i), z=producer.cz+(flip?-j:j);
                int d=Dist(tx-x,tz-z);
                if(d>=score || !RoomAt(kind,x*U,z*U) || !LeadsOut(producer,z*width+x))continue;
                best=z*width+x; score=d;
            }
            return best;
        }
    }
}
