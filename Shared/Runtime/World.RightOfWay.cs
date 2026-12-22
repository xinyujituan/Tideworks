using System;
using System.Collections.Generic;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // Issue constructs slots in row order. Keep neighbours on the same
        // side of a foot formation instead of crossing ranks in selection ID
        // order. Reuse the scratch space and leave the recorded command intact.
        private Actor[] footRanks=Array.Empty<Actor>();
        private static readonly IComparer<Actor> byRow =
            Comparer<Actor>.Create((a,b)=>
                a.z!=b.z?a.z.CompareTo(b.z):a.x!=b.x?a.x.CompareTo(b.x):a.id.CompareTo(b.id));
        private static readonly IComparer<Actor> byColumn =
            Comparer<Actor>.Create((a,b)=>
                a.x!=b.x?a.x.CompareTo(b.x):byRow.Compare(a,b));
        private void RankInfantry(int[] ids,int count,int columns)
        {
            if(footRanks.Length<count)footRanks=new Actor[Math.Max(count,Catalog.UnitLimit)];
            int n=0;
            foreach(int id in ids)
            {
                var a=Get(id);
                if(a!=null)footRanks[n++]=a;
            }
            Array.Sort(footRanks,0,count,byRow);
            for(int start=0;start<count;start+=columns)
                Array.Sort(footRanks,start,Math.Min(count-start,columns),byColumn);
            // A long line turning into a block can otherwise fold back on
            // itself. Exchange neighbours only if the sum of squared travel
            // decreases. Doubled column coordinates include a short last row.
            for(int row=0;row+columns<count;row+=columns)
            {
                int next=row+columns, width=Math.Min(count-next,columns);
                for(int i=0;i<columns;i++)
                for(int j=0;j<width;j++)
                {
                    Actor a=footRanks[row+i], b=footRanks[next+j];
                    if((b.x-a.x)*(2*(j-i)+columns-width)+2*(b.z-a.z)>=0)continue;
                    footRanks[row+i]=b;
                    footRanks[next+j]=a;
                }
                Array.Sort(footRanks,row,columns,byColumn);
                Array.Sort(footRanks,next,width,byColumn);
            }
        }

        // Bounded first-edge / approach sweep against nearby body bins.
        // Invoked only after a truck or marcher encounters an obstruction.
        private bool CanLeaveApron(Actor a,int x,int z,bool allowYield=true)
        {
            int dx=x-a.x,dz=z-a.z;
            int d2=Dist(dx,dz);
            if(d2==0 || !ClearLine(a.x,a.z,dx,dz,a.bodyRadius))return false;
            int pad=a.bodyRadius+GroundMax;
            int left=Math.Max(0,Cell(Math.Min(a.x,x)-pad+1)),right=Math.Min(width-1,Cell(Math.Max(a.x,x)+pad-1));
            int low=Math.Max(0,Cell(Math.Min(a.z,z)-pad+1)),high=Math.Min(Map.height-1,Cell(Math.Max(a.z,z)+pad-1));
            for(int row=low*width;row<=high*width;row+=width)
            for(int k=row+left;k<=row+right;++k)
            for(Actor b=bodies[k];b!=null;b=b.bodyNext)
            {
                if(b==a || b.d.air || !b.alive || allowYield && CanYield(a,b))continue;
                int qx=b.x-a.x,qz=b.z-a.z,dot=qx*dx+qz*dz;
                if(dot<=0 || dot>=d2)continue; // endpoints already checked
                long cross=qx*dz-qz*dx;
                long radius=a.bodyRadius+b.bodyRadius;
                if(cross*cross<radius*radius*d2)return false;
            }
            return true;
        }

        // A tank must actually be driving towards the soldier. A grazing
        // contact, reversing into a passing bay, or a cancelled probe cannot
        // inflict damage. Attack orders retain their normal stand-off range.
        private bool CanOverrun(Actor tank, Actor soldier, int dx, int dz)
        {
            if(!CollisionRules.IsFoot(soldier.kind) || soldier.owner<0 || Friend(tank.owner,soldier.owner))return false;
            int x=soldier.x-tank.x, z=soldier.z-tank.z;
            int offset=x*dz-z*dx;
            return x*dx+z*dz>0 && dx*tank.intentX+dz*tank.intentZ>0 &&
                offset*offset<=U*U*Dist(dx,dz);
        }

        private bool RunOver(Actor tank, Actor first, int x, int z, int dx, int dz)
        {
            if(!CanOverrun(tank,first,dx,dz))return false;
            // Test every occupant of this NEW footprint before committing
            // any casualty. A parked truck or ally cancels the entire step.
            int reach=tank.bodyRadius+GroundMax;
            int left=Math.Max(0,Cell(x-reach+1)), right=Math.Min(width-1,Cell(x+reach-1));
            int low=Math.Max(0,Cell(z-reach+1)), high=Math.Min(Map.height-1,Cell(z+reach-1));
            for(int row=low*width;row<=high*width;row+=width)
            for(int k=row+left;k<=row+right;++k)
            for(Actor b=bodies[k];b!=null;b=b.bodyNext)
            {
                if(b==first || b==tank || b.d.air || !b.alive)continue;
                int size=tank.bodyRadius+b.bodyRadius;
                if(Dist(x-b.x,z-b.z)<size*size && !CanOverrun(tank,b,dx,dz))return false;
            }
            // Remove unlinks from the live traffic grid. The frozen combat
            // list retains the dead ID until regular end-of-tick compaction.
            Actor victim=first;
            do
            {
                if(UsesVeterancy)tank.pendingExperience+=Math.Max(0,victim.hp-victim.pendingDamage);
                Damage+=victim.hp;
                lastEconomyChange=Tick;
                victim.damageFrom=tank.owner;
                victim.lastHit=Tick;
                Remove(victim,true);
                victim=Blocker(tank,x,z,tank.bodyRadius,false);
            }while(victim!=null);
            return true;
        }

        // Existing vehicle/infantry priority, also used to price ore approaches.
        private static bool CanYield(Actor car, Actor foot) =>
            car.owner==foot.owner && CollisionRules.IsFoot(foot.kind) &&
            (foot.order.op==Op.None || foot.order.op==Op.Move) && foot.victim==0;

        // Help an active hauler open the lane only if a friendly vehicle
        // or an advancing infantryman has actually stopped. Never change
        // a guard, attack target, queued waypoint, passenger or another army.
        private bool CanClearHaulLane(Actor car, Actor unit)
        {
            if(!UsesManeuvers || !car.autoGather || car.owner!=unit.owner || unit.d.air ||
                unit.orderCount!=0 || unit.victim!=0)return false;
            // A loaded truck waiting for a bay must leave its approach free.
            // An empty departing truck can make space in the last three
            // tiles, where an arriving truck has no room to turn. Keep
            // the actual payment frame stationary at the pad.
            if(unit.kind==Kind.Harvester)return UsesLogistics && car.unloading && car.dockId!=0 &&
                unit.autoGather && unit.tipStart==0 && unit.lastAction!=Tick && (unit.unloading && unit.dockId==0 ||
                    unit.cargo==0 && car.stuck>=2 && (WaitingLonger(car,unit) ||
                        Dist(car.x-car.dockX,car.z-car.dockZ)<=Dist(3*U,0)));
            return (unit.order.op==Op.None || unit.order.op==Op.AttackMove) &&
                Tick-unit.lastHit>2*Hz && Tick-Math.Max(0,car.lastAction)>10*Hz &&
                (car.stuck>0 || car.pathBlocked>0) &&
                (Tick-unit.lastCellTick>=Hz || unit.retryTick>Tick);
        }

        // Fresh infantry walking to a rally also need a lane. Never turn a
        // boarding approach or pursuit of a live target into a shove.
        private bool Marching(Actor a) => marchYield && !a.d.air && a.victim==0 &&
            (a.order.gap>0 || UsesLogistics && a.bodyRadius==Half && a.order.op==Op.AttackMove) &&
            (a.order.op==Op.Move || a.order.op==Op.AttackMove || a.order.op==Op.Patrol || a.order.op==Op.Retreat);

        private int MarchGoal(Order order)=>1+order.x+order.z*((width-1)*U+1);

        private bool CanClearMarch(Actor mover,Actor unit) =>
            mover.owner==unit.owner && unit.idle && !unit.d.air && unit.d.step>0 && unit.orderCount==0 &&
            unit.pendingDamage==0 && Tick-unit.lastHit>2*Hz && Tick-unit.lastAction>Hz;

        private bool ClearingFootSlot(Actor mover,int x,int z)
        {
            if(!UsesLogistics || mover.bodyRadius!=Half || !Marching(mover))return false;
            var unit=Blocker(mover,x,z,Half,false);
            return unit!=null && unit.bodyRadius==Half && (CanClearMarch(mover,unit) ||
                unit.owner==mover.owner && Marching(unit) && MarchGoal(mover.order)==MarchGoal(unit.order));
        }

        // When neither whole shoulder fits (two abreast between parked
        // ranks), take only a tangent that shortens the remaining route.
        // This also works between grid nodes, without circling a blocker.
        private bool PassOnFoot(Actor a,Actor b,int step)
        {
            if(!UsesLogistics || a.bodyRadius!=Half || b.bodyRadius!=Half || a.owner!=b.owner ||
                !Marching(a) || a.motionTick==Tick)return false;
            int dx=a.z-b.z,dz=b.x-a.x;
            if(dx*a.intentX+dz*a.intentZ<0){dx=-dx;dz=-dz;}
            CapVelocity(dx,dz,step,out int mx,out int mz);
            if(2*(mx*a.intentX+mz*a.intentZ)<=Dist(mx,mz) || !TryDrive(a,mx,mz,out _))return false;
            a.stuck=0;
            return true;
        }

        // The last walker can be enclosed by its own formation. Open a
        // temporary gap, then let each displaced peer reclaim its own spot.
        // The lane may take several seconds to drain in dense crowds. Wait
        // half a second before trying, then stop after a bounded grace period.
        private const int ReturnWindow=3*Hz;
        private void CloseFootLane(Actor a)
        {
            if(!a.idle || a.motionTick==Tick || a.clearUntil-Tick>ReturnWindow-Hz/2 ||
                a.pendingDamage!=0 || Tick-a.lastHit<=2*Hz || Tick-a.lastAction<=Hz)return;
            int dx=a.clearFromX-a.x,dz=a.clearFromZ-a.z;
            if(Tick>=a.clearUntil || dx==0 && dz==0)
            {
                a.clearUntil=0;
                return;
            }
            if(!SolidClear(a.clearFromX,a.clearFromZ,Half))return;
            var bystander=Blocker(a,a.clearFromX,a.clearFromZ,Half,false);
            if(bystander!=null)
            {
                // A stationary bystander may have entered the gap while
                // it was open. Do not displace another returning marcher.
                if(bystander.bodyRadius==Half && bystander.settledGoal==0 && CanClearMarch(a,bystander))
                    ClearFootPoint(a,bystander,a.clearFromX,a.clearFromZ);
                return;
            }
            int goal=a.settledGoal;
            CapVelocity(dx,dz,TrafficSpeed(a),out int mx,out int mz);
            if(TryDrive(a,mx,mz,out _))a.settledGoal=goal;
        }

        private bool ClearFootPoint(Actor a,Actor b,int x,int z)
        {
            int dx=b.x-x,dz=b.z-z,d=Dist(dx,dz);
            if(d>=U*U)return false;
            if(d==0)
            {
                if(a.settledGoal==0)return false;
                dx=x-a.x;dz=z-a.z;
            }
            int needed=U+1-(int)Math.Sqrt(d);
            if(ShiftRank(a,b,dx,dz,needed,0))return true;
            // Between two completed slots the direct push can be blocked
            // at the other end. Slide out along the open side of the gap.
            if(a.settledGoal==0 && (a.stuck<4 || b.settledGoal!=0))return false;
            int sign=b.preferSide;
            int sx=Math.Abs(dx)>Math.Abs(dz)?0:sign;
            int sz=sx==0?sign:0;
            if((b.x-a.x)*sx+(b.z-a.z)*sz<0){sx=-sx;sz=-sz;}
            return ShiftRank(a,b,sx,sz,U,1) || ShiftRank(a,b,-sx,-sz,U,1);
        }

        // Displace only on real contact, never by issuing a second order.
        // Walk the line from its free end, checking the live grid again on
        // the way back. A slower neighbour may need another tick to make room.
        // The first blocker and at most three more neighbours can participate.
        private bool ShiftRank(Actor mover,Actor unit,int dx,int dz,int limit,int depth=3)
        {
            if(unit.motionTick==Tick)return unit.clearUntil>Tick;
            int speed=Math.Min(limit,TrafficSpeed(unit));
            CapVelocity(dx*64,dz*64,speed,out int mx,out int mz);
            // A walking rank can yield laterally. Do not let tiny
            // corrections to the following soldier's heading back it up.
            if(!unit.idle)
            {
                if(mx*unit.intentX<0 && Math.Abs(mx)<=speed/6)mx=0;
                if(mz*unit.intentZ<0 && Math.Abs(mz)<=speed/6)mz=0;
            }
            int x=unit.x+mx,z=unit.z+mz;
            bool returning=unit.settledGoal!=0 && mover.bodyRadius==Half && MarchGoal(mover.order)==unit.settledGoal;
            bool continuing=returning||unit.clearUntil>Tick;
            int ox=continuing?unit.clearFromX:unit.x;
            int oz=continuing?unit.clearFromZ:unit.z;
            // Keep the shoulder already chosen even when the next requester
            // approaches from the other flank. Limit a continuous push to 3 tiles.
            int allowance=returning?U+Half:3*U;
            if(((unit.x-ox)*mx+(unit.z-oz)*mz<0 && !(returning && mover.stuck>=3)) ||
                (!unit.idle && mx*unit.intentX+mz*unit.intentZ<0) ||
                Dist(x-ox,z-oz)>allowance*allowance ||
                !SolidClear(x,z,unit.bodyRadius))return false;
            Actor next=Blocker(unit,x,z,unit.bodyRadius,false);
            if(next!=null)
            {
                // Don't park a bystander in a slot a fellow marcher just
                // reached. Try the other shoulder before displacing that rank.
                if(next.settledGoal!=0 && unit.settledGoal==0 && mover.bodyRadius==Half &&
                    (mover.settledGoal!=0 || next.settledGoal==MarchGoal(mover.order)))return false;
                if(depth==0 || !CanClearMarch(mover,next) ||
                    !ShiftRank(mover,next,dx,dz,speed,depth-1))return false;
                if(Blocker(unit,x,z,unit.bodyRadius,false)!=null)return true;
            }
            unit.clearFromX=ox; unit.clearFromZ=oz;
            int goal=unit.settledGoal;
            MoveBody(unit,x,z);
            if(returning)unit.settledGoal=goal;
            unit.clearUntil=Tick+(returning?ReturnWindow:Hz);
            return true;
        }

        private bool OpenMarchLane(Actor mover,Actor unit,int mx,int mz)
        {
            int ux=unit.x-mover.x,uz=unit.z-mover.z;
            int clearance=mover.bodyRadius+unit.bodyRadius;
            // The last metre matters for an infantry slot too. Vehicles and
            // non-marching approaches retain their occupied-target policy.
            if(Dist(mover.intentX-ux,mover.intentZ-uz)<clearance*clearance &&
                !(UsesLogistics && mover.bodyRadius==Half && unit.bodyRadius==Half && mover.order.gap>0))return false;
            if(unit.motionTick==Tick)return true;
            CapVelocity(mx*256,mz*256,U,out int fx,out int fz);
            int across=(fx*uz-fz*ux)/U;
            int side=across==0 ? mover.preferSide : Math.Sign(across);
            // Check a whole shoulder before moving into it. At a pinch point
            // edge forward only if there is an opening within the push limit.
            bool walkers=UsesLogistics && mover.bodyRadius==Half && unit.bodyRadius==Half;
            if(walkers && unit.idle && mover.stuck>=2 &&
                ClearFootPoint(mover,unit,mover.x+mover.intentX,mover.z+mover.intentZ))return true;
            int lookAhead=walkers ? 3 : 2;
            for(int ahead=0;ahead<=lookAhead;ahead++)
            {
                int x=unit.x+ahead*fx,z=unit.z+ahead*fz;
                if(ahead>0 && !ClearLine(unit.x,unit.z,x-unit.x,z-unit.z,unit.bodyRadius))break;
                for(int i=0;i<2;i++)
                {
                    int sign=i==0?side:-side;
                    int dx=-fz*sign,dz=fx*sign;
                    int need=Math.Max(1,clearance-across*sign);
                    if(!ClearLine(x,z,dx*need/U,dz*need/U,unit.bodyRadius))continue;
                    if(ahead>0)return ShiftRank(mover,unit,fx,fz,U);
                    if(ShiftRank(mover,unit,dx,dz,need))return true;
                    // The longer way around may first require a tangent away
                    // from the approaching hull, especially along a wall.
                    if((sign*across<0 || walkers && mover.stuck>=2) &&
                        ShiftRank(mover,unit,fx+dx,fz+dz,need))return true;
                }
                // In a straight four-tile road neither hull can leave the
                // centreline by two tiles. Reserve part of the clearance on
                // the opposite shoulder for the mover's normal lane bypass.
                if(ahead==0 && (fx==0 || fz==0))
                {
                    int dx=-fz*side/U,dz=fx*side/U;
                    int need=clearance-Math.Abs(across);
                    for(int share=Half;share<=need;share+=Half)
                    {
                        int shift=need-share;
                        if(!ClearLine(unit.x,unit.z,dx*shift,dz*shift,unit.bodyRadius) ||
                           !ClearLine(mover.x,mover.z,-dx*share,-dz*share,mover.bodyRadius) ||
                           !SolidClear(unit.x-dx*(clearance-shift),unit.z-dz*(clearance-shift),mover.bodyRadius))continue;
                        return shift>0 && ShiftRank(mover,unit,dx,dz,shift);
                    }
                }
            }
            return false;
        }

        private bool RequestPassage(Actor mover,Actor unit,int mx,int mz)
        {
            if(UsesLogistics && GiveCrossingSpace(mover,unit))return true;
            if(Marching(mover) && mover.owner==unit.owner)
            {
                if(unit.idle)
                {
                    if(mover.pathLeft==0 && unit.settledGoal!=0 && unit.settledGoal==MarchGoal(mover.order) &&
                        PassOnFoot(mover,unit,TrafficSpeed(mover)))return true;
                    return CanClearMarch(mover,unit) && OpenMarchLane(mover,unit,mx,mz);
                }
                // Let the front of a column open the lane. A bounded wait
                // still allows an independent bypass if the leader stalls.
                if(Marching(unit) && mover.order.x==unit.order.x && mover.order.z==unit.order.z &&
                    (unit.x-mover.x)*mx+(unit.z-mover.z)*mz>0 &&
                    (unit.order.x+unit.order.slotX-unit.x)*mx+(unit.order.z+unit.order.slotZ-unit.z)*mz>0)
                {
                    // Two walkers can pin a third between them. A stopped
                    // leader gets one lateral step, retaining its own waypoint.
                    if(UsesLogistics && mover.bodyRadius==Half && unit.bodyRadius==Half &&
                        mover.stuck>=3 && unit.stuck>0 && Tick-unit.motionTick>=3 &&
                        unit.orderCount==0 && unit.pendingDamage==0 && Tick-unit.lastHit>2*Hz &&
                        Tick-unit.lastAction>Hz && OpenMarchLane(mover,unit,mx,mz))
                    {
                        unit.steerTick=unit.pathLeft=unit.yieldTo=0;
                        unit.retryTick=Tick+2;
                        return true;
                    }
                    return Tick-mover.progressTick<Hz;
                }
                if(unit.orderCount!=0 || unit.pendingDamage!=0 || Tick-unit.lastHit<=2*Hz)return false;
            }
            return YieldToVehicle(mover,unit,mx,mz);
        }

        private bool YieldToVehicle(Actor car, Actor foot, int mx, int mz)
        {
            if(car.d.air || car.bodyRadius!=U ||
                !CanYield(car,foot) && !CanClearHaulLane(car,foot))return false;
            int cross=mx*(foot.z-car.z)-mz*(foot.x-car.x);
            int side=cross<0 ? -1 : cross>0 ? 1 : car.preferSide;
            // Sidestep a rank at normal walking speed. At most one move per
            // soldier per tick even if several drivers request the same gap.
            int dx=-mz*side, dz=mx*side;
            // Two ranks normally suffice. An immobilized service truck may
            // need to open the middle of a tightly packed five-wide apron.
            // Propagate to its edge without a flood fill or recursive fanout.
            int depth=car.autoGather && car.stuck>=2 ? 4 : 1;
            if(StepAside(car,foot,dx,dz,depth))return true;
            // A wall can forbid a lateral movement with even one quantum
            // towards it. Slide along its edge, away from the hull.
            int sx=foot.x-car.x, sz=foot.z-car.z;
            if((sx!=0 && StepAside(car,foot,Math.Sign(sx),0,depth)) ||
                (sz!=0 && StepAside(car,foot,0,Math.Sign(sz),depth)) ||
                StepAside(car,foot,-dx,-dz,depth))return true;
            if(!CanClearHaulLane(car,foot))return false;
            // If an elbow admits only a move parallel to the wall,
            // the usual two tangents can both clip the corner.
            return StepAside(car,foot,0,1,depth) || StepAside(car,foot,0,-1,depth) ||
                   StepAside(car,foot,1,0,depth) || StepAside(car,foot,-1,0,depth);
        }

        // One turn only, in a stopped queue. At the wall the last
        // vehicle may have room to back up along a connecting road.
        private bool ClearCorner(Actor car,Actor lead,Actor unit,int depth,int dx,int dz)
        {
            if(!CanClearHaulLane(car,unit) || Tick-car.lastCellTick<3*Hz || unit.motionTick==Tick)return false;
            int side=(long)dx*(unit.z-lead.z)-(long)dz*(unit.x-lead.x)<0 ? -1 : 1;
            int x=-Math.Sign(dz)*side,z=Math.Sign(dx)*side;
            return StepAside(car,unit,x,z,depth,lead) || StepAside(car,unit,-x,-z,depth,lead);
        }

        private bool StepAside(Actor car, Actor foot, int dx, int dz, int depth,Actor lead=null)
        {
            if(foot.motionTick==Tick)return false;
            int speed=TrafficSpeed(foot,marchYield);
            CapVelocity(dx*64,dz*64,speed,out int mx,out int mz);
            int x=foot.x+mx, z=foot.z+mz;
            if(!SolidClear(x,z,foot.bodyRadius))
            {
                if(mx!=0 && mz!=0)return false;
                // A one-tile foot passage beside the refinery can require
                // only the final few fixed-point units of a lateral step.
                bool align=UsesLogistics && car.autoGather && foot.bodyRadius==Half;
                if(!align && (foot.bodyRadius!=U || !CanClearHaulLane(car,foot)))return false;
                int offset=align?0:Half;
                x=mx==0?foot.x:foot.cx*U+Math.Sign(mx)*offset;
                z=mz==0?foot.z:foot.cz*U+Math.Sign(mz)*offset;
                if(align && (x-foot.x)*mx+(z-foot.z)*mz<=0 ||
                    Dist(x-foot.x,z-foot.z)>speed*speed || !SolidClear(x,z,foot.bodyRadius))return false;
            }
            Actor anchor=lead??car;
            if(Dist(x-anchor.x,z-anchor.z)<=Dist(foot,anchor))return false;
            Actor blocker=Blocker(foot,x,z,foot.bodyRadius,false);
            if(blocker!=null)
            {
                if(depth==0 || !CanYield(car,blocker) && !CanClearHaulLane(car,blocker))return false;
                if(!StepAside(car,blocker,dx,dz,depth-1,lead==null?null:foot) &&
                    (lead!=null || !ClearCorner(car,foot,blocker,depth-1,dx,dz)))return false;
                if(foot.motionTick==Tick || Blocker(foot,x,z,foot.bodyRadius,false)!=null)return false;
            }
            // Give an active hauler a quarter second to clear the opening.
            // A fresh manual command still resets retryTick immediately.
            foot.retryTick=Tick+(car.autoGather?Hz/4:2);
            foot.steerTick=foot.pathLeft=foot.yieldTo=0;
            MoveBody(foot,x,z);
            return true;
        }
    }
}
