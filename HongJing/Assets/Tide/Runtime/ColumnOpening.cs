using System;
using System.Linq;
using Tide.Sim;

namespace Tide.Client
{
    // Snowtown centre road. The paid prelude is part of the saved game and
    // the replay. There are no fabricated units or scripted attack results.
    public static class ColumnOpening
    {
        public static MatchConfig Config(int player=0,int opponent=1)=>new MatchConfig
        {
            map=SnowTown.Id,victory=1,seed=42019,credits=5000,
            seats=new[]{new Seat{name="指挥官",team=0,faction=player},new Seat{name="灰塔",team=1,faction=opponent,style=1}}
        };

        public static void Play(World w,int difficulty=2)
        {
            if(w==null||w.Tick!=0||w.Map.id!=SnowTown.Id||!w.UsesBarracks)
                throw new InvalidOperationException("雪镇突击需要当前规则下的全新战场");
            void Step(int steps){while(steps-->0&&!w.Ended)w.Step();}
            int Coord(int seat,int x)=>seat==0?x:SnowTown.Size-1-x;
            var frame=new Snapshot();
            w.FillNetworkView(0,frame);
            int Duration(Kind type,int minimum)=>Math.Max(minimum,
                Math.Max(Catalog.Get(type,frame.players[0].faction,frame).ticks,
                         Catalog.Get(type,frame.players[1].faction,frame).ticks));
            int Produced(int s)
            {
                w.FillNetworkView(s,frame);
                return frame.players[s].produced;
            }
            void Submit(int side,Cmd c)
            {
                c.tick=w.Tick;var fail=w.Submit(side,c);
                if(!string.IsNullOrEmpty(fail))throw new InvalidOperationException(w.Tick+" seat "+side+" "+c.kind+" "+c.op+" "+fail);
            }
            void Both(Kind type,int u,int v)
            {
                for(int side=0;side<2;side++)
                {
                    var snap=w.View(side);
                    int x=Coord(side,u),z=Coord(side,v);
                    int score=int.MaxValue,bestX=-1,bestZ=-1;
                    for(int i=0;i<w.Map.width;i++)for(int j=0;j<w.Map.height;j++)
                    {
                        int dist=(i-x)*(i-x)+(j-z)*(j-z);
                        if(dist>=score||Rules.CanBuild(w.Map,snap,type,i,j)!="")continue;
                        score=dist;bestX=i;bestZ=j;
                    }
                    if(bestX<0)throw new InvalidOperationException("雪镇缺少合法建造位置 "+type);
                    Submit(side,new Cmd{op=Op.Build,kind=type,x=bestX,z=bestZ});
                }
            }
            int Id(int s,Kind k)=>w.View(s).entities.First(e=>e.owner==s&&e.kind==k).id;
            void Gather(int s,Kind k,int x,int z)=>Submit(s,new Cmd{op=Op.Rally,ids=new[]{Id(s,k)},x=Coord(s,x),z=Coord(s,z)});
            void Train(int s,params Kind[] types)
            {
                foreach(var k in types)
                {
                    var f=Catalog.Get(k,frame.players[s].faction,frame).producer;
                    Submit(s,new Cmd{op=Op.Train,ids=new[]{Id(s,f)},kind=k});
                }
            }
            void Forward(int s,int x,int z,Op op=Op.Move)
            {
                var ids=w.View(s).entities.Where(e=>e.owner==s&&!Catalog.Get(e.kind).building&&e.kind!=Kind.Harvester).Select(e=>e.id).ToArray();
                Submit(s,new Cmd{op=op,ids=ids,x=Coord(s,x),z=Coord(s,z)});
            }
            // All positions are suggestions on the live map. Build through the same
            // economic, technology and fog checks as a player on each side.
            Both(Kind.Turbine,16,10);Step(Duration(Kind.Turbine,105));
            Both(Kind.Barracks,11,16);Step(Duration(Kind.Barracks,123));
            Both(Kind.Yard,11,6);Step(Duration(Kind.Yard,167));
            Both(Kind.Lab,16,6);Both(Kind.Workshop,6,6);Step(Duration(Kind.Workshop,Duration(Kind.Lab,183)));
            for(int s=0;s<2;s++)
            {
                Submit(s,new Cmd{op=Op.Research,index=1,ids=new[]{Id(s,Kind.Lab)}});
                Gather(s,Kind.Yard,23,21);Gather(s,Kind.Workshop,20,20);Gather(s,Kind.Barracks,21,23);
                Forward(s,22,25);
                Train(s,Kind.Bastion,Kind.Lancer,Kind.Mender,Kind.Surge,Kind.Bastion,Kind.Lancer,Kind.Bastion,Kind.Bastion);
                Train(s,Kind.Weaver,Kind.Rook,Kind.Weaver);
                Train(s,Kind.Guard,Kind.Scout,Kind.Guard,Kind.Guard,Kind.Scout,Kind.Guard);
            }
            int limit=w.Tick+115*World.Hz;
            while(!w.Ended && w.Tick<limit &&
                (Produced(0)<17||Produced(1)<17))Step(10);
            Step(Math.Max(1889-w.Tick,3*World.Hz));
            Forward(0,25,25);Forward(1,25,25);
            Step(111);
            Forward(0,36,35,Op.AttackMove);
            Forward(1,36,35,Op.AttackMove);
            Step(24);
            var own=w.View(0);
            if(w.Ended||own.players[0].spent<2900||
                own.entities.Count(e=>e.owner==0&&e.kind==Kind.Bastion)<2||
                !own.entities.Any(e=>e.owner==0&&e.kind==Kind.Guard))
                throw new InvalidOperationException("装甲编队未能完成集结");
            w.SetAI(1,difficulty);
        }
    }
}
