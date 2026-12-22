using System.Collections.Generic;
using Tide.Sim;

namespace Tide.Client
{
    // Use the transport's existing unacknowledged commands as short-lived
    // reservations. No second queue and no speculative changes to the snapshot.
    internal static class ProductionOrders
    {
        static Def Recipe(Snapshot frame,int owner,Kind kind)=>
            Catalog.Get(kind,frame.players[owner].faction,frame);

        // Current grid conditions, assuming uninterrupted work. Unit recipes
        // already include the national modifier. Factory pulses are staggered.
        internal static float Seconds(Snapshot frame,int owner,Def d,int bonus)
        {
            var p=frame.players[owner];
            if(d.building)
                return d.ticks*(!p.Powered&&d.power<0?2:1)/(float)World.Hz;
            int period=p.Powered?1:frame.UsesNations&&p.faction==6?2:3;
            float rate=1f/period+(p.tech==2?1f/6:0f)+(p.Powered?bonus*.01f:0);
            return d.ticks/(World.Hz*rate);
        }

        // Only an idle producer's first pending order can start immediately.
        // Later batch clicks still reserve slots in Choose, including air bays.
        static bool StartsNow(Snapshot frame,IReadOnlyList<Cmd> pending,int index)
        {
            if(pending[index].ids?.Length!=1)return false;
            int id=pending[index].ids[0];
            var producer=frame.Find(id);
            if(producer.id==0||producer.queue?.Length>0)return false;
            for(int j=0;j<index;j++)
            {
                var prior=pending[j];
                if(prior.op==Op.Train&&prior.ids?.Length==1&&prior.ids[0]==id)return false;
            }
            return true;
        }

        internal static int Available(Snapshot frame,int owner,IReadOnlyList<Cmd> pending)
        {
            int budget=frame.players[owner].credits;
            if(pending==null)return budget;
            for(int i=0;i<pending.Count;i++)
            {
                var c=pending[i];
                // Cancellations cannot finance a purchase until confirmed.
                if(c.op==Op.Train&&frame.UsesVeterancy)
                {
                    if(!StartsNow(frame,pending,i))continue;
                    int cost=Recipe(frame,owner,c.kind).cost;
                    if(budget>=cost)budget-=cost;
                }
                else if(c.op==Op.Train||c.op==Op.Build)budget-=Recipe(frame,owner,c.kind).cost;
                else if(c.op==Op.Research)budget-=Catalog.ResearchCost;
            }
            return System.Math.Max(0,budget);
        }

        internal static int Choose(Snapshot frame,int owner,IReadOnlyList<Cmd> pending,Def product,int preferred=0)
        {
            int id=0,best=int.MaxValue;
            int slots=frame.UsesAirOps?AirOps.Slots(product.kind):0;
            for(int i=0;i<frame.EntityCount;i++)
            {
                var factory=frame.entities[i];
                if(factory.owner!=owner||factory.kind!=product.producer||factory.progress<1000)continue;
                int n=factory.queue?.Length??0,work=0,held=0;
                for(int j=0;j<n;j++)
                {
                    int t=Recipe(frame,owner,factory.queue[j]).ticks;
                    work+=j==0?t*(1000-factory.train)/1000:t;
                }
                bool sold=false;
                if(pending!=null)for(int j=0;j<pending.Count;j++)
                {
                    var c=pending[j];
                    if(c.op!=Op.Train&&c.op!=Op.Sell||c.ids==null||c.ids.Length!=1||c.ids[0]!=factory.id)continue;
                    if(c.op==Op.Sell){sold=true;break;}
                    n++;work+=Recipe(frame,owner,c.kind).ticks;
                    if(slots>0)held+=AirOps.Slots(c.kind);
                }
                if(sold||n>=Catalog.Capacity(frame))continue;
                if(slots>0&&AirOps.Assigned(frame,factory.id)+held+slots>AirOps.Bays)continue;
                if(factory.blocked)work+=40000;
                if(factory.waitingFunds)work++; // Break ties without starving a queue while funds recover.
                if(factory.id==preferred&&!factory.blocked)return factory.id;
                if(work>=best)continue;
                best=work;id=factory.id;
            }
            return id;
        }
    }
}
