using System;
using System.IO;
using Tide.Net;
using Tide.Sim;

namespace Tide.Client
{
    // This limiter only steers idle reads. It never changes simulation ticks,
    // input dispatch, retries, sequence numbers or the accepted baseline.
    internal struct BattleCadence
    {
        int strain,clear;
        internal bool Throttled {get;private set;}
        internal double Interval => Throttled ? .196 : .092;
        internal void Sample(long bytes,int rtt,bool cellular)
        {
            bool pressured=bytes>=3150 && (cellular||rtt>=119);
            if(!Throttled)
            {
                strain=pressured?strain+1:0;
                if(strain>=3){Throttled=true;clear=0;}
                return;
            }
            // Once reads are less frequent each delta naturally grows. Do not
            // oscillate at the threshold or wait for the next match to recover.
            bool recovered=bytes<=1580 || !cellular&&rtt<=82;
            clear=recovered?clear+1:0;
            if(clear>=12){Throttled=false;clear=strain=0;}
        }
    }

    // The receiver publishes one synchronous, seat-filtered view at a time.
    // The active board may still display an older frame at a screen transition.
    // Neither that view nor the acknowledged delta baseline may be decoded into.
    internal sealed class SeatFrames
    {
        readonly Snapshot[] slots = new Snapshot[3];
        int cursor;
        internal int Created { get; private set; }
        internal int Reused { get; private set; }
        internal int CapacityPeak { get; private set; }
        internal int JournalAdded { get; private set; }

        internal void Release()
        {
            // Release per-seat queues, positions, fog and event history even
            // when the next game happens to have the same map and seed.
            Array.Clear(slots,0,slots.Length);
            cursor = 0;
        }

        Snapshot Next(Snapshot baseline, Snapshot displayed)
        {
            for (int n = 0; n < slots.Length; ++n)
            {
                int index = cursor;
                cursor = (cursor + 1) % slots.Length;
                var slot = slots[index];
                if (slot == null)
                {
                    Created++;
                    return slots[index] = new Snapshot();
                }
                if (ReferenceEquals(slot,baseline) || ReferenceEquals(slot,displayed)) continue;
                Reused++;
                return slot;
            }
            throw new InvalidOperationException("当前没有可写战场缓冲区");
        }

        internal Snapshot Decode(PlayReply packet, int seat, int map, int seed, bool fullRequired,
                                 Snapshot baseline, Snapshot displayed, ref int lastEvent)
        {
            if (packet == null || packet.seat != seat || seat < 0 || packet.baseline < -1 ||
                (packet.baseline >= 0 && (fullRequired || baseline == null || packet.baseline != baseline.tick)) ||
                (baseline != null && (packet.tick < baseline.tick || baseline.seat != seat ||
                    baseline.map != map || baseline.seed != seed)))
                throw new InvalidDataException("战场基线与当前席位不匹配");
            var result = FrameCodec.DecodeBase64Into(packet.frame, Next(baseline,displayed),
                                                     packet.baseline < 0 ? null : baseline);
            if (result.seat != seat || result.tick != packet.tick || result.map != map ||
                result.seed != seed || result.players == null || result.players.Length <= seat)
                throw new InvalidDataException("战场更新与当前房间不匹配");

            // A reconnect journal overlaps the last two seconds of the ordinary
            // live ring. Prepend only its missing prefix. Keep the live ring
            // intact for persistent markers on the map. Consumers of one-shot
            // sounds and notices have independent, monotonic event cursors.
            var live = result.events;
            var recent = packet.recent;
            int through = lastEvent;
            if (recent != null && recent.Length != 0)
            {
                int first = live.Length == 0 ? int.MaxValue : live[0].id;
                int begin = 0;
                while (begin < recent.Length && recent[begin].id <= through) ++begin;
                int end = begin;
                while (end < recent.Length && recent[end].id < first)
                {
                    if (recent[end].id <= through || recent[end].tick > result.tick)
                        throw new InvalidDataException("战况记录顺序不正确");
                    through = recent[end++].id;
                }
                if (end > begin)
                {
                    int extra = end - begin;
                    var joined = new SimEvent[extra + live.Length];
                    Array.Copy(recent,begin,joined,0,extra);
                    Array.Copy(live,0,joined,extra,live.Length);
                    result.events = joined;
                    JournalAdded += extra;
                }
            }
            if (live.Length != 0) through = Math.Max(through,live[live.Length-1].id);
            lastEvent = through;
            CapacityPeak = Math.Max(CapacityPeak,result.entities.Length);
            return result;
        }
    }
}
