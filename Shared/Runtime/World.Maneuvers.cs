using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // One accepted command for the whole selection. Deterministic local
        // endpoints only, no per-man full map path search during submission.
        private void Scatter(Actor a,int centerX,int centerZ)
        {
            int x=a.x-centerX, z=a.z-centerZ;
            if(x==0 && z==0)
            {
                int d=(a.id+Tick/8)&7;
                x=d is 0 or 1 or 7?U:d is 3 or 4 or 5?-U:0;
                z=d is 1 or 2 or 3?U:d is 5 or 6 or 7?-U:0;
            }
            int len=Math.Max(1,(int)Math.Sqrt(Dist(x,z)));
            int radius=3*U+a.bodyRadius;
            int dx=x*radius/len, dz=z*radius/len;
            int turn=(a.id&1)==0?1:-1;
            // Try straight out, then alternate flanks, then behind. Never
            // resolve a failed scatter by teleporting or displacing a neighbour.
            for(int j=0;j<8;j++)
            {
                int k=j==0?0:((j+1)/2*((j&1)==1?turn:-turn)+8)&7;
                int px=k switch {0=>dx,1=>(dx-dz)*181/256,2=>-dz,3=>(-dz-dx)*181/256,4=>-dx,5=>(dz-dx)*181/256,6=>dz,_=>(dz+dx)*181/256};
                int pz=k switch {0=>dz,1=>(dz+dx)*181/256,2=>dx,3=>(dx-dz)*181/256,4=>-dz,5=>(-dz-dx)*181/256,6=>-dx,_=>(dz-dx)*181/256};
                int tx=Cell(a.x+px),tz=Cell(a.z+pz);
                if(!Map.Inside(tx,tz))continue;
                int cell=tz*width+tx;
                if(reserved[cell]==token || !RoomAt(a.kind,tx*U,tz*U))continue;
                if(!a.d.air && (!SolidClear(a.x+px/2,a.z+pz/2,a.bodyRadius) ||
                    !SolidClear(a.x+px*3/4,a.z+pz*3/4,a.bodyRadius)))continue;
                reserved[cell]=token;
                a.orderCount=0;a.airRally=false;a.settleUntil=0;
                Execute(a,new Order{op=Op.Move,x=tx*U,z=tz*U,fromX=a.x,fromZ=a.z});
                return;
            }
        }

        // The tail holds a single extra edge back to the original formation,
        // leaving the entire player queue available for waypoints. An appended
        // non-patrol order makes this a finite route again.
        private void AdvancePatrol(Actor a,bool formation)
        {
            var current=a.order;
            for(int i=0;i<a.orderCount;i++)
                if(a.orders[i].op!=Op.Patrol){NextOrder(a);return;}
            var next=a.patrolTail;
            if(next.op!=Op.Patrol)
            {
                next=current;
                next.x=current.fromX-(formation?current.slotX:0);
                next.z=current.fromZ-(formation?current.slotZ:0);
            }
            if(a.orderCount==0)
            {
                Execute(a,next);
            }
            else
            {
                var upcoming=a.orders[0];
                if(a.orderCount>1)Array.Copy(a.orders,1,a.orders,0,a.orderCount-1);
                a.orders[a.orderCount-1]=next;
                Execute(a,upcoming);
            }
            a.patrolTail=current;
        }
    }
}
