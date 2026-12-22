using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // The sector graph is static. Individual units request a bounded local
        // bypass when repeated collision checks show a road is actually occupied.
        // Search storage is reused by the owning simulation thread.
        private int[] detourSeen, detourParent;
        private int detourStamp, detourBudget;

        private void BeginBypasses()
        {
            if(detourSeen==null) { detourSeen=new int[length]; detourParent=new int[length]; }
            detourBudget=1600;
        }

        private bool BypassOpen(Actor a,int k,int shift)
        {
            if(detourSeen[k]==detourStamp)return detourParent[k]!=-2;
            detourSeen[k]=detourStamp;
            int x=k%width*U+shift, z=k/width*U+shift;
            bool open=SolidClear(x,z,a.bodyRadius) && Blocker(a,x,z,a.bodyRadius,false)==null;
            detourParent[k]=open?-1:-2;
            return open;
        }

        // The first node can be beneath another vehicle's clearance disc
        // (e.g. two trucks bumper to bumper and halfway between lane nodes).
        // Validate its first edge from the actual position, not the snapped
        // cell. Both lane nodes can be free yet straddle a bumper.
        private bool PlanBypass(Actor a,int tx,int tz,Actor contact)
        {
            if(a.d.air || a.planTick>Tick || detourBudget<80)return false;
            a.planTick=Tick+14+(a.id&3);
            if(++detourStamp==0){ Array.Clear(detourSeen,0,length); detourStamp=1; }
            int shift=a.bodyRadius>Half?Half:0;
            int sx=Cell(a.x-shift), sz=Cell(a.z-shift);
            int start=sz*width+sx;
            detourParent[start]=start; detourSeen[start]=detourStamp;
            int head=0, tail=1;
            routeQueue[0]=start;
            int dx=tx-a.x, dz=tz-a.z;
            int lengthToOrder=Math.Max(1,(int)Math.Sqrt(Dist(dx,dz)));
            int nearest=-1, best=lengthToOrder, bay=-1;
            Actor site=UsesManeuvers && a.autoGather && a.dockId!=0 ? Get(a.dockId) : null;
            // A detour may choose another mine face, never another unloading bay.
            if(UsesRefinerySlots && a.unloading)site=null;
            if(site!=null && Dist(a,site)>12*U*12*U)site=null;
            bool service=false;
            bool headOn=contact!=null && contact.order.op!=Op.None && contact.order.op!=Op.Hold &&
                (contact.intentX*dx+contact.intentZ*dz)<0 && Friend(a.owner,contact.owner);
            // A convoy may block its own exit even if both vehicles face the
            // same way. Let a delayed truck look for a reverse escape as well.
            bool jam=DelayedHauler(a) && contact!=null && contact.owner==a.owner &&
                (contact.autoGather || contact.order.op==Op.AttackMove);
            if(jam)headOn=true;
            // A manually directed truck can meet an unbroken stream of
            // haulers. When a bypass is needed, look around the whole depot
            // instead of reversing into the very same lay-by on every pass.
            bool circle=UsesLogistics && a.kind==Kind.Harvester && a.order.op==Op.Move &&
                !a.autoGather && contact!=null && contact.autoGather && a.owner==contact.owner;
            if(circle || contact!=null && WaitingLonger(a,contact))headOn=false;
            // A two-cell elbow must be entered on its centre line. If the
            // hull can reach that point, include it before the first turn.
            int centerX=sx*U+shift,centerZ=sz*U+shift;
            bool align=UsesManeuvers && a.autoGather && (a.x!=centerX || a.z!=centerZ) &&
                (Dist(tx-a.x,tz-a.z)>Dist(5*U,0) || Tick-Math.Max(0,a.lastAction)>8*Hz) &&
                SolidClear(centerX,centerZ,a.bodyRadius) && Blocker(a,centerX,centerZ,a.bodyRadius,false)==null &&
                CanLeaveApron(a,centerX,centerZ,false);
            // An operative can enter from any accessible door. A friendly
            // armor column may be parked across the closest corner.
            Actor entry=a.order.op==Op.Infiltrate ? Get(a.order.target) : null;
            int limit=Math.Min(detourBudget,headOn?440:a.order.op==Op.Board || entry!=null || circle?960:a.autoGather?224:180);
            // Diagonal-first BFS can alternate forward/backward diagonals
            // along a straight flank. Prefer the straight edge on foot.
            int priority=UsesLogistics && a.bodyRadius==Half && Marching(a)?0:(a.id&1)*4;
            while(head<tail && head<limit)
            {
                int k=routeQueue[head++];
                int col=k%width, row=k/width;
                if(k!=start)
                {
                    int px=col*U+shift, pz=row*U+shift;
                    if(entry!=null && ReachRamp(entry,col,row))
                    {
                        nearest=k;
                        best=0;
                        break;
                    }
                    if(site!=null)
                    {
                        int edge=site.d.size*Half;
                        int ax=Math.Max(0,Math.Abs(px-site.x)-edge), az=Math.Max(0,Math.Abs(pz-site.z)-edge);
                        if(Dist(ax,az)<=Dist(a.bodyRadius+24,0))
                        {
                            nearest=k;best=0;service=true;
                            break;
                        }
                    }
                    int range=(int)Math.Sqrt(Dist(tx-px,tz-pz));
                    if(range<best)
                    {
                        best=range; nearest=k;
                        if(site==null && (range<=Half || range+6*U<=lengthToOrder))break;
                    }
                    // No two-lane room ahead. Find a refuge to the side of
                    // the road instead of letting opposing vehicles deadlock.
                    if(headOn)
                    {
                        int x=px-a.x, z=pz-a.z;
                        int across=Math.Abs(x*dz-z*dx)/lengthToOrder;
                        int along=(x*dx+z*dz)/lengthToOrder;
                        if(across>=a.bodyRadius+contact.bodyRadius+Half && along<=Half ||
                            jam && along<=-3*U)
                        {
                            if(bay<0)bay=k;
                        }
                    }
                }
                for(int j=0;j<8;j++)
                {
                    int i=(j+priority)&7, n=k+direction[i];
                    if(detourSeen[n]==detourStamp && detourParent[n]!=-1)continue;
                    if(!BypassOpen(a,n,shift))continue;
                    if(i>=4 && (!BypassOpen(a,k+direction[i-4],shift) ||
                        !BypassOpen(a,k+direction[(i-3)%4],shift)))continue;
                    if(UsesManeuvers && k==start && a.autoGather && !align &&
                        !CanLeaveApron(a,n%width*U+shift,n/width*U+shift))continue;
                    if(UsesLogistics && k==start && a.bodyRadius==Half && Marching(a) &&
                        !CanLeaveApron(a,n%width*U,n/width*U,false))continue;
                    detourParent[n]=k;
                    routeQueue[tail++]=n;
                }
            }
            detourBudget-=head;
            if(nearest>=0 && !headOn && a.order.op!=Op.Board && best>3*U)
            {
                // A position across a wall can look closer to the destination
                // while requiring the very same backtrack on the next frame.
                int end=nearest;
                for(int i=0;i<12 && end!=start;i++)end=detourParent[end];
                if(end!=start && best>lengthToOrder-2*U)nearest=-1;
            }
            bool giveWay=false;
            if(!service && (nearest<0 || best>lengthToOrder-Half))
            {
                if(!headOn || contact.yieldTo!=0)return false;
                if(bay<0)
                {
                    // At a narrow elbow, two stationary haulers can be one
                    // step short of a normal passing bay. Only reuse a fully
                    // explored pocket, never expand the search or push a peer.
                    if(!UsesManeuvers || head!=tail || tail<2 || tail>8 ||
                        !a.autoGather || !contact.autoGather || a.owner!=contact.owner ||
                        a.order.fixedMine || contact.order.fixedMine || a.orderCount!=0 || contact.orderCount!=0 ||
                        Tick-a.motionTick<2*Hz || Tick-contact.motionTick<2*Hz)return false;
                    int refuge=routeQueue[tail-1];
                    if(Dist(refuge%width*U+shift-contact.x,refuge/width*U+shift-contact.z)<Dist(3*U,0))return false;
                    bay=refuge;
                }
                nearest=bay;
                giveWay=true;
            }
            int count=align ? 1 : 0;
            for(int k=nearest;k!=start;k=detourParent[k])++count;
            if(count<=0 || count>62)return false;
            // Give a friendly moving crowd a short window to open a seam
            // before taking a long path around the entire block.
            if(UsesLogistics && a.bodyRadius==Half && Marching(a) && !headOn &&
                contact!=null && contact.owner==a.owner && contact.bodyRadius==Half &&
                count*U>lengthToOrder+U && Tick-a.progressTick<Hz/2)return false;
            // A truck loading on the opposite berth moves again within a
            // few seconds. Try the near lane first rather than committing to
            // an entire orbit of the base. A genuinely sealed lane still
            // permits the long route after this bounded window.
            if(service && count*U>lengthToOrder*2+4*U && Tick-Math.Max(a.lastAction,0)<4*Hz)
                return false;
            if(a.path==null||a.path.Length<count)a.path=new int[Math.Max(count,16)];
            a.pathLeft=count;
            if(align)a.path[count-1]=start;
            if(service)
            {
                a.dockX=nearest%width*U+shift;
                a.dockZ=nearest/width*U+shift;
            }
            for(int k=nearest,i=0;k!=start;k=detourParent[k])a.path[i++]=k;
            a.steerTick=0;
            a.pathEpoch=wallEpoch;
            a.pathBlocked=0;
            a.progressTick=Tick;
            a.bestRange=Dist(dx,dz);
            if(giveWay)
            {
                a.yieldTo=contact.id;
                a.yieldUntil=Tick+Math.Min(300,30+count*U/Math.Max(1,a.d.step)*2);
                a.yieldX=a.x; a.yieldZ=a.z;
                contact.retryTick=Tick+Math.Min(12,count*2);
            }
            return true;
        }

        private bool FollowBypass(Actor a,int speed)
        {
            if(a.pathEpoch!=wallEpoch || a.yieldTo!=0 && Tick>a.yieldUntil)
            {a.pathLeft=a.yieldTo=0;return false;}
            // A moving crowd can free the direct approach before the detour
            // ends. Avoid doubling back to a now unnecessary grid waypoint.
            if(UsesLogistics && a.bodyRadius==Half && a.yieldTo==0 && Marching(a) &&
                Dist(a.intentX,a.intentZ)<=Dist(4*U,0))
            {
                int x=a.x+a.intentX,z=a.z+a.intentZ;
                if(RoomAt(a.kind,x,z,a) && CanLeaveApron(a,x,z,false))
                {a.pathLeft=0;return false;}
            }
            int shift=a.bodyRadius>Half?Half:0;
            while(a.pathLeft>0)
            {
                int k=a.path[a.pathLeft-1];
                int dx=k%width*U+shift-a.x, dz=k/width*U+shift-a.z;
                if(dx==0 && dz==0) { --a.pathLeft; continue; }
                CapVelocity(dx,dz,speed,out int mx,out int mz);
                if(!TryDrive(a,mx,mz,out Actor obstacle) &&
                    !(UsesManeuvers && obstacle!=null && RequestPassage(a,obstacle,mx,mz)) &&
                    !(mx!=0 && mz!=0 && (TryDrive(a,mx,0,out _) || TryDrive(a,0,mz,out _))))
                {
                    if(++a.pathBlocked<4)return true;
                    a.pathLeft=a.yieldTo=0; a.planTick=Tick+2;
                    return false;
                }
                if(a.pathLeft>0 && a.x==k%width*U+shift && a.z==k/width*U+shift)--a.pathLeft;
                a.pathBlocked=a.stuck=0;
                return true;
            }
            if(a.yieldTo==0)return false;
            Actor other=Get(a.yieldTo);
            if(other==null || other.order.op==Op.None || other.order.op==Op.Hold ||
                (other.x-a.yieldX)*a.intentX+(other.z-a.yieldZ)*a.intentZ < -U*U)
            {a.yieldTo=0;return false;}
            return true;
        }
    }
}
