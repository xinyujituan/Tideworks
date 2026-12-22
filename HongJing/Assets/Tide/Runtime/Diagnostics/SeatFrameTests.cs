#if !TIDE_PUBLIC
using System;
using System.IO;
using Tide.Net;
using Tide.Sim;

namespace Tide.Client
{
    // Executed by the independent player and by Tests/WinViews. No account or
    // game service. All ordinary frames are real, per-seat world snapshots.
    internal static class SeatFrameTests
    {
        internal static PlayReply Packet(Snapshot current, Snapshot previous)
            => new PlayReply {
                ok=true, seat=current.seat, tick=current.tick, baseline=previous?.tick??-1,
                frame=FrameCodec.EncodeBase64(current,previous)
            };

        internal static void Run(Action<bool,string> check)
        {
            BattleCadence pacing=default;
            for(int i=0;i<40;i++)pacing.Sample(6100,52,false);
            check(pacing.Interval<.1,"healthy burst keeps full idle update rate");
            pacing.Sample(6400,172,false);
            pacing.Sample(6300,146,false);
            check(!pacing.Throttled,"short latency spike does not toggle cadence");
            pacing.Sample(4300,139,false);
            check(pacing.Interval>.19&&pacing.Interval<=.2,"sustained large slow deltas back off to five idle reads");
            for(int i=0;i<11;i++)pacing.Sample(6100,67,false);
            check(pacing.Throttled,"hold long enough to avoid oscillation");
            pacing.Sample(5610,47,false);
            check(!pacing.Throttled,"good link reopens full update rate");
            for(int i=0;i<3;i++)pacing.Sample(5870,47,true);
            check(pacing.Throttled,"cellular budget at high traffic");
            for(int i=0;i<12;i++)pacing.Sample(971,157,true);
            check(!pacing.Throttled,"small cellular updates keep responsive cadence");
            const int seed=42;
            var game=World.Benchmark(1000,200,seed);
            game.MaintainBenchmark=true;
            var pool=new SeatFrames();
            Snapshot previous=null, accepted=null, pinned=null;
            string first="", stable="";
            int through=0, frames=0, deltas=0, missed=0, gaps=0;
            bool exact=true, clear=true, isolated=true, retained=true, queued=false;
            int min=int.MaxValue,max=0;
            for(int i=0;i<70;i++)
            {
                for(int t=0;t<2;t++)game.Step();
                if(i==6||i==26||i==27||i==41){missed++;continue;}
                var source=game.View(0);
                bool full=i==0||i==32;
                var message=Packet(source,full?null:previous);
                if(!full)deltas++;
                var incoming=pool.Decode(message,0,5,seed,full,accepted,pinned,ref through);
                if(previous!=null && source.tick-previous.tick>2)gaps++;
                string copy=FrameCodec.EncodeBase64(incoming);
                exact&=copy==FrameCodec.EncodeBase64(source) && incoming.EntityCount==source.EntityCount;
                if(accepted!=null)
                {
                    retained&=stable==FrameCodec.EncodeBase64(accepted);
                    isolated&=!ReferenceEquals(accepted,incoming) && !ReferenceEquals(incoming.entities,accepted.entities) &&
                        !ReferenceEquals(incoming.players,accepted.players) && !ReferenceEquals(incoming.fog,accepted.fog);
                    for(int k=0;k<incoming.EntityCount;k++)
                    {
                        var item=incoming.entities[k];
                        if(item.queue==null||item.queue.Length==0)continue;
                        queued=true;
                        isolated&=!ReferenceEquals(item.queue,accepted.Find(item.id).queue);
                    }
                }
                for (int k=incoming.EntityCount;k<incoming.entities.Length;++k)
                    clear&=incoming.entities[k].id==0 && incoming.entities[k].queue==null;
                min=Math.Min(min,incoming.EntityCount);max=Math.Max(max,incoming.EntityCount);
                if(pinned==null){pinned=incoming;first=copy;}
                else retained&=first==FrameCodec.EncodeBase64(pinned);
                stable=copy;
                previous=source;
                accepted=incoming;
                frames++;
            }
            check(frames==66 && deltas==64 && exact,"66 filtered views match exact encoding across full and delta frames");
            check(missed==4&&gaps==3,"delta recovery across three gaps without advancing a missing baseline");
            check(pool.Created==3 && pool.Reused==63 && min>0 && max<=pool.CapacityPeak,
                "three receive buffers reused "+pool.Reused+" times, active "+min+" to "+max+", capacity "+pool.CapacityPeak);
            check(retained&&isolated,"displayed seat and previous baseline remain unchanged");
            check(queued,"training queues were present during memory ownership checks");
            check(clear,"unused buffer tails contain no entities or queues");

            int cursor=through;
            bool Reject(PlayReply candidate,bool requireFull=false)
            {
                try { pool.Decode(candidate,0,5,seed,requireFull,accepted,pinned,ref through);return false; }
                catch(InvalidDataException)
                {
                    return cursor==through && first==FrameCodec.EncodeBase64(pinned) && stable==FrameCodec.EncodeBase64(accepted);
                }
            }
            check(Reject(Packet(pinned,null)),"delayed old frame leaves current view and journal intact");
            game.Step();
            var next=game.View(0);
            var update=Packet(next,previous);
            check(Reject(update,true),"full resync refuses a delta");
            update.baseline--;
            check(Reject(update),"wrong delta baseline is not presented");
            var other=Packet(game.View(1),null);
            other.seat=0;
            check(Reject(other),"mismatched seat in a full view retains the visible board");
            var resumed=pool.Decode(Packet(next,null),0,5,seed,true,accepted,pinned,ref through);
            check(FrameCodec.EncodeBase64(next)==FrameCodec.EncodeBase64(resumed),
                "fresh valid keyframe recovers the scratched slot");
            pool.Release();
            int second=0;
            var changed=pool.Decode(Packet(game.View(1),null),1,5,seed,true,null,pinned,ref second);
            check(changed.seat==1 && first==FrameCodec.EncodeBase64(pinned) && pool.Created==4 &&
                !ReferenceEquals(changed.entities,resumed.entities),"seat change releases old storage");

            // Explicit event fixture. History overlaps the two-second live tail.
            // A second delivery must retain the on-map tail without replaying the prefix.
            Snapshot sample=game.View(0);
            SimEvent Item(int id)=>new SimEvent {id=id,tick=sample.tick-7+id,kind=EventKind.Ping,owner=0,x=11,z=11};
            sample.events=new[]{Item(4),Item(5)};
            var recovery=Packet(sample,null);
            recovery.recent=new[]{Item(1),Item(2),Item(3),Item(4),Item(5)};
            pool.Release();
            int journal=1;
            var merged=pool.Decode(recovery,0,5,seed,true,null,null,ref journal);
            check(merged.events.Length==4 && merged.events[0].id==2 && merged.events[1].id==3 &&
                merged.events[2].id==4 && merged.events[3].id==5 && journal==5,"overlap adds only missing history");
            var repeated=pool.Decode(recovery,0,5,seed,true,merged,merged,ref journal);
            check(repeated.events.Length==2 && repeated.events[0].id==4 && repeated.events[1].id==5 &&
                journal==5 && merged.events.Length==4 && pool.JournalAdded==2,"resubmission preserves only the live map markers");
        }
    }
}
#endif
