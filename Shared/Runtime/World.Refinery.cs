using System;

namespace Tide.Sim
{
    // Two marked bays on each loading face. Truck centres are one hull
    // radius from the wall, with the tailgate against the hopper.
    public static class RefinerySlots
    {
        public const int Count = 4, UnloadTicks = 2 * World.Hz;
        public const float Offset = 2.5f;
        public static int Side(int i) => (i & 1) == 0 ? -1 : 1;
        public static int Facing(int i) => i < 2 ? 1 : -1;
    }

    public sealed partial class World
    {
        private static bool OwnRefinery(Actor truck, Actor plant) =>
            plant != null && plant.kind == Kind.Depot && plant.owner == truck.owner && plant.ready && plant.alive;

        private static bool InBay(Actor truck, Actor plant) =>
            truck.x == truck.dockX && truck.z == truck.dockZ &&
            Math.Abs(truck.x - plant.x) == U && Math.Abs(truck.z - plant.z) == RefinerySlots.Offset * U;

        // Once a load has waited much longer than a normal shuttle trip,
        // prefer it over a fresh one. The last scoop's tick survives route
        // retries, while the one-second margin keeps neighbouring trucks stable.
        private bool WaitingLonger(Actor truck,Actor other) =>
            UsesLogistics && truck.unloading && truck.autoGather && truck.owner==other.owner &&
            other.autoGather && Tick-truck.lastAction>=12*Hz &&
            (!other.unloading || other.lastAction-truck.lastAction>=Hz);

        // Only a loaded, actively returning truck can hold a bay. Compare
        // physical positions too, since two facing plants may share a road.
        private bool BayTaken(Actor truck, int x, int z, bool claim = false)
        {
            var workers = ReservationRoster();
            for (int i = 0; i < workers.Count; ++i)
            {
                var other = workers[i];
                if (other == truck || !other.alive || !other.autoGather || !other.unloading ||
                    other.dockId == 0 || other.owner != truck.owner) continue;
                if (Dist(x - other.dockX, z - other.dockZ) >= 4 * U * U) continue;
                // A distant reservation must not make the truck already at
                // the inlet wait across the entrance. Never preempt a truck
                // that is aligning, tipping or already close to its own bay.
                int here=Dist(x-truck.x,z-truck.z), there=Dist(other.x-other.dockX,other.z-other.dockZ);
                if (other.tipStart!=0 || there<=Dist(2*U,0)) return true;
                // At a single open bay the nearest loaded truck can be
                // outside the pad and still block the only route into it.
                // Require a stalled reservation and a full hull radius lead.
                if (WaitingLonger(other,truck) && Tick-other.lastCellTick<2*Hz) return true;
                bool priority=WaitingLonger(truck,other) && here<=Dist(16*U,0) &&
                    there>Dist(4*U,0) && (here<=there || Tick-other.lastCellTick>=Hz);
                if (!priority && here>Dist(U+Half,0) && (!UsesLogistics || here>Dist(3*U,0) ||
                    Tick-other.lastCellTick<Hz || there<=Dist(4*U,0))) return true;
                if (claim)
                {
                    other.dockId=0;
                    if(UsesLogistics)other.pathLeft=other.yieldTo=other.steerTick=0;
                }
            }
            return false;
        }

        private Actor ReserveBay(Actor truck)
        {
            int best = int.MaxValue, bx = 0, bz = 0;
            Actor chosen = null;
            var previous = graph;
            graph = laneGraph;
            try
            {
                int origin = -1;
                for (int k = 0; k < structures.Count; ++k)
                {
                    var plant = structures[k];
                    if (!OwnRefinery(truck, plant)) continue;
                    for (int j = 0; j < RefinerySlots.Count; ++j)
                    {
                        // Opposite seats break equal-cost ties symmetrically.
                        int i = plant.z > width * Half ? 3 - j : j;
                        int x = plant.x + RefinerySlots.Side(i) * U;
                        int z = plant.z + RefinerySlots.Facing(i) * (int)(RefinerySlots.Offset * U);
                        int dx = x - truck.x, dz = z - truck.z;
                        int price = Octile(dx, dz);
                        if (price >= best || !SolidClear(x, z, U) || BayTaken(truck, x, z)) continue;
                        if (truck.reconsiderAt > Tick && truck.rejectedDepot == plant.id)
                        {
                            bool sameBay=x==truck.dockX && z==truck.dockZ;
                            int penalty=UsesOperations ? (sameBay ? 10 : 3) : (sameBay ? 200 : 60);
                            price+=penalty*U;
                        }
                        var obstacle = Blocker(truck, x, z, U, false);
                        if (obstacle != null && !CanYield(truck, obstacle))
                        {
                            // A partner taking the next load will clear the gate.
                            // Going around the plant costs far more than waiting.
                            price += UsesOperations && obstacle.autoGather && obstacle.owner==truck.owner ? 3*U : 120*U;
                        }
                        if (price >= best) continue;
                        // A slot straddles two adjacent lane nodes. A route to
                        // some other point on the perimeter is insufficient.
                        if (price >= 100 * U || !ClearLine(truck.x, truck.z, dx, dz, U))
                        {
                            if (origin < 0)
                            {
                                RefreshSectors();
                                origin = RouteNode(truck.x, truck.z, Half, 2, -1);
                            }
                            int right = (z - Half) / U * width + x / U;
                            if (origin < 0 || Portal(right, origin) < 0 && Portal(right - 1, origin) < 0) continue;
                            price += 50 * U;
                        }
                        if (price >= best) continue;
                        best = price; bx = x; bz = z; chosen = plant;
                    }
                }
            }
            finally { graph = previous; }
            if (chosen == null || BayTaken(truck, bx, bz, true)) return null;
            if (truck.dockId == chosen.id && truck.dockEpoch == wallEpoch &&
                truck.dockX == bx && truck.dockZ == bz) return chosen;
            truck.dockId = chosen.id; truck.dockEpoch = wallEpoch;
            truck.dockX = bx; truck.dockZ = bz;
            truck.stallOriginX = truck.x; truck.stallOriginZ = truck.z;
            truck.progressTick = Tick; truck.bestRange = Dist(bx - truck.x, bz - truck.z);
            truck.pathLeft = truck.yieldTo = truck.steerTick = truck.avoidUntil = truck.stuck = 0;
            return chosen;
        }

        // A move formation can finish beside the hoppers, but should not
        // park in their four docking pads and short approaches. Only walking
        // troops and harvesters use this, never a queued waypoint or Hold.
        private bool ReserveInlets(int owner, int x, int z,bool wide)
        {
            if (workshops[owner,(int)Kind.Depot]==0) return false;
            // A parked harvester occupies two lanes. Keep the outside
            // turning lane available too, before assigning its move slot.
            int span=wide?3:2;
            foreach (var plant in structures)
            {
                if (plant.kind!=Kind.Depot || plant.owner!=owner || !plant.alive || !plant.ready) continue;
                for (int dz=-5; dz<=5; dz++)
                {
                    if (Math.Abs(dz)<2) continue;
                    for (int dx=-span; dx<=span; dx++)
                        if (Map.Inside(plant.cx+dx,plant.cz+dz))
                            reserved[(plant.cz+dz)*width+plant.cx+dx]=token;
                }
            }
            return Map.Inside(Cell(x),Cell(z)) && reserved[Cell(z)*width+Cell(x)]==token;
        }

        // A 3x3 plant stamps all nine footprint cells. Sample one cell
        // per block to bound the lookup independently of total army size.
        private Actor InletNear(Actor worker)
        {
            var plant=Get(worker.dockId);
            if (OwnRefinery(worker,plant)) return plant;
            int best=36*U*U;
            plant=null;
            for (int z=worker.cz-5; z<=worker.cz+5; z+=3)
            for (int x=worker.cx-5; x<=worker.cx+5; x+=3)
            {
                if (!Map.Inside(x,z)) continue;
                var site=Get(footprint[z*width+x]);
                if (!OwnRefinery(worker,site)) continue;
                int d=Dist(worker,site);
                if (d>best || d==best && (plant==null || site.id>=plant.id)) continue;
                plant=site;
                best=d;
            }
            return plant;
        }

        // Let idle infantry step off the two active loading lanes in advance.
        private void ClearOreLane(Actor worker, Actor site)
        {
            if (site==null) return;
            int facing = Math.Sign(worker.z - site.z);
            if (facing == 0 || Math.Abs(worker.x - site.x) > 4*U || Math.Abs(worker.z-site.z)>5*U) return;
            int cx = site.cx, cz = site.cz + 3 * facing;
            for(int x=Math.Max(0,cx-2);x<=Math.Min(width-1,cx+2);x++)
            for(int z=Math.Max(0,cz-2);z<=Math.Min(Map.height-1,cz+2);z++)
            for(Actor unit=bodies[z*width+x],next;unit!=null;unit=next)
            {
                next=unit.bodyNext;
                if(!unit.alive || unit.motionTick==Tick || !CollisionRules.IsFoot(unit.kind) || !CanClearMarch(worker,unit)) continue;
                // A truck at the mine face may just have asked the soldier
                // to yield the other way. Let the actual contact clear first.
                if(UsesLogistics && unit.retryTick>Tick)continue;
                int dz=(unit.z-site.z)*facing;
                if (dz<U || dz>5*U || Math.Abs(unit.x-site.x)>=2*U+Half) continue;
                int sx=unit.x>=site.x?1:-1;
                int speed=TrafficSpeed(unit);
                if(dz<=3*U && !SolidClear(unit.x+speed*sx,unit.z,unit.bodyRadius))
                {
                    // Align exactly with a one-tile gap beside the wall.
                    int align=2*U-Math.Abs(unit.x-site.x);
                    if(align>0 && align<=speed && ShiftRank(worker,unit,sx,0,align))continue;
                    if(ShiftRank(worker,unit,0,-facing,speed))continue;
                }
                if (!ShiftRank(worker,unit,sx,0,speed) &&
                    !ShiftRank(worker,unit,sx,-facing,speed) &&
                    !ShiftRank(worker,unit,sx,facing,speed) &&
                    !ShiftRank(worker,unit,0,facing,speed))
                    ShiftRank(worker,unit,0,-facing,speed);
            }
        }

        // A walker crossing the loading face can be trapped against the
        // wall by two incoming hulls. The driver ahead of the pedestrian
        // backs up at normal speed, keeping the bay for the same delivery.
        private bool GiveCrossingSpace(Actor truck,Actor walker)
        {
            if(!truck.autoGather || !truck.unloading || truck.tipStart!=0 || truck.dockId==0 ||
                truck.motionTick==Tick || walker.motionTick==Tick || !CanYield(truck,walker) || walker.order.op!=Op.Move ||
                (truck.x-walker.x)*walker.intentX<=0 || Math.Abs(walker.intentX)<=Half)return false;
            var plant=Get(truck.dockId);
            if(!OwnRefinery(truck,plant))return false;
            int side=Math.Sign(truck.dockZ-plant.z);
            if((truck.z-plant.z)*side<2*U || (truck.z-plant.z)*side>4*U ||
                (truck.z-walker.z)*side<0 || Math.Abs(walker.x-plant.x)>2*U+Half ||
                !TryDrive(truck,0,side*TrafficSpeed(truck),out _))return false;
            truck.steerTick=truck.pathLeft=truck.yieldTo=0;
            truck.retryTick=Tick+Hz/4;
            walker.retryTick=0;
            return true;
        }

        // The only path to the credit transaction in current matches.
        // Neither the mine apron nor a bypass waypoint constitutes arrival.
        private bool FinishDelivery(Actor truck)
        {
            var plant = Get(truck.dockId);
            if (OwnRefinery(truck, plant) && InBay(truck, plant))
            {
                if (truck.tipStart == 0) truck.tipStart = Tick;
                if (Tick - truck.tipStart < RefinerySlots.UnloadTicks) return false;
                truck.dockId = truck.tipStart = truck.rejectedDepot = truck.reconsiderAt = 0;
                truck.pathLeft = truck.yieldTo = truck.retryTick = 0;
                return true;
            }
            truck.tipStart = 0;
            if (Tick < truck.retryTick) return false;
            // Recheck when passing a free entrance on the way around a plant.
            bool nearGate = (Tick + truck.id) % 8 == 0 && truck.yieldTo == 0 &&
                OwnRefinery(truck, plant) && Dist(truck, plant) <= Dist(4 * U, 0) &&
                Dist(truck.x - truck.dockX, truck.z - truck.dockZ) > Dist(2 * U, 0);
            if (!OwnRefinery(truck, plant) || truck.dockEpoch != wallEpoch || nearGate)
            {
                plant = ReserveBay(truck);
                if (plant == null)
                {
                    truck.dockId = 0;
                    // Remain under the original harvest order, even through
                    // demolition and construction of a replacement plant.
                    truck.retryTick = Tick + Hz / 2 + (truck.id & 3);
                    return false;
                }
            }
            MoveInTraffic(truck, truck.dockX, truck.dockZ, 0, false);
            if (truck.dockId == 0)
            {
                truck.rejectedDepot = plant.id;
                truck.reconsiderAt = Tick + 3 * Hz;
            }
            return false;
        }
    }
}
