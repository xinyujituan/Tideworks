using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        private MissionProgress mission;
        private int missionActions, defenceId, occupiedTicks, nextColumn, lastMissionIncome;
        private int[] missionTrained;
        private ReplayKey objectiveKey;

        // A stage boundary occurs inside Step, after all commands from the
        // previous tick and before any player command tagged with this tick.
        // Regenerate the boundary on save restoration too. Playback doesn't
        // populate recording, so derive the action count from the live log.
        public ReplayData ObjectiveStart()
        {
            if (playingBack || mission.id==0 || mission.stage==0 || objectiveKey.tick!=mission.since ||
                !Ended || Winner!=1 || mission.reason==MissionFailure.Surrender)
                throw new InvalidOperationException("当前行动没有可以重试的目标");
            var key=objectiveKey;
            int n=recording.Count;
            while(n>0 && recording[n-1].tick>=key.tick)n--;
            key.actionCount=n;
            var orders=new ReplayAction[n];
            for(int i=0;i<n;i++)
            {
                orders[i]=recording[i];
                orders[i].cmd=orders[i].cmd?.Copy();
            }
            int count=0;
            while(count<keys.Count && keys[count].tick<key.tick)count++;
            var frames=new ReplayKey[count+1];
            keys.CopyTo(0,frames,0,count);
            frames[count]=key;
            return new ReplayData { simulation=activeRules, config=config.Copy(), tick=key.tick,
                actions=orders, hash=key.hash, keys=frames };
        }

        private MissionProgress StoryProgress() => mission;

        private void HashMission(Action<int> add)
        {
            add(mission.id);
            if (mission.id==0) return;
            add(mission.stage); add(mission.since); add(mission.value); add(mission.x); add(mission.z);
            add((int)mission.reason); add(mission.waves); add(mission.nextWave);
            add(occupiedTicks); add(defenceId); add(missionActions); add(nextColumn); add(lastMissionIncome);
            if (missionTrained!=null)
                for (int i=0;i<missionTrained.Length;i++)
                    if (missionTrained[i]>0) { add(i); add(missionTrained[i]); }
        }

        private string MissionOrder(int seat,Cmd cmd)
        {
            if (seat!=0) return "剧情中只可指挥灯塔小队";
            if (mission.NoBuild && cmd.op is Op.Build or Op.Train or Op.Research or Op.Rally or Op.Sell or Op.Promote)
                return "本关仅有现役小队，无法建造或训练";
            if (cmd.op==Op.Sell && cmd.ids?.Length==1)
            {
                var site=Get(cmd.ids[0]);
                if (site!=null && site.owner==0 && (site.id==defenceId ||
                    mission.id==12 && mission.stage==0 && site.kind==Kind.Workshop ||
                    mission.id==14 && mission.stage==0 && site.kind==Kind.Relay ||
                    mission.id==16 && mission.stage==1 && site==MissionBuilt(Campaign.Get(16).goals[0])))
                    return "不能出售需要守卫的任务目标";
            }
            if (cmd.op==Op.Attack)
            {
                var target=Get(cmd.target);
                if (Visible(seat,target) && target.owner==1 && target.d.building)
                {
                    var required=MissionSpecialist(target);
                    if (required==Kind.Spy) return "情报目标，先单选间谍潜入";
                    if (required==Kind.Drone && (cmd.ids==null || !Array.Exists(cmd.ids,id=>Get(id) is { kind:Kind.Drone, owner:0 })))
                        return "任务目标，先派回声无人机突击";
                }
            }
            return "";
        }

        // Keep escorts from destroying an intelligence objective on their own.
        // Shell splash and deliberate ground fire still carry real consequences.
        private Kind MissionSpecialist(Actor site)
        {
            var goals=Campaign.Get(mission.id).goals;
            for(int i=mission.stage;i<goals.Length;i++)
            {
                var goal=goals[i];
                if(goal.kind!=site.kind || (missionActions & 1<<i)!=0)continue;
                if(goal.type==ObjectiveType.Infiltrate)return Kind.Spy;
                if(goal.type==ObjectiveType.Strike)return Kind.Drone;
            }
            return Kind.None;
        }

        private bool PreserveObjective(Actor attacker,Actor target)
        {
            if(mission.id==0||attacker.owner!=0||target.owner!=1||!target.d.building)return false;
            Kind required=MissionSpecialist(target);
            return required!=Kind.None && required!=attacker.kind;
        }

        private Actor MissionBuilding(int seat,Kind kind)
        {
            foreach (var a in structures)
                if (a.alive && a.owner==seat && a.kind==kind && a.ready) return a;
            return null;
        }

        private Actor MissionHouse(int x,int z)
        {
            var a=Get(footprint[z*width+x]);
            return a!=null && a.kind==Kind.House ? a : null;
        }

        private static int BuildRadius(CampaignGoal g) => g.kind==Kind.Beacon ? 4 : 6;

        private Actor MissionBuilt(CampaignGoal g)
        {
            if (mission.id!=16) return MissionBuilding(0,g.kind);
            foreach (var a in structures)
                if (a.alive && a.owner==0 && a.ready && a.kind==g.kind &&
                    Dist(a.cx-g.x,a.cz-g.z)<=Dist(BuildRadius(g),0)) return a;
            return null;
        }

        // Count the actual trained type even after a casualty, exchange or
        // boarding. Earlier completion never forces the player to buy twice.
        private void MissionDelivery(Kind k)
        {
            missionTrained ??= new int[Catalog.KindCount];
            missionTrained[(int)k]++;
        }

        private void MissionAction(Kind unit,Actor site)
        {
            var goals=Campaign.Get(mission.id).goals;
            for (int i=0;i<goals.Length;i++)
            {
                var g=goals[i];
                bool action=g.type==ObjectiveType.Snipe && unit==Kind.Sniper ||
                    g.kind==site.kind && (g.type==ObjectiveType.Infiltrate && unit==Kind.Spy ||
                    g.type==ObjectiveType.Strike && unit==Kind.Drone);
                if (action) missionActions|=1<<i;
            }
        }

        private void SetMissionStage(int stage)
        {
            mission.stage=stage;
            mission.value=mission.waves=mission.nextWave=occupiedTicks=defenceId=0;
            mission.since=Tick;
            var goal=mission.Goal;
            mission.x=goal.x; mission.z=goal.z;
            Actor marker=null;
            switch (goal.type)
            {
                case ObjectiveType.Destroy:
                case ObjectiveType.Infiltrate:
                case ObjectiveType.Strike:
                    marker=MissionBuilding(1,goal.kind);
                    break;
                case ObjectiveType.Board:
                    foreach(var a in live)
                        if(a.alive&&a.owner==0&&a.kind==Kind.Carrier){marker=a;break;}
                    break;
                case ObjectiveType.Train:
                    marker=MissionBuilding(0,Catalog.Get(goal.kind).producer);
                    break;
                case ObjectiveType.Research:
                case ObjectiveType.Repair:
                    marker=MissionBuilding(0,goal.kind);
                    break;
                case ObjectiveType.Guard:
                    marker=goal.kind==Kind.House ? MissionHouse(goal.x,goal.z) :
                        mission.id==16 ? MissionBuilt(Campaign.Get(16).goals[0]) : MissionBuilding(0,goal.kind);
                    defenceId=marker?.id ?? 0;
                    mission.nextWave=Tick+6*Hz;
                    break;
            }
            if (marker!=null) { mission.x=marker.cx; mission.z=marker.cz; }
            else if (goal.x==0 && goal.z==0) { mission.x=homeX[0]; mission.z=homeZ[0]; }
            if (stage==0) return;
            // Reinforcements are events in the deterministic world, so replay,
            // restart, autosave and resumption all get exactly the same squad.
            switch (mission.id,stage)
            {
                case (3,1): MissionTeam(0,25,21,Kind.Carrier,Kind.Engineer,Kind.Medic); break;
                case (8,2): MissionTeam(0,33,32,Kind.Carrier,Kind.Runner,Kind.Engineer); break;
                case (9,1): MissionTeam(0,23,25,Kind.Runner,Kind.Runner,Kind.Lancer,Kind.Mender,Kind.Rook,Kind.Guard); break;
                case (13,2): AttackWave(115,87,106,89,Kind.Guard,Kind.Scout); break;
                case (15,1): AttackWave(42,35,32,32,Kind.Scout,Kind.Guard,Kind.Guard); break;
                case (15,2): AttackWave(48,45,42,32,Kind.Lancer,Kind.Guard); break;
                case (20,2): AttackWave(37,30,32,32,Kind.Guard,Kind.Surge,Kind.Runner,Kind.Guard); break;
                case (20,3): nextColumn=Tick+20*Hz; break;
            }
            RebuildGrid();
            UpdateVision();
            objectiveKey=CaptureKey();
        }

        private void EndMission(MissionFailure why)
        {
            mission.reason=why;
            Ended=true;
            Winner=why==MissionFailure.None ? 0 : 1;
            EmitGlobal(EventKind.Victory,Winner);
        }

        private bool AtObjective(Actor a,int radius) =>
            Dist(a.x-mission.x*U,a.z-mission.z*U)<=Dist(radius*U,0);

        private void CheckMission(bool advance)
        {
            if (players[0].eliminated) { EndMission(MissionFailure.Surrender); return; }
            if (!advance || Ended) return;
            if (Tick>=config.timeLimit*Hz) { EndMission(MissionFailure.Timeout); return; }
            if (!mission.NoBuild && MissionBuilding(0,Kind.Core)==null) { EndMission(MissionFailure.Core); return; }
            var plan=Campaign.Get(mission.id);
            var g=mission.Goal;
            int own=0, enemies=0, mobile=0, agents=0, crew=0, garrison=0, carried=0, guns=0;
            bool lastPost=false;
            bool reached=false, contested=false;
            Actor visibleEnemy=null;
            foreach (var a in live)
            {
                if (a.owner<0 || !a.alive) continue;
                if (a.owner==1)
                {
                    if (a.unit)
                    {
                        enemies++;
                        if (mission.id==7 && a.cx>=32 || mission.id==19 && a.cx>=62) lastPost=true;
                        if (visibleEnemy==null && Visible(0,a)) visibleEnemy=a;
                        if (!a.d.air && AtObjective(a,5)) contested=true;
                    }
                    continue;
                }
                // Passengers leave the live list until they disembark.
                own+=a.seated;
                crew+=a.seated;
                for (int j=0;j<a.seated;j++)
                {
                    var passenger=a.passengers[j];
                    if (passenger.kind==Kind.Spy) agents++;
                    if (passenger.d.damage>0) guns++;
                }
                if (a.kind==Kind.House) { garrison+=a.seated; continue; }
                if (!a.unit) continue;
                own++;
                if (a.kind==Kind.Spy) agents++;
                if (a.kind==Kind.Carrier)
                {
                    carried=Math.Max(carried,a.seated);
                    if(g.type==ObjectiveType.Board){mission.x=a.cx;mission.z=a.cz;}
                }
                if (CombinedArms.Infantry(a.kind)) crew++;
                if (a.d.damage>0) guns++;
                if (a.kind==g.kind) mobile++;
                if ((g.kind==Kind.None || a.kind==g.kind) && !a.d.air && AtObjective(a,g.type==ObjectiveType.Secure?5:4))
                    reached=true;
            }
            if (mission.NoBuild && own==0) { EndMission(MissionFailure.Squad); return; }
            // If a prerequisite was lost early, stop now instead of leaving
            // an unwinnable objective at the end of a long escort.
            int needed=0;
            for (int i=mission.stage;i<plan.goals.Length;i++)
            {
                var future=plan.goals[i];
                if (future.type!=ObjectiveType.Infiltrate && future.type!=ObjectiveType.Strike ||
                    (missionActions & 1<<i)!=0) continue;
                if (MissionBuilding(1,future.kind)==null) { EndMission(MissionFailure.Intel); return; }
                if (future.type==ObjectiveType.Infiltrate) needed++;
            }
            if (mission.NoBuild && agents<needed) { EndMission(MissionFailure.Agent); return; }
            if (mission.NoBuild && (mission.id==15 || mission.id==13 || mission.id==6 && mission.stage<2) &&
                !HasMissionUnit(mission.id==13 ? Kind.Harvester : Kind.Carrier))
            { EndMission(MissionFailure.Escort); return; }

            int value=0;
            switch (g.type)
            {
                case ObjectiveType.Reach:
                    if (g.kind!=Kind.None && mobile==0) { EndMission(MissionFailure.Escort); return; }
                    if (reached) value=1;
                    break;
                case ObjectiveType.Clear:
                case ObjectiveType.Snipe:
                    if (enemies==0 || g.type==ObjectiveType.Snipe && (missionActions & 1<<mission.stage)!=0) value=1;
                    else if (mission.NoBuild && guns==0) { EndMission(MissionFailure.Squad); return; }
                    else if (visibleEnemy!=null) { mission.x=visibleEnemy.cx; mission.z=visibleEnemy.cz; }
                    else
                    {
                        // Report a known guard post, never live hidden coordinates.
                        (mission.x,mission.z)=(mission.id,lastPost) switch
                        {
                            (7,true)=>(32,30), (19,true)=>(62,37), _=>(g.x,g.z)
                        };
                    }
                    break;
                case ObjectiveType.Build: value=MissionBuilt(g)!=null ? 1 : 0; break;
                case ObjectiveType.Collect: value=players[0].gathered; break;
                case ObjectiveType.Train:
                    value=missionTrained?[(int)g.kind] ?? 0;
                    var facility=MissionBuilding(0,Catalog.Get(g.kind).producer);
                    if (facility!=null) { mission.x=facility.cx; mission.z=facility.cz; }
                    break;
                case ObjectiveType.Power:
                    value=Powered(0) && MissionBuilding(0,Kind.Turbine)!=null ? 1 : 0;
                    break;
                case ObjectiveType.Board:
                    if (crew<g.number) { EndMission(MissionFailure.Crew); return; }
                    value=carried;
                    break;
                case ObjectiveType.Garrison:
                    var house=MissionHouse(g.x,g.z);
                    if (house==null || crew==0) { EndMission(MissionFailure.Crew); return; }
                    value=house.owner==0 && house.seated>0 ? 1 : 0;
                    break;
                case ObjectiveType.Guard:
                    var guard=Get(defenceId);
                    if (guard==null || guard.owner!=0 || g.kind==Kind.House && garrison==0)
                    { EndMission(MissionFailure.Defence); return; }
                    value=(Tick-mission.since)/Hz;
                    break;
                case ObjectiveType.Secure:
                    if (reached && !contested) occupiedTicks++;
                    value=occupiedTicks/Hz;
                    break;
                case ObjectiveType.Infiltrate:
                case ObjectiveType.Strike:
                    value=(missionActions & 1<<mission.stage)!=0 ? 1 : 0;
                    break;
                case ObjectiveType.Destroy:
                    value=MissionBuilding(1,g.kind)==null ? 1 : 0;
                    if (value==0 && mission.NoBuild && !CanFinishSiege())
                    { EndMission(MissionFailure.Squad); return; }
                    break;
                case ObjectiveType.Repair:
                    var damaged=MissionBuilding(0,g.kind);
                    if(damaged==null){EndMission(MissionFailure.Defence);return;}
                    mission.x=damaged.cx;mission.z=damaged.cz;
                    if(damaged.hp==damaged.d.hp)value=1;
                    break;
                case ObjectiveType.Research: value=players[0].tech!=0 ? 1 : 0; break;
            }
            mission.value=Math.Min(g.number,value);
            if (mission.value<g.number) return;
            if (mission.stage+1==plan.goals.Length) EndMission(MissionFailure.None);
            else SetMissionStage(mission.stage+1);
        }

        private bool CanFinishSiege()
        {
            foreach (var a in live)
            {
                if(a.owner!=0||!a.alive)continue;
                if(a.unit && (!a.disarmed || HasMissionUnit(Kind.Mender) || HasMissionUnit(Kind.Engineer)) &&
                    CombinedArms.CanHit(a.kind,a.module,Kind.Beacon)) return true;
                for(int i=0;i<a.seated;i++)
                    if(CombinedArms.CanHit(a.passengers[i].kind,Kind.None,Kind.Beacon))return true;
            }
            return false;
        }
        private bool HasMissionUnit(Kind kind)
        {
            foreach (var a in live)
                if (a.alive && a.owner==0 && a.kind==kind) return true;
            return false;
        }
    }
}
