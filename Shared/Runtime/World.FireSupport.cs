using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // Orders contain a position, never a hidden target handle. A miss consumes
        // the same cooldown and ammunition as a hit. Allies and neutral mines are safe.
        private void ForceAtPoint(Actor a)
        {
            if (FinishedClearing(a)) return;
            int x=a.order.x,z=a.order.z,reach=a.d.reach;
            a.victim=0;
            if(Dist(x-a.x,z-a.z)>reach*reach)
            {
                Travel(a,x,z,Math.Max(Half,reach-12));
                return;
            }
            if(a.cooldown>Tick || !UsesFrontline && a.kind==Kind.Jetpack && a.cargo==0)return;
            a.lastAction=Tick;
            a.cooldown=Tick+a.d.cooldown;
            ShellPoint(a,x,z);
            if(!UsesFrontline && a.kind==Kind.Jetpack && --a.cargo==0)a.service=AirOps.ReloadTicks(a.kind);
            if(a.orderCount>0)NextOrder(a);
        }

        private void ForcedSortie(Actor a)
        {
            if (FinishedClearing(a)) return;
            int x=a.order.x,z=a.order.z,dx=x-a.x,dz=z-a.z;
            bool bomber=a.kind==Kind.Tempest;
            int reach=bomber?2*U:a.d.reach;
            a.victim=0;
            int toward=dx*Sine(a.azimuth)+dz*Sine(a.azimuth+8);
            if(a.cargo>0 && a.cooldown<=Tick && Dist(dx,dz)<=reach*reach &&
               (toward>=0 || Dist(dx,dz)<=Half*Half))
            {
                a.cooldown=Tick+(bomber?20:8); a.lastAction=Tick;
                --a.cargo;
                ShellPoint(a,x,z);
                if(a.orderCount>0)NextOrder(a);
                if(a.cargo==0 || bomber || Dist(dx,dz)<U*U)a.runUntil=Tick+10;
            }
            FlyCourse(a,dx,dz);
        }

        // Actor centres use the frozen combat grid. Include one extra tile to
        // cover motion in this tick and the radius of the largest building.
        private void ShellPoint(Actor a,int x,int z)
        {
            // The next queued order or a return to base can replace the
            // waypoint this tick. Retain the player's aim for the renderer.
            if(UsesLogistics && Catalog.FiresProjectile(a.kind))
            {
                a.contactTick=Tick;
                a.contactTarget=a.contactTeams=0;
                a.contactPoint=1+x+(z<<15);
            }
            Actor direct=null;
            int best=int.MaxValue, cx=Cell(x),cz=Cell(z);
            if (UsesFrontline) HitTerrain(a, cx, cz);
            bool bomber=a.kind==Kind.Tempest, artillery=a.kind==Kind.Surge;
            int splash=bomber?2*U:artillery?225:0;
            for(int j=Math.Max(0,cz-4);j<=Math.Min(Map.height-1,cz+4);j++)
            for(int i=Math.Max(0,cx-4);i<=Math.Min(width-1,cx+4);i++)
            for(int id=grid[j*width+i];id!=0;id=byId[id].next)
            {
                var t=byId[id];
                if(t.owner<0 || !t.alive || AirborneTarget(t) || Friend(a.owner,t.owner) || !CanEngage(a,t))continue;
                int d=Dist(t.x-x,t.z-z);
                int r=t.d.building?t.d.size*Half:Math.Max(Half,t.bodyRadius);
                bool hit=t.d.building ? Math.Abs(t.x-x)<=r && Math.Abs(t.z-z)<=r : d<=r*r;
                // A parked bomber shares the exact centre of its hangar.
                // Resolve that tie in favour of the small exposed target.
                if(hit && (d<best || d==best && direct!=null && direct.d.building && OnRunway(t)))
                {direct=t;best=d;}
            }
            if(direct!=null)
            {
                if(Visible(a.owner,direct))RecordContact(a,direct);
                int impact=WeaponImpact(a,direct);
                Strike(a,direct,bomber?impact*3:a.kind==Kind.Glider?impact*3/2:
                    a.kind==Kind.Jetpack?impact:NationalShot(a,direct,impact));
            }
            if(splash==0)return;
            for(int j=Math.Max(0,cz-3);j<=Math.Min(Map.height-1,cz+3);j++)
            for(int i=Math.Max(0,cx-3);i<=Math.Min(width-1,cx+3);i++)
            for(int id=grid[j*width+i];id!=0;id=byId[id].next)
            {
                var t=byId[id];
                if(t!=direct && t.alive && t.owner>=0 && !AirborneTarget(t) && !Friend(a.owner,t.owner) &&
                    Dist(t.x-x,t.z-z)<=splash*splash)Strike(a,t,bomber?a.d.damage:a.d.damage/2,splash:true);
            }
        }

        private int WeaponImpact(Actor a,Actor target)=>Catalog.DirectImpact(a.d,target.d,UsesManeuvers,OnRunway(target));
    }
}
