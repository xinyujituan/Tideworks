using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // An ore actor's hp is its stock. While empty, remaining is the
        // absolute tick of the next delivery. Both fields are replay-hashed.
        // Install the deadline BEFORE taking the final load, so even a
        // transiently dead actor never has to be resurrected or re-stamped.
        private void ScheduleOre(Actor site)
        {
            // Retain a spent pit as a real, visible footprint. Its last load
            // never schedules a fourth refill and never leaks through the fog.
            if(UsesManeuvers && site.oreWaves>=3){site.remaining=int.MaxValue;return;}
            // Symmetric sites emptied on the same tick get the same delay.
            // Draw locally: neither AI decisions nor frame reads consume RNG.
            unchecked
            {
                int x = site.cx - width / 2, z = site.cz - Map.height / 2;
                uint mix = (uint)config.seed ^ (uint)Tick * 0x9e3779b9u
                    ^ (uint)Dist(x,z) * 0x85ebca6bu ^ (uint)Map.id * 0xc2b2ae35u;
                mix ^= mix >> 16;
                mix *= 0x7feb352du;
                mix ^= mix >> 15;
                mix *= 0x846ca68bu;
                mix ^= mix >> 16;
                site.remaining = UsesManeuvers ? Tick+(24+site.oreWaves*5)*Hz+(int)(mix%(12*Hz+1)) :
                    Tick+12*Hz+(int)(mix%(8*Hz+1));
            }
        }

        public static int NextSeam(int remaining) =>
            remaining>=1 && remaining<=3 ? (2+2*remaining)*Pickup : 0;
        private void RenewOre()
        {
            for (int i = 0; i < ore.Count; ++i)
            {
                Actor site = ore[i];
                if (site.remaining != Tick || site.hp != 0 || !site.alive) continue;
                int amount=UsesManeuvers ? NextSeam(3-site.oreWaves++) : 10*Pickup;
                site.hp = Math.Min(amount, site.d.hp);
                site.remaining = 0;
                // Neutral production isn't player income. Only a completed
                // delivery can resolve an economic stalemate.
            }
        }

        // Current stock is refreshed only by UpdateVision. Never reveal a
        // respawn, an empty pit or a timer beyond the team's current sight.
        private bool OreInView(int index, int team, bool debug)
        {
            if (!UsesAirOps) return (debug ? ore[index].hp : oreLeft[index * 8 + team]) > 0;
            return debug || (oreKnown[index] & (1 << team)) != 0;
        }

        // Test access with the truck's full two-cell clearance. Keep the
        // worker's component as the common reverse route for all four sides.
        private bool CanServiceMine(Actor worker, Actor site)
        {
            if (OnApron(worker,site)) return true;
            var previous = graph;
            graph = laneGraph;
            try
            {
                RefreshSectors();
                int origin = RouteNode(worker.x,worker.z,Half,2,-1);
                if (origin < 0) return false;
                int n = site.d.size / 2, x = site.cx, z = site.cz;
                for (int i = -n - 1; i <= n; ++i)
                {
                    if (Reach(x-n-2,z+i) || Reach(x+n+1,z+i) ||
                        Reach(x+i,z-n-2) || Reach(x+i,z+n+1)) return true;
                }
                return false;

                bool Reach(int cx, int cz) =>
                    Map.Inside(cx,cz) && Portal(cz * width + cx, origin) >= 0;
            }
            finally { graph = previous; }
        }

        // Only the Harvest path calls here. Stop, move, a queued command or
        // the user's own mine assignment always takes precedence.
        private bool WaitForOre(Actor worker, ref Actor site)
        {
            if (site != null)
            {
                if (!Visible(worker.owner,site))
                {
                    if (Tick >= worker.retryTick) ApproachDock(worker,site);
                    return true;
                }
                if (site.hp > 0) return false;
                if(UsesManeuvers && site.remaining==int.MaxValue)worker.order.fixedMine=false;
            }
            if (worker.cargo > 0)
            {
                worker.unloading = true;
                return false;
            }
            if (worker.orderCount > 0)
            {
                NextOrder(worker);
                return true;
            }
            if (site != null && worker.order.fixedMine)
            {
                if (Tick >= worker.retryTick && !OnApron(worker,site)) ApproachDock(worker,site);
                return true;
            }
            worker.dockId = 0;
            if ((Tick + worker.id) % Hz != 0) return true;
            var alternate = SelectServiceLane(worker);
            if (alternate == null) return true;
            SetHarvest(worker,alternate);
            site = alternate;
            return false;
        }

        // Reconsider a route only after unloading. An already dispatched
        // truck finishes its trip even if another deposit refills first.
        private void ReassignMiner(Actor worker)
        {
            var preferred = SelectServiceLane(worker);
            if (preferred != null && preferred.id != worker.order.target)
                SetHarvest(worker,preferred);
        }
    }
}
