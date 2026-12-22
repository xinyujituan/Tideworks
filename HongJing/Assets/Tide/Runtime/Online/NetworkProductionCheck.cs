#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.Linq;
using Tide.Sim;
using UnityEngine.UI;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        bool batchScenario;

        [Serializable]
        sealed class BatchCase
        {
            public int start,finish,first,second,firstJobs,secondJobs,charged,spent,cashDelta,orders,replays,retries,losses;
            public int mobileUnit,burstFirst,burstAck,burstReplay;
            public double drainMs;
            public bool unchanged;
        }

        IEnumerator PairProduction()
        {
            PairRequire(Game.Network && Game.Simulation==null && Game.View.UsesManeuvers && link.IsCheck,
                "two-plant-online-only");
            var report=pair.production=new BatchCase();
            var frame=Game.View;
            var core=frame.Renderable().First(e=>e.owner==Game.Self&&e.kind==Kind.Core);
            bool Ready(Kind k)=>Game.View.Renderable().Any(e=>e.owner==Game.Self&&e.kind==k&&e.progress==1000);
            yield return PairUntil("turbine-operating",()=>Ready(Kind.Turbine));
            for(int i=0;i<2;i++)
            {
                Cmd found=null;
                for(int a=9;a>=-8&&found==null;a--)
                for(int b=7;b>=-7;b--)
                {
                    int x=Rules.Snap(core.x)+(pairHost?-b:b),z=Rules.Snap(core.z)+(pairHost?-a:a);
                    if(x<2||z<2||x>=Game.Map.width-2||z>=Game.Map.height-2||
                       Rules.CanBuild(Game.Map,Game.View,Kind.Barracks,x,z)!="")continue;
                    found=new Cmd{op=Op.Build,x=x,z=z,kind=Kind.Barracks};break;
                }
                PairRequire(found!=null&&Command.Submit(found),"legal-barracks-"+i);
                yield return PairUntil("barracks-accepted-"+i,()=>link.Pending==0&&Game.Me.lastSeq>=found.seq);
            }
            int unitCost=CurrentDef(Kind.Guard).cost,cost=unitCost*10;
            yield return PairUntil("parallel-ready",()=>Game.Me.credits>=cost&&Game.Me.used<=Game.Me.power&&
                Game.View.Renderable().Count(e=>e.owner==Game.Self&&e.kind==Kind.Barracks&&e.progress==1000)==2,45);
            var plants=Game.View.Renderable().Where(e=>e.owner==Game.Self&&e.kind==Kind.Barracks).Select(e=>e.id).ToArray();
            report.first=plants[0];report.second=plants[1];
            PairClick("步兵");
            yield return PairUntil("production-visible",()=>category==1&&cardCount>=2&&!dirty&&capacity);
            PairClick("×5");
            yield return PairUntil("batch-enabled",()=>batchFive&&!dirty&&capacity);
            var button=cards.Take(cardCount).Single(card=>card.def.kind==Kind.Guard).portrait.GetComponentInParent<Button>();
            PairRequire(button&&button.interactable&&Outstanding!=null&&link.Pending==0&&
                PlantBonus(Kind.Barracks)==15,"production-card-live");
            if(pair.weak)yield return PairUntil("next-batch-response-lost",()=>link.Requests%50==49&&!link.Recovering,45);
            var before=Game.Me;int lost=link.Dropped,repeated=link.Repeats;
            report.start=link.Ack+1;report.finish=report.start+9;
            // Two separate clicks before any authoritative response. Each button
            // sends a five-job purchase via the normal client command path.
            button.onClick.Invoke();
            PairRequire(link.Pending==5,"five-commands-without-ack");
            button.onClick.Invoke();
            report.orders=link.Pending;
            int reserved=Game.View.UsesVeterancy?unitCost*plants.Length:cost;
            report.firstJobs=Outstanding.Count(c=>c.op==Op.Train&&c.kind==Kind.Guard&&c.ids[0]==report.first);
            report.secondJobs=Outstanding.Count(c=>c.op==Op.Train&&c.kind==Kind.Guard&&c.ids[0]==report.second);
            report.unchanged=Game.Me.credits==before.credits&&Game.Me.spent==before.spent&&
                plants.All(p=>(Game.View.Find(p).queue?.Length??0)==0);
            PairRequire(report.orders==10&&report.unchanged&&report.firstJobs==5&&report.secondJobs==5&&
                ProductionOrders.Available(Game.View,Game.Self,Outstanding)==before.credits-reserved,"no-client-debit-balanced-producers");
            RefreshHud();
            PairRequire(capacity.text.Contains("待确认 10"),"pending-orders-labelled");
            yield return PairPicture("05b-requests");
            yield return PairUntil("ten-approved",()=>link.Pending==0&&Game.Me.lastSeq>=report.finish);
            var after=Game.Me;
            // Delayed acknowledgements may arrive after one or more deliveries.
            int started=after.produced-before.produced+plants.Count(p=>(Game.View.Find(p).queue?.Length??0)>0);
            report.charged=Game.View.UsesVeterancy?started*unitCost:cost;
            report.spent=after.spent-before.spent;
            report.cashDelta=before.credits+after.gathered-before.gathered-after.credits;
            report.retries=link.Repeats-repeated;report.losses=link.Dropped-lost;
            PairRequire(link.Rejected==0&&started>=plants.Length&&report.spent==report.charged&&report.cashDelta==report.charged&&link.Ack==report.finish&&
                plants.Sum(p=>Game.View.Find(p).queue?.Length??0)+after.produced-before.produced==10,
                "ten-on-authority-one-charge-per-started-order");
            if(pair.weak)PairRequire(report.retries>=1&&report.losses==1,"batch-retransmitted-on-lost-reply");
            yield return PairUntil("pending-orders-cleared",()=>capacity&&!capacity.text.Contains("待确认"));
            yield return PairPicture("05c-balanced");
            PairClick("步兵");
            yield return PairUntil("return-to-deck",()=>category==0&&!dirty&&!batchFive);
            // Fill the outstanding command buffer in one frame, immediately
            // after production. The node still enforces its normal seat limit.
            var runner=Game.View.Renderable().First(e=>e.owner==Game.Self&&!Catalog.Get(e.kind).building&&e.kind!=Kind.Harvester);
            report.mobileUnit=runner.id;
            report.burstFirst=link.Ack+1;
            double sent=UnityEngine.Time.realtimeSinceStartupAsDouble;
            bool accepted=true;
            for(int n=0;n<64;n++)
            {
                var next=new Cmd{op=Op.Move,ids=new[]{runner.id},x=12+n%8,z=12+n/8};
                accepted&=Command.Submit(next)&&next.seq==report.burstFirst+n;
            }
            PairRequire(accepted&&link.Pending==64,"full-64-command-buffer");
            yield return PairUntil("burst-drained",()=>link.Pending==0&&link.Ack>=report.burstFirst+63);
            report.drainMs=(UnityEngine.Time.realtimeSinceStartupAsDouble-sent)*1000;
            report.burstAck=link.Ack-report.burstFirst+1;
            PairRequire(report.burstAck==64&&link.Rejected==0,"all-64-orders-confirmed");
        }

        void PairProductionReplay()
        {
            var issue=pair.production;
            var jobs=Game.Record.actions.Where(a=>a.seat==pair.seat&&a.cmd!=null&&a.cmd.seq>=issue.start&&a.cmd.seq<=issue.finish)
                .Select(a=>a.cmd).ToArray();
            issue.replays=jobs.Length;
            PairRequire(jobs.Length==10&&jobs.All(c=>c.op==Op.Train&&c.kind==Kind.Guard&&c.ids.Length==1)&&
                jobs.Select(c=>c.seq).SequenceEqual(Enumerable.Range(issue.start,10))&&
                jobs.Count(c=>c.ids[0]==issue.first)==5&&jobs.Count(c=>c.ids[0]==issue.second)==5,
                "ten-replay-jobs-contiguous-and-split");
            var movement=Game.Record.actions.Where(a=>a.seat==pair.seat&&a.cmd!=null&&
                a.cmd.seq>=issue.burstFirst&&a.cmd.seq<issue.burstFirst+64).Select(a=>a.cmd).ToArray();
            issue.burstReplay=movement.Length;
            PairRequire(movement.Length==64&&movement.Select((cmd,n)=>cmd.seq==issue.burstFirst+n&&cmd.op==Op.Move&&
                cmd.ids.Length==1&&cmd.ids[0]==issue.mobileUnit&&cmd.x==12+n%8&&cmd.z==12+n/8).All(ok=>ok),
                "64-ordered-waypoints-replayed-once");
        }
    }
}
#endif
