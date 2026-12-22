using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // Compact encounters on the existing terrain. Fixed installations use
        // legal pads only. Spawn handles clearance for each moving unit.
        private Actor MissionSite(int seat,Kind kind,int x,int z)
        {
            int r=Catalog.Get(kind).size/2;
            for (int d=0;d<=6;d++)
            for (int j=-d;j<=d;j++)
            for (int i=-d;i<=d;i++)
            {
                if (Math.Max(Math.Abs(i),Math.Abs(j))!=d) continue;
                if (FreeArea(x+i,z+j,r) && Unoccupied(x+i,z+j,r))
                    return Spawn(seat,kind,x+i,z+j);
            }
            throw new InvalidOperationException("剧情工位没有足够的净空 "+config.mission+" / "+kind);
        }

        private void MissionTeam(int owner,int x,int z,params Kind[] crew)
        {
            for (int i=0;i<crew.Length;i++)
                Spawn(owner,crew[i],x+2*(i%3),z-2*(i/3));
        }

        private void Outpost(params Kind[] extra)
        {
            int x=homeX[0], z=homeZ[0];
            MissionSite(0,Kind.Core,x,z);
            MissionSite(0,Kind.Depot,x-5,z);
            var seam=MissionSite(-1,Kind.Ore,x-6,z+7);
            foreach (var k in extra)
            {
                switch (k)
                {
                    case Kind.Turbine: MissionSite(0,k,x+1,z-5); break;
                    case Kind.Barracks: MissionSite(0,k,x+6,z-1); break;
                    case Kind.Yard: MissionSite(0,k,x,z+7); break;
                    case Kind.Workshop: MissionSite(0,k,x+5,z-6); break;
                    case Kind.Relay: MissionSite(0,k,x-5,z-5); break;
                    case Kind.Lab: MissionSite(0,k,x-5,z-5); break;
                    case Kind.Spire: MissionSite(0,k,x+7,z+6); break;
                    case Kind.Hangar: MissionSite(0,k,x+11,z+6); break;
                    default: throw new InvalidOperationException("任务基地配置无效");
                }
            }
            SetHarvest(Spawn(0,Kind.Harvester,x-4,z+3),seam);
            SetHarvest(Spawn(0,Kind.Harvester,x-6,z+3),seam);
        }

        private void DeployMission()
        {
            int m=config.mission;
            mission=new MissionProgress { id=m };
            homeX[0]=Map.spawnX[0]; homeZ[0]=Map.spawnZ[0];
            homeX[1]=Map.spawnX[Map.capacity/2]; homeZ[1]=Map.spawnZ[Map.capacity/2];
            if (Campaign.Get(m).squad) players[0].credits=0;
            switch (m)
            {
                case 1:
                    MissionTeam(0,10,11,Kind.Guard,Kind.Guard,Kind.Scout,Kind.Guard);
                    MissionTeam(1,27,23,Kind.Scout,Kind.Scout);
                    break;
                case 2:
                    MissionTeam(0,10,11,Kind.Sniper,Kind.Sniper,Kind.Scout,Kind.Medic);
                    MissionTeam(1,26,22,Kind.Guard,Kind.Guard,Kind.Missile);
                    MissionTeam(1,32,32,Kind.Guard,Kind.Guard);
                    break;
                case 3:
                    MissionTeam(0,11,11,Kind.Runner,Kind.Guard,Kind.Guard,Kind.Medic,Kind.Lancer);
                    MissionTeam(1,23,20,Kind.Guard,Kind.Guard);
                    MissionTeam(1,39,37,Kind.Lancer,Kind.Scout);
                    break;
                case 4:
                    Outpost();
                    MissionTeam(0,14,14,Kind.Scout,Kind.Guard);
                    MissionTeam(1,29,22,Kind.Guard,Kind.Scout);
                    break;
                case 5:
                    Outpost(Kind.Barracks,Kind.Spire,Kind.Relay);
                    MissionTeam(0,14,14,Kind.Guard,Kind.Guard,Kind.Engineer);
                    break;
                case 6:
                    MissionTeam(0,39,39,Kind.Carrier,Kind.Guard,Kind.Guard,Kind.Guard,Kind.Engineer,Kind.Sniper,Kind.Medic);
                    MissionTeam(1,51,40,Kind.Scout,Kind.Guard);
                    break;
                case 7:
                    MissionSite(1,Kind.Relay,40,31);
                    MissionSite(1,Kind.Turbine,48,24);
                    MissionTeam(0,11,11,Kind.Sniper,Kind.Sniper,Kind.Scout,Kind.Medic,Kind.Spy,Kind.Spy);
                    MissionTeam(1,26,22,Kind.Scout,Kind.Scout,Kind.Guard);
                    MissionTeam(1,32,30,Kind.Guard,Kind.Scout);
                    break;
                case 8:
                    MissionSite(1,Kind.Depot,27,22);
                    MissionSite(1,Kind.Turbine,35,17);
                    MissionTeam(0,11,11,Kind.Spy,Kind.Spy,Kind.Scout,Kind.Guard,Kind.Sniper,Kind.Guard);
                    MissionTeam(1,36,35,Kind.Guard,Kind.Scout);
                    MissionTeam(1,43,41,Kind.Lancer,Kind.Guard);
                    break;
                case 9:
                    MissionSite(1,Kind.Turbine,27,22);
                    MissionSite(1,Kind.Beacon,38,35);
                    MissionSite(1,Kind.Spire,33,29);
                    MissionSite(1,Kind.Spire,42,34);
                    MissionTeam(0,13,13,Kind.Spy,Kind.Spy,Kind.Sniper,Kind.Scout);
                    break;
                case 10:
                    Outpost(Kind.Turbine,Kind.Barracks,Kind.Yard,Kind.Hangar);
                    MissionSite(1,Kind.Relay,33,32);
                    MissionSite(1,Kind.Turbine,42,27);
                    MissionTeam(0,15,14,Kind.Scout,Kind.Guard,Kind.Guard);
                    MissionTeam(1,40,33,Kind.Guard,Kind.Guard);
                    break;
                case 11:
                    Outpost(Kind.Turbine,Kind.Barracks,Kind.Yard,Kind.Workshop);
                    MissionTeam(0,20,20,Kind.Runner,Kind.Guard,Kind.Guard,Kind.Engineer,Kind.Guard);
                    break;
                case 12:
                    Outpost(Kind.Turbine,Kind.Barracks,Kind.Yard,Kind.Workshop);
                    MissionBuilding(0,Kind.Workshop).hp=265;
                    MissionSite(1,Kind.Turbine,49,33);
                    MissionSite(1,Kind.Spire,40,32);
                    MissionTeam(0,14,14,Kind.Scout,Kind.Runner,Kind.Guard,Kind.Guard,Kind.Mender);
                    MissionTeam(1,35,32,Kind.Guard,Kind.Guard,Kind.Lancer);
                    break;
                case 13:
                    homeX[0]=77; homeZ[0]=89;
                    MissionTeam(0,77,89,Kind.Harvester,Kind.Runner,Kind.Bastion,Kind.Weaver,Kind.Mender,
                        Kind.Lancer,Kind.Runner,Kind.Lancer,Kind.Sniper);
                    MissionTeam(1,94,90,Kind.Guard,Kind.Guard,Kind.Scout);
                    MissionTeam(1,106,89,Kind.Lancer,Kind.Runner,Kind.Guard);
                    MissionTeam(1,116,88,Kind.Rotor,Kind.Guard,Kind.Lancer);
                    break;
                case 14:
                    Outpost(Kind.Turbine,Kind.Barracks,Kind.Yard,Kind.Relay);
                    MissionSite(1,Kind.Barracks,66,40);
                    MissionSite(1,Kind.Turbine,72,42);
                    MissionTeam(0,42,42,Kind.Sniper,Kind.Guard,Kind.Runner,Kind.Engineer,Kind.Guard,Kind.Lancer);
                    MissionTeam(1,65,36,Kind.Guard,Kind.Runner);
                    break;
                case 15:
                    MissionTeam(0,11,11,Kind.Carrier,Kind.Runner,Kind.Bastion,Kind.Mender,Kind.Sniper,Kind.Weaver,
                        Kind.Guard,Kind.Guard,Kind.Medic,Kind.Lancer);
                    MissionTeam(1,31,32,Kind.Guard,Kind.Guard,Kind.Lancer);
                    MissionTeam(1,44,32,Kind.Lancer,Kind.Runner);
                    MissionTeam(1,51,47,Kind.Rotor,Kind.Lancer,Kind.Guard);
                    break;
                case 16:
                    Outpost(Kind.Turbine,Kind.Barracks,Kind.Yard,Kind.Workshop,Kind.Lab);
                    MissionSite(1,Kind.Yard,57,43);
                    MissionSite(1,Kind.Turbine,60,50);
                    MissionTeam(0,20,20,Kind.Scout,Kind.Guard,Kind.Runner,Kind.Lancer,Kind.Guard,Kind.Mender,Kind.Weaver);
                    MissionTeam(1,55,39,Kind.Lancer,Kind.Runner,Kind.Guard);
                    break;
                case 17:
                    Outpost(Kind.Turbine,Kind.Barracks,Kind.Yard,Kind.Workshop,Kind.Relay,Kind.Spire);
                    MissionSite(1,Kind.Core,46,44);
                    MissionSite(1,Kind.Turbine,33,31);
                    MissionSite(1,Kind.Spire,40,38);
                    MissionSite(1,Kind.Spire,47,39);
                    MissionSite(1,Kind.Yard,50,46);
                    MissionTeam(0,14,14,Kind.Guard,Kind.Runner,Kind.Weaver,Kind.Runner,Kind.Mender,Kind.Lancer,
                        Kind.Sniper,Kind.Guard,Kind.Spy);
                    players[0].outageUntil=Operations.Outage;
                    break;
                case 18:
                    Outpost(Kind.Turbine,Kind.Barracks,Kind.Yard,Kind.Hangar);
                    MissionSite(1,Kind.Hangar,54,40);
                    MissionSite(1,Kind.Turbine,58,34);
                    MissionSite(1,Kind.Flak,40,29);
                    MissionTeam(0,21,20,Kind.Scout,Kind.Bastion,Kind.Runner,Kind.Mender,Kind.Lancer,Kind.Guard,Kind.Sniper);
                    MissionTeam(1,37,28,Kind.Lancer,Kind.Runner,Kind.Guard);
                    MissionTeam(1,55,45,Kind.Surge,Kind.Guard);
                    break;
                case 19:
                    MissionSite(1,Kind.Relay,65,40);
                    MissionSite(1,Kind.Turbine,76,44);
                    MissionSite(1,Kind.Spire,81,49);
                    MissionSite(1,Kind.Spire,90,47);
                    MissionTeam(0,39,39,Kind.Sniper,Kind.Sniper,Kind.Scout,Kind.Guard,Kind.Guard,Kind.Medic,
                        Kind.Spy,Kind.Spy,Kind.Spy);
                    MissionTeam(1,54,39,Kind.Scout,Kind.Guard,Kind.Guard);
                    MissionTeam(1,62,37,Kind.Scout,Kind.Scout,Kind.Guard);
                    break;
                case 20:
                    Outpost(Kind.Turbine,Kind.Barracks,Kind.Yard,Kind.Lab,Kind.Workshop);
                    MissionSite(0,Kind.Turbine,6,24);
                    MissionSite(-1,Kind.Ore,21,14);
                    MissionSite(1,Kind.Core,53,53);
                    MissionSite(1,Kind.Turbine,42,47);
                    MissionSite(1,Kind.Yard,44,39);
                    MissionSite(1,Kind.Spire,50,43);
                    MissionSite(1,Kind.Spire,46,54);
                    MissionSite(1,Kind.Spire,54,48);
                    MissionTeam(0,14,14,Kind.Runner,Kind.Runner,Kind.Weaver,Kind.Guard,Kind.Guard,Kind.Mender,
                        Kind.Sniper,Kind.Engineer,Kind.Scout);
                    MissionTeam(1,45,37,Kind.Guard,Kind.Missile,Kind.Runner);
                    MissionTeam(1,50,49,Kind.Lancer,Kind.Bastion,Kind.Guard);
                    break;
            }
            SetMissionStage(0);
        }
    }
}
