using System;
using System.Linq;
using Tide.Sim;

namespace Tide.Client
{
    // The fast opening only issues regular orders. Shared by the interactive
    // client, the editor contact review and the deterministic replay test.
    public static class HarborOpening
    {
        public static MatchConfig Config(int player=0,int opponent=1)=>new MatchConfig {
            map=0, credits=2500, seed=42, victory=1,
            seats=new[]{
                new Seat{name="指挥官",team=0,faction=player},
                new Seat{name="燃帆",team=1,faction=opponent,style=2}
            }
        };

        public static bool CombatUnit(EntityState e) =>
            e.owner >= 0 && !Catalog.Get(e.kind).building && Catalog.Get(e.kind).damage > 0;

        static int[] Team(World w,int seat) => w.View(seat).entities
            .Where(e=>e.owner==seat && CombatUnit(e)).Select(e=>e.id).ToArray();

        static void Issue(World w,int side,Cmd c)
        {
            c.tick=w.Tick;
            string error=w.Submit(side,c);
            if(error!="")throw new InvalidOperationException($"盐港开场 {side} / {c.op} / {c.kind} / {w.Tick} / {error}");
        }

        static void Advance(World w,int tick)
        {
            while(w.Tick<tick&&!w.Ended)w.Step();
            if(w.Ended)throw new InvalidOperationException("开场已结束");
        }

        // The editor's alternate camera sequence starts from the same paid
        // build. Its original eleven-unit close-up uses a shorter training list.
        public static void PrepareContact(World w) => Prepare(w,true);

        static void Prepare(World w,bool contact)
        {
            if(w==null||w.Tick!=0||w.Map.id!=0||!w.UsesBarracks)
                throw new InvalidOperationException("盐港开场需要当前规则的新对局");
            var frame=new Snapshot();
            int One(int seat,Kind kind)
            {
                w.FillNetworkView(seat,frame);
                for(int i=0;i<frame.EntityCount;i++)
                {
                    var e=frame.entities[i];
                    if(e.owner==seat&&e.kind==kind&&e.progress==1000)return e.id;
                }
                throw new InvalidOperationException("盐港建筑未完工 "+kind);
            }
            int Strength(int seat)
            {
                w.FillNetworkView(seat,frame);
                int n=0;
                for(int i=0;i<frame.EntityCount;i++)
                    if(frame.entities[i].owner==seat&&CombatUnit(frame.entities[i]))++n;
                return n;
            }
            void Pair(Kind kind,int x,int z)
            {
                for(int s=0;s<2;s++)
                    Issue(w,s,new Cmd{op=Op.Build,kind=kind,x=s==0?x:64-x,z=s==0?z:64-z});
            }
            void Complete(Kind kind)
            {
                w.FillNetworkView(0,frame);
                int duration=Math.Max(Catalog.Get(kind,frame.players[0].faction,frame).ticks,
                    Catalog.Get(kind,frame.players[1].faction,frame).ticks);
                Advance(w,w.Tick+duration);
                for(int s=0;s<2;s++)One(s,kind);
            }
            Pair(Kind.Turbine,11,15);
            Complete(Kind.Turbine);
            Pair(Kind.Barracks,14,4);
            Complete(Kind.Barracks);
            Pair(Kind.Yard,8,6);
            for(int s=0;s<2;s++)
            {
                var source=new[]{One(s,Kind.Barracks)};
                Issue(w,s,new Cmd{op=Op.Rally,ids=source,x=s==0?19:45,z=s==0?14:45});
                for(int i=0;i<(contact&&s==0?5:6);i++)
                    Issue(w,s,new Cmd{op=Op.Train,ids=source,kind=i<2?Kind.Scout:Kind.Guard});
            }
            Complete(Kind.Yard);
            Pair(Kind.Workshop,4,7);
            for(int s=0;s<2;s++)
            {
                var source=new[]{One(s,Kind.Yard)};
                Issue(w,s,new Cmd{op=Op.Rally,ids=source,x=s==0?16:44,z=s==0?11:45});
                for(int i=0;i<(s==1?4:contact?2:3);i++)
                    Issue(w,s,new Cmd{op=Op.Train,ids=source,kind=Kind.Lancer});
            }
            // Both sides pay the standard prices. Keep the cut after the
            // longer production line has actually delivered its fourth car.
            int deadline=w.Tick+55*World.Hz;
            while(w.Tick<deadline && (Strength(0)<(contact?11:13)||Strength(1)<14))
                Advance(w,w.Tick+5);
            Advance(w,Math.Max(1009,w.Tick+3*World.Hz));
            if(Strength(0)!=(contact?11:13)||Strength(1)!=14)
                throw new InvalidOperationException("盐港部队未能按时集结");
        }

        internal static void Play(World w,int difficulty=2)
        {
            void Order(int seat,Cmd c)=>Issue(w,seat,c);
            void AdvanceTo(int tick)=>Advance(w,tick);
            Prepare(w,false);
            int[] allies=Team(w,0);
            // Scouts cover the bend. Leave the service road open for the rear group.
            var assembly=new (float x,float z)[] {
                (14.43f,10.82f),(15.55f,7.07f),(18.16f,7.81f),(13.41f,7.93f),
                (15.16f,14.18f),(17.74f,15.12f),(19.98f,14.12f),
                (15.38f,17.67f),(18.74f,17.88f),(16.74f,21.71f),
                (19.56f,20.31f),(17.12f,11.08f),(20.14f,11.32f)
            };
            if(w.UsesOperations)
            {
                // Keep two lancers with the four guards without relying on traffic to hold them back.
                assembly[0]=(14.43f,13.63f);
                assembly[7]=(15.38f,10.01f);
                assembly[12]=(19.26f,9.41f);
            }
            for (int j=0;j<allies.Length;j++)
            {
                if(j==10)AdvanceTo(1010);
                var at=assembly[j%assembly.Length];
                Order(0,new Cmd{op=Op.Move,ids=new[]{allies[j]},x=at.x,z=at.z});
            }
            AdvanceTo(1010);
            var others=Team(w,1);
            for(int j=0;j<others.Length;++j)
            {
                float x=16.864f+j%4*2.387f+j/4*.476f;
                float z=27.737f+j/4*2.88f+(j%2)*1.132f;
                if(j==3)z-=3.13f;
                if(j==6)z-=4.36f;
                if(j==7){x=25.73f;z=22.41f;}
                if(j==10){x=27.19f;z=20.26f;}
                if(j==13){x=28.32f;z=19.58f;}
                if(j==11)AdvanceTo(w.Tick+1);
                Order(1,new Cmd{op=Op.Move,ids=new[]{others[j]},x=x,z=z});
            }
            AdvanceTo(w.Tick+280);
            for(int k=0;k<3;k++)
            {
                var wing=others.Where((id,i)=>i%3==k).ToArray();
                if(wing.Length!=0)Order(1,new Cmd{op=Op.AttackMove,ids=wing,x=14+k*3,z=10+k});
            }
            int last=w.Tick+200;
            var view=new Snapshot();
            do
            {
                AdvanceTo(w.Tick+1);
                w.FillNetworkView(0,view);
                bool seen=false;
                for(int i=0;i<view.EntityCount;++i)
                {
                    var unit=view.entities[i];
                    if(unit.owner==1&&CombatUnit(unit)){seen=true;break;}
                }
                if(seen)break;
            } while(w.Tick<last);
            AdvanceTo(w.Tick+4);
            view=w.View(0);
            var reserve=new (float x,float z)[]{(15.02f,13.71f),(17.33f,12.51f),(19.33f,10.47f),(16.98f,15.73f)};
            for(int j=0;j<Math.Min(4,allies.Length);++j)
            {
                if(view.Find(allies[j]).id==0)continue;
                var site=reserve[j];
                Order(0,new Cmd{op=Op.Move,ids=new[]{allies[j]},x=site.x,z=site.z});
                // Two guards stay at the ramp with clear lanes back to the core.
                if(j==1||j==2)continue;
                Order(0,new Cmd{op=Op.AttackMove,ids=new[]{allies[j]},x=16+j,z=24-j*.4f,append=true});
            }
            for(int k=0;k<3;k++)
            {
                var wing=allies.Skip(4).Where((id,i)=>i%3==k && view.Find(id).id!=0).ToArray();
                if(wing.Length!=0)Order(0,new Cmd{op=Op.AttackMove,ids=wing,x=15.88f+k*2.8f,z=26.45f-k*1.37f});
            }
            w.SetAI(1,difficulty);
        }
    }
}
