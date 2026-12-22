using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // These reinforcements are part of the scenario. They follow ordinary
        // attack-move orders through fog, traffic, damage and counterfire.
        private void AttackWave(int x,int z,int tx,int tz,params Kind[] kinds)
        {
            for (int i=0;i<kinds.Length && players[1].units<Catalog.UnitLimit;i++)
            {
                var unit=Spawn(1,kinds[i],x+i%3*2,z+i/3*2);
                Execute(unit,new Order { op=unit.kind==Kind.Spy ? Op.Move : Op.AttackMove,
                    x=tx*U, z=tz*U, fromX=unit.x, fromZ=unit.z });
            }
        }

        private void MissionEvents()
        {
            // Give a stranded campaign base a way back into the economy. This
            // grant cannot be farmed in skirmishes or competitive matches.
            if (!mission.NoBuild && Tick%(60*Hz)==0 && players[0].credits<340 &&
                (!HasMissionUnit(Kind.Harvester) || MissionBuilding(0,Kind.Depot)==null ||
                    Tick-lastMissionIncome>=60*Hz))
            {
                players[0].credits+=340;
                AddEvent(new SimEvent { owner=0, kind=EventKind.Relief, x=homeX[0], z=homeZ[0] },1);
            }

            if (mission.id==14 && Tick%5==0)
            {
                var plant=MissionBuilding(0,Kind.Turbine);
                foreach (var a in live)
                    if (a.owner==1 && a.kind==Kind.Spy && a.alive && a.order.op!=Op.Infiltrate &&
                        Visible(1,plant) && players[0].outageUntil==0)
                        Execute(a,new Order { op=Op.Infiltrate,target=plant.id,x=plant.x,z=plant.z });
            }

            if (mission.id==20 && nextColumn>0 && Tick>=nextColumn)
            {
                var yard=MissionBuilding(1,Kind.Yard);
                if (yard!=null && players[1].units<15)
                    AttackWave(yard.cx,yard.cz-4,32,32,Kind.Runner,Kind.Guard,Kind.Lancer);
                nextColumn=yard==null ? 0 : Tick+32*Hz;
            }
            if (mission.nextWave==0 || Tick<mission.nextWave) return;
            int wave=++mission.waves;
            bool flank=(wave&1)==0;
            int waves=mission.Goal.WaveCount;
            mission.nextWave=wave>=waves ? 0 : Tick+(mission.Goal.number-6)*Hz/waves;
            int x=mission.x,z=mission.z;
            switch (mission.id)
            {
                case 5:
                    if (!flank) AttackWave(27,21,x,z,Kind.Scout,Kind.Scout,Kind.Guard);
                    else AttackWave(24,26,x,z,Kind.Guard,Kind.Guard,Kind.Scout);
                    break;
                case 6:
                    if (!flank) AttackWave(68,38,x,z,Kind.Scout,Kind.Guard,Kind.Guard);
                    else AttackWave(52,23,x,z,Kind.Guard,Kind.Guard,Kind.Scout,Kind.Guard);
                    break;
                case 11:
                    if (wave==1) AttackWave(35,34,x,z,Kind.Rotor,Kind.Jetpack);
                    else if (wave==2) AttackWave(24,42,x,z,Kind.Scout,Kind.Guard,Kind.Rotor);
                    else AttackWave(39,24,x,z,Kind.Rotor,Kind.Rotor,Kind.Guard,Kind.Jetpack);
                    break;
                case 14:
                    if (wave!=2) AttackWave(54,27,40,34,Kind.Spy);
                    if (wave==1) AttackWave(54,39,x,z,Kind.Guard,Kind.Guard,Kind.Scout);
                    else if (wave==2) AttackWave(26,49,x,z,Kind.Runner,Kind.Guard,Kind.Lancer);
                    else AttackWave(46,51,x,z,Kind.Runner,Kind.Lancer,Kind.Guard,Kind.Guard);
                    break;
                case 16:
                    if (wave==1) AttackWave(45,40,x,z,Kind.Runner,Kind.Scout,Kind.Guard);
                    else if (wave==2) AttackWave(50,28,x,z,Kind.Lancer,Kind.Rotor,Kind.Guard);
                    else AttackWave(48,37,x,z,Kind.Bastion,Kind.Guard,Kind.Guard,Kind.Lancer);
                    break;
                case 17:
                    if (!flank) AttackWave(27,19,x,z,Kind.Runner,Kind.Rotor,Kind.Scout,Kind.Guard);
                    else AttackWave(21,29,x,z,Kind.Lancer,Kind.Runner,Kind.Guard,Kind.Surge);
                    break;
                case 20:
                    if (wave==1) AttackWave(29,19,x,z,Kind.Guard,Kind.Scout,Kind.Runner,Kind.Guard);
                    else if (wave==2) AttackWave(22,28,x,z,Kind.Rotor,Kind.Lancer,Kind.Guard,Kind.Rotor);
                    else if (wave==3) AttackWave(32,23,x,z,Kind.Bastion,Kind.Surge,Kind.Guard,Kind.Lancer);
                    else
                    {
                        AttackWave(27,14,x,z,Kind.Bastion,Kind.Lancer,Kind.Guard);
                        AttackWave(23,29,x,z,Kind.Rotor,Kind.Runner,Kind.Scout,Kind.Guard);
                    }
                    break;
            }
        }
    }
}
