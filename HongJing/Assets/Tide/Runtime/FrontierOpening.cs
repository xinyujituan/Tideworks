using System;
using Tide.Sim;
using static Tide.Sim.Kind;

namespace Tide.Client
{
    // An armoured group reaches the first junction. The build-up is made of
    // ordinary, recorded commands and costs the same as a manual opening.
    public static class FrontierOpening
    {
        public const int StreetX = 75, StreetZ = 78;
        public const int AirSeed=126028;
        public static MatchConfig Config(int player=0,int opponent=1,bool raid=false) => new MatchConfig {
            map=Frontier.Id, victory=1, seed=raid?AirSeed:126017, credits=5000, timeLimit=2400,
            seats=new[] {
                new Seat { name="指挥官", team=0, faction=player },
                new Seat { name="红松", team=1, faction=opponent, style=3 }
            }
        };

        public static void Play(World w,int difficulty=2,bool raid=false)
        {
            if(w==null || w.Tick!=0 || w.Map.id!=Frontier.Id || !w.UsesCombinedArms)
                throw new InvalidOperationException("街区突围需要全新北境走廊战场");
            // Keep the convoy's travel timings relative to completed
            // construction. Both nations may have different production times.
            int delay=0;
            var frames=new[]{new Snapshot(),new Snapshot()};
            Snapshot Read(int s)
            {
                w.FillNetworkView(s,frames[s]);
                return frames[s];
            }
            void Until(int target) { while(w.Tick<target+delay&&!w.Ended) w.Step(); }
            void Await(Func<bool> pending,int seconds,string label)
            {
                int start=w.Tick;
                while(!w.Ended && pending())
                {
                    if(w.Tick-start>=seconds*World.Hz)
                        throw new InvalidOperationException($"街区突围 {w.Tick} 等待超时 {label}");
                    for(int n=0;n<5&&!w.Ended;n++)w.Step();
                }
                delay+=w.Tick-start;
            }
            void Ready(int target,Kind kind,int index=0)
            {
                Until(target);
                Await(()=>Find(0,kind,index).progress<1000 || Find(1,kind,index).progress<1000,50,kind.ToString());
            }
            void Order(int seat,Cmd c)
            {
                c.tick=w.Tick;
                string reason=w.Submit(seat,c);
                if(reason!="") throw new InvalidOperationException($"街区突围 {w.Tick} 席位 {seat} {c.kind} {c.op} {reason}");
            }
            int Opposite(int s,int i)=>s==0 ? i : w.Map.width-1-i;
            void Build(Kind k,int cx,int cz,int seat=-1)
            {
                bool Short(int s)
                {
                    var frame=Read(s);
                    var p=frame.players[s];
                    return p.credits<Catalog.Get(k,p.faction,frame).cost;
                }
                Await(()=>seat<0?Short(0)||Short(1):Short(seat),120,"筹资 "+k);
                for(int s=0;s<2;++s)
                {
                    if(seat>=0 && s!=seat)continue;
                    var snap=Read(s);
                    bool placed=false;
                    for(int r=0;r<13&&!placed;r++)
                    for(int j=cz-r;j<=cz+r&&!placed;j++)
                    for(int i=cx-r;i<=cx+r&&!placed;i++)
                    {
                        if(Math.Abs(i-cx)!=r&&Math.Abs(j-cz)!=r) continue;
                        int x=Opposite(s,i),z=Opposite(s,j);
                        if(Rules.CanBuild(w.Map,snap,k,x,z)!="") continue;
                        Order(s,new Cmd{op=Op.Build,kind=k,x=x,z=z});
                        placed=true;
                    }
                    if(!placed) throw new InvalidOperationException($"街区突围 {w.Tick} 席位 {s} 无可用建造位置 {k}");
                }
            }
            EntityState Find(int s,Kind k,int index=0)
            {
                var frame=Read(s);
                var entities=frame.entities;
                for(int i=0;i<frame.EntityCount;i++)
                    if(entities[i].owner==s&&entities[i].kind==k&&index--==0) return entities[i];
                throw new InvalidOperationException($"街区突围 {w.Tick} 席位 {s} 未集结 {k}");
            }
            Kind Crew(int s)=>!w.UsesAirOps || AirOps.InfantryAA(Read(s).players[s].faction) ? Missile : Guard;
            bool HasPacks(int s)=>w.UsesAirOps && AirOps.FlightTroops(Read(s).players[s].faction);
            void Train(int s,params Kind[] types)
            {
                foreach(var k in types)
                    Order(s,new Cmd{op=Op.Train,kind=k,ids=new[]{Find(s,Catalog.Get(k).producer).id}});
            }
            void Move(int s,Kind k,int x,int z,Op op=Op.Move,int index=0,bool append=false) =>
                Order(s,new Cmd{op=op,ids=new[]{Find(s,k,index).id},x=x,z=z,append=append});
            void Load(int s,Kind host,params Kind[] squad)
            {
                var ids=new int[squad.Length];
                for(int i=0;i<ids.Length;i++)
                {
                    int order=host==Modular && squad[i]==Guard ? 2 : 0;
                    for(int j=0;j<i;j++) if(squad[j]==squad[i])++order;
                    ids[i]=Find(s,squad[i],order).id;
                }
                Order(s,new Cmd{op=Op.Board,target=Find(s,host).id,ids=ids});
            }

            // Keep the centre road and the northbound armoured exit clear.
            // Production opens onto the road, with power behind the core.
            bool openRaid=raid && w.UsesFrontline;
            if(openRaid)
            {
                Build(Turbine,38,31); Ready(108,Turbine);
                Build(Barracks,45,28); Build(Turbine,28,42); Ready(237,Barracks);
                Build(Yard,44,50); Ready(425,Yard);
                Build(Workshop,51,46); Build(Lab,51,39); Build(Hangar,29,34);
            }
            else
            {
                Build(Turbine,43,37); Ready(108,Turbine);
                Build(Barracks,45,32); Build(Turbine,38,46); Ready(237,Barracks);
                Build(Yard,33,34); Ready(425,Yard);
                Build(Workshop,34,50); Build(Lab,49,41); Build(Hangar,39,50);
            }
            if(raid && w.UsesAirOps)
            {
                // A mobile-technology opening. Leapfrog with real vision and
                // power, then base the bomber within sight of the crossroads.
                if(openRaid){Build(Turbine,32,29);Build(Relay,50,52);}
                else {Build(Turbine,46,39);Build(Relay,46,47);}
                Ready(545,Relay);Build(Beacon,56,58);
                for(int s=0;s<2;++s)
                {
                    Train(s,Runner,Runner,Lancer);
                    if(Crew(s)==Missile)Train(s,Missile,Missile);
                    if(HasPacks(s))Train(s,Jetpack,Jetpack,Jetpack);
                    else Train(s,Guard,Guard);
                }
                Ready(660,Beacon);Ready(660,Hangar);
                Build(Beacon,63,66);
                Await(()=>Read(0).players[0].credits<Catalog.ResearchCost || Read(1).players[1].credits<Catalog.ResearchCost,60,"研发");
                for(int s=0;s<2;s++)
                {
                    Order(s,new Cmd{op=Op.Research,index=2,ids=new[]{Find(s,Lab).id}});
                    Train(s,Surge,Weaver);Train(s,Rotor,Rotor,Wisp,Glider);
                }
                Ready(775,Beacon,1);Build(Hangar,openRaid?60:66,70);
                for(int s=0;s<2;s++)if(Crew(s)!=Missile)Build(Flak,69,openRaid?64:67,s);
                // Both forward aprons need a ground screen. This is an ordinary,
                // paid tower within beacon range and can be captured by neither side.
                if(w.UsesManeuvers){Until(918);Build(Spire,openRaid?64:68,openRaid?74:72);}
                Ready(1005,Hangar,1);
                for(int s=0;s<2;s++)
                    Order(s,new Cmd{op=Op.Train,kind=Tempest,ids=new[]{Find(s,Hangar,1).id}});
                Until(1490);
                Await(()=>Find(0,Hangar,1).queue.Length>0 || Find(1,Hangar,1).queue.Length>0,60,"轰炸机");
                for(int s=0;s<2;s++)
                {
                    void Point(Kind type,int x,int z,int index=0)=>
                        Move(s,type,Opposite(s,x),Opposite(s,z),Op.Move,index);
                    Point(Runner,75,77);Point(Runner,75,74,1);
                    Point(Lancer,73,75);Point(Surge,70,76);Point(Weaver,72,72);
                    Point(Rotor,71,79);Point(Rotor,70,74,1);
                    Point(Scout,76,80);
                    for(int i=0;i<3;i++)Point(Guard,73+i*2,79,i);
                    if(Crew(s)==Missile){Point(Missile,72,76);Point(Missile,73,77,1);}
                    if(HasPacks(s))for(int i=0;i<3;i++)Point(Jetpack,75+i*2,77+i,index:i);
                    else {Point(Guard,71,77,3);Point(Guard,72,78,4);}
                }
                Until(2140);
                // Enemy vanguard is still on the move when the camera cuts in.
                for(int i=0;i<2;i++)Move(1,Runner,84+i*3,78+i*2,Op.Move,i);
                for(int i=0;i<3;i++)Move(1,Guard,82+i*2,80-i,Op.Move,i);
                Move(1,Lancer,86,76);Move(1,Weaver,89,79);
                Move(1,Rotor,91,82);Move(1,Rotor,90,76,Op.Move,1);
                if(HasPacks(1))for(int i=0;i<3;++i)Move(1,Jetpack,90+i*2,79,Op.Move,i);
                Until(2370);
                if(openRaid)
                {
                    for(int s=0;s<2;s++)
                    foreach(var plant in new[]{Yard,Workshop,Barracks})
                        Order(s,new Cmd{op=Op.Rally,ids=new[]{Find(s,plant).id},x=Opposite(s,57),z=Opposite(s,53)});
                }
                Move(0,Tempest,86,79,Op.AttackMove);
                Move(1,Tempest,74,77,Op.AttackMove);
                for(int i=0;i<2;i++)Move(1,Runner,73,77+i*3,Op.AttackMove,i);
                Move(1,Rotor,75,76,Op.AttackMove);
                // Sweep the crossing, then clear the forward airfield. Enemy
                // aircraft follow the formation as far as the first beacon.
                // The player can replace these ordinary orders immediately.
                if(HasPacks(0))for(int i=0;i<3;i++)
                {
                    Move(0,Jetpack,79,79+i*2,Op.Move,i);
                    Move(0,Jetpack,75,78+i*2,Op.Move,i,true);
                    Move(0,Jetpack,(openRaid?45:64)+2*i,openRaid?45:66,Op.Move,i,true);
                }
                if(HasPacks(1))for(int i=0;i<3;i++)Move(1,Jetpack,74,78+i*2,Op.AttackMove,i);
                w.SetAI(1,difficulty);
                return;
            }
            for(int s=0;s<2;s++)
            {
                Train(s,Crew(s),Engineer,Guard,Scout,Crew(s),Engineer);
                Train(s,Modular,Carrier,Runner,Lancer);
            }
            Ready(649,Hangar);
            for(int s=0;s<2;s++)
            {
                Order(s,new Cmd{op=Op.Research,index=1,ids=new[]{Find(s,Lab).id}});
                Train(s,Weaver); Train(s,Wisp,Glider);
            }
            Until(778);
            for(int s=0;s<2;s++)
            {
                Load(s,Modular,Crew(s));
                Load(s,Carrier,Engineer,Guard,Guard,Scout);
            }
            Until(1110);
            for(int s=0;s<2;s++)
            {
                Train(s,Bastion,Bastion);
                if(w.UsesAirOps)Train(s,Rotor);
                if(HasPacks(s))Train(s,Jetpack);
            }
            Until(1645);
            // The main yard builds a loaded column, then two heavy tanks.
            Await(()=>Find(0,Yard).queue.Length>0 || Find(1,Yard).queue.Length>0,45,"坦克");
            for(int s=0;s<2;s++)
            {
                if(CombinedArms.Count(Find(s,Carrier).manifest)!=4||Find(s,Modular).module!=Crew(s))
                    throw new InvalidOperationException($"装步集结失败 {s} {Find(s,Carrier).manifest:X} {Find(s,Modular).module}");
                void Deploy(Kind type,int x,int z,int index=0) =>
                    Move(s,type,Opposite(s,x),Opposite(s,z),Op.Move,index);
                Deploy(Bastion,79,80);Deploy(Bastion,80,78,1);
                Deploy(Runner,77,79);Deploy(Lancer,78,77);
                Deploy(Weaver,71,78);
                // Park at the mouth of the alley so unloaded infantry can reach the corner house.
                if(w.UsesManeuvers)Deploy(Carrier,73,w.UsesOperations?82:81);else Deploy(Carrier,74,79);
                Deploy(Modular,74,76);
                Deploy(Scout,79,82);Deploy(Guard,76,78);Deploy(Guard,75,77,1);
                // Leave the APC's west ramp and a lane to the corner house open.
                Deploy(Engineer,72,77);Deploy(Crew(s),70,81,Crew(s)==Guard?2:0);
                if(!w.UsesAirOps){Deploy(Wisp,76,85);Deploy(Glider,80,74);}
                else
                {
                    Deploy(Rotor,71,74);
                    if(HasPacks(s))Deploy(Jetpack,74,81);
                }
            }
            if(w.UsesAirOps)
            {
                // Stage the two flights at the junction just as control transfers.
                Until(2415);
                for(int s=0;s<2;++s)Move(s,Glider,Opposite(s,80),Opposite(s,74));
                Until(2458);
                for(int s=0;s<2;++s)Move(s,Wisp,Opposite(s,76),Opposite(s,85));
            }
            Until(2610);
            var view=w.View(0);
            if(w.Ended || view.players[0].spent<3000 || Find(0,Carrier).x<67 || Find(0,Modular).z<70)
                throw new InvalidOperationException("无法按时抵达街口");
            // Hand off two active patrols. Either can be redirected or stopped
            // from group 4. The order and both endpoints are replayable.
            Move(0,Wisp,84,78,Op.Patrol);
            Move(0,Glider,72,82,Op.Patrol);
            Move(1,Runner,81,82,Op.AttackMove);
            Move(1,Lancer,83,81,Op.AttackMove);
            Move(1,Bastion,85,84,Op.AttackMove);
            Move(1,Wisp,77,77,Op.AttackMove);
            Move(1,Glider,75,80,Op.AttackMove);
            w.SetAI(1,difficulty);
        }
    }
}
