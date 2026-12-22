using System;
using System.Collections.Generic;

namespace Tide.Sim
{
    public static class Operations
    {
        public const int Outage = 24 * World.Hz, IntelDuration = 20 * World.Hz;
        public const int ScoutRadius = 8, RadarRadius = 10, IntelRadius = 16, MaxTheft = 500;
        public static bool Special(Kind k) => k is Kind.Spy or Kind.Sniper or Kind.Drone;
        public static bool StaticWeapon(Kind k) => k is Kind.Core or Kind.Spire or Kind.Flak;
        public static bool Entry(Kind k) => k is Kind.Turbine or Kind.Depot or Kind.Relay;
        public static string Effect(Kind k) => k switch
        {
            Kind.Turbine => "切断基地供电 24 秒",
            Kind.Depot => "转移对方四分之一资金，最多 500",
            Kind.Relay => "获取周围 16 格视野 20 秒",
            _ => "仅可潜入敌方发电站、精炼厂或雷达站"
        };
        public static bool Blackout(Snapshot s) => s != null && s.UsesOperations &&
            (uint)s.seat < (uint)s.players.Length && !s.players[s.seat].eliminated && !s.players[s.seat].Powered;
    }

    public sealed partial class World
    {
        // One sweep per infiltrating player. Team visibility is reference counted,
        // so overlapping sweeps and ordinary scouts expire independently.
        private readonly int[] intelCell = new int[8];
        private readonly List<Actor> arriving = new List<Actor>(4);

        private void HashOperations(Action<int> add)
        {
            for (int i=0; i<players.Length; i++)
            {
                add(players[i].outageUntil);
                add(players[i].sabotageUntil); add(intelCell[i]); add(players[i].scanUntil);
            }
            HashMission(add);
        }

        private void ExpireOperations()
        {
            for (int i=0; i<players.Length; i++)
            {
                ref var p = ref players[i];
                if (p.outageUntil != 0 && Tick >= p.outageUntil)
                {
                    p.outageUntil = 0;
                    if (!p.eliminated)
                        AddEvent(new SimEvent { owner=i, kind=p.Powered ? EventKind.PowerRestored : EventKind.LowPower,
                            x=homeX[i], z=homeZ[i] },1 << p.team);
                }
                if (p.sabotageUntil!=0 && Tick>=p.sabotageUntil) p.sabotageUntil=0;
                if (p.scanUntil != 0 && (Tick >= p.scanUntil || p.eliminated))
                {
                    Reveal(p.team,intelCell[i],Operations.IntelRadius,-1);
                    intelCell[i]=p.scanUntil=0;
                }
            }
        }

        private void UpdateCover(Actor spy)
        {
            const int r = Operations.RadarRadius;
            int seen=0;
            for (int z=Math.Max(0,spy.cz-r); z<=Math.Min(Map.height-1,spy.cz+r); z++)
            for (int x=Math.Max(0,spy.cx-r); x<=Math.Min(width-1,spy.cx+r); x++)
            for (int id=grid[z*width+x]; id!=0; id=byId[id].next)
            {
                var unit=byId[id];
                if (unit.owner<0 || !unit.ready || !unit.alive || Friend(spy.owner,unit.owner)) continue;
                bool scout = unit.kind == Kind.Scout || unit.module == Kind.Scout ||
                    unit.kind == Kind.House && GarrisonHas(unit,Kind.Scout);
                int reach = scout ? Operations.ScoutRadius*U :
                    unit.kind == Kind.Relay && Powered(unit.owner) ? r*U :
                    CombinedArms.Infantry(unit.kind) && unit.kind != Kind.Spy ? 2*U : 0;
                if (reach>0 && Dist(unit,spy)<=reach*reach) seen |= 1 << players[unit.owner].team;
            }
            int spotted=seen & ~spy.detectedTeams;
            spy.detectedTeams=seen;
            if (spotted!=0 && Tick-spy.lastExposure>=5*Hz)
            {
                spy.lastExposure=Tick;
                AddEvent(new SimEvent { owner=spy.owner, entity=spy.id, type=Kind.Spy, kind=EventKind.SpyExposed,
                    x=spy.x/(float)U, z=spy.z/(float)U },spotted | 1<<players[spy.owner].team);
            }
        }

        private bool SpecialTarget(Actor a,Actor b) =>
            Visible(a.owner,b) && b.owner>=0 && !Friend(a.owner,b.owner) &&
            (a.kind==Kind.Spy ? b.ready && Operations.Entry(b.kind) : !AirborneTarget(b));

        private void ApproachObjective(Actor a)
        {
            // No autonomous detonation, even after an attack-move, rally or missed order.
            if (a.order.op != (a.kind==Kind.Spy ? Op.Infiltrate : Op.Attack)) { Advance(a); return; }
            Actor target=Get(a.order.target);
            if (!SpecialTarget(a,target)) { NextOrder(a); return; }
            a.order.x=target.x; a.order.z=target.z;
            bool spy=a.kind==Kind.Spy;
            int reach=spy ? 3*U : U+target.d.size/2*U;
            bool Arrived() => spy ? ReachRamp(target,a.cx,a.cz) : Dist(a,target)<=reach*reach;
            if (!Arrived())
            {
                bool blocked=Travel(a,target.x,target.z,spy ? Half : reach);
                if (!Arrived())
                {
                    if (blocked) { Emit(EventKind.Blocked,a,true); NextOrder(a); }
                    return;
                }
            }
            arriving.Add(a);
        }

        // Let all interceptors fire before spending the unit. A destroyed drone
        // cannot deliver a payload just because its ID preceded the flak gun.
        private void ResolveOperations()
        {
            foreach (Actor a in arriving)
            {
                if (!a.alive || a.pendingDamage>=a.hp) continue;
                var target=Get(a.order.target);
                if (!SpecialTarget(a,target) || target.pendingDamage>=target.hp) { NextOrder(a); continue; }
                if (a.kind==Kind.Spy)
                {
                    if (!ReachRamp(target,a.cx,a.cz)) continue;
                    Infiltrate(a,target);
                }
                else
                {
                    int reach=U+target.d.size/2*U;
                    if (Dist(a,target)>reach*reach) continue;
                    Detonate(a,target);
                }
                Remove(a,false);
                lastEconomyChange=Tick;
            }
            arriving.Clear();
        }

        private void Infiltrate(Actor spy,Actor site)
        {
            ref var victim=ref players[site.owner];
            ref var agent=ref players[spy.owner];
            EventKind type;
            int amount=0;
            if (site.kind==Kind.Turbine)
            {
                type=EventKind.Sabotage;
                agent.sabotageUntil=victim.outageUntil=Tick+Operations.Outage;
                foreach (var b in structures)
                    if (b.owner==site.owner && Operations.StaticWeapon(b.kind)) b.victim=b.counterfire=0;
            }
            else if (site.kind==Kind.Depot)
            {
                type=EventKind.Theft;
                amount=Math.Min(Operations.MaxTheft,victim.credits/4);
                victim.credits-=amount;
                agent.credits+=amount;
            }
            else
            {
                type=EventKind.Intelligence;
                ref int cell=ref intelCell[spy.owner];
                if (agent.scanUntil>0) Reveal(agent.team,cell,Operations.IntelRadius,-1);
                cell=Index(site); agent.scanUntil=Tick+Operations.IntelDuration;
                Reveal(agent.team,cell,Operations.IntelRadius,1);
            }
            // Only the two involved teams get the report. Never reveal a spy ID
            // or another seat's account balance to an unrelated observer.
            AddEvent(new SimEvent { kind=type, owner=site.owner, entity=site.id, type=site.kind,
                target=amount, x=site.cx, z=site.cz },(1<<victim.team)|(1<<agent.team));
            if (config.mission!=0 && spy.owner==0) MissionAction(Kind.Spy,site);
        }

        private void Detonate(Actor drone,Actor target)
        {
            int audience=(1<<players[drone.owner].team)|(1<<players[target.owner].team);
            for(int team=0;team<8;team++)
                if(fog[team]!=null&&SeenBy(team,target))audience|=1<<team;
            AddEvent(new SimEvent { kind=EventKind.DroneStrike, type=Kind.Drone, owner=drone.owner,
                x=target.x/(float)U, z=target.z/(float)U }, audience);
            Strike(drone,target,Catalog.DirectImpact(drone.d,target.d,true,OnRunway(target)));
            // One extra cell accounts for movement since the spatial index was rebuilt.
            for (int z=Math.Max(0,target.cz-4); z<=Math.Min(Map.height-1,target.cz+4); z++)
            for (int x=Math.Max(0,target.cx-4); x<=Math.Min(width-1,target.cx+4); x++)
            for (int id=grid[z*width+x]; id!=0; id=byId[id].next)
            {
                Actor b=byId[id];
                if (b==target || !b.alive || b.owner<0 || Friend(drone.owner,b.owner) || AirborneTarget(b)) continue;
                int d=Dist(b,target);
                if (d<=Dist(3*U,0)) Strike(drone,b,d<=Dist(2*U,0)?90:45,splash:true);
            }
            if (config.mission!=0 && drone.owner==0) MissionAction(Kind.Drone,target);
        }
    }
}
