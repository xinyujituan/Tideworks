using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tide.Net;
using Tide.Sim;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Tide.Client
{
    // Test clients only. Never keep requests, responses, paths, user identity
    // or control credentials. Timings use a monotonic clock in each process.
    internal sealed partial class ExchangeTrace
    {
        static long Stamp()=>Stopwatch.GetTimestamp();
        static double Ms(long a,long b)=>a>0&&b>=a?(b-a)*1000d/Stopwatch.Frequency:-1d;
        static string Num(double n)=>n.ToString("F4",CultureInfo.InvariantCulture);
        static string Span(long a,long b)=>Num(Ms(a,b));
        readonly long start=Stamp();
        readonly long utc=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        readonly List<Request> samples=new List<Request>(768);
        readonly Dictionary<int,long> commands=new Dictionary<int,long>(64);
        readonly List<Refresh> frames=new List<Refresh>(12288);
        Request active,received;
        long entered;
        int round;

        internal sealed class Request
        {
            internal int round,packet,baseTick,target,first,last,http,ack=-1,tick=-1;
            internal long sentBytes,gotBytes;
            internal long queued,open=Stamp(),sent,complete,polled,read,parsed,beginDecode,decoded,handed,drawn,maxGap;
            internal bool failed,lost,full,accepted,held;
            internal double server=-1;

            internal void Sending()=>sent=Stamp();
            // The Unity operation completion callback runs on the main thread.
            // It is an upper bound on arrival, never a raw network timestamp.
            internal void Observe(AsyncOperation op)
            {
                if(complete==0)complete=Stamp();
            }
            internal void Poll()
            {
                polled=Stamp();
                if(complete==0)complete=polled;
            }
            internal void Response(long status,long up,long down,string timing)
            {
                read=Stamp();
                http=(int)status;sentBytes=up;gotBytes=down;
                const string tag="tide;dur=";
                if(timing!=null&&timing.Length<=32&&timing.StartsWith(tag,StringComparison.Ordinal)
                    &&double.TryParse(timing.Substring(tag.Length),NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture,out double ms)&&ms>=0&&ms<60000)
                    server=ms;
            }
            internal void Parsed(PlayReply reply)
            {
                parsed=Stamp();failed=reply==null||!reply.ok;
                if(failed)return;
                ack=reply.seq;tick=reply.tick;
            }
            internal void DecodeStart(bool fullFrame){beginDecode=Stamp();full=fullFrame;}
            internal void Decoded()=>decoded=Stamp();
        }

        struct Refresh
        {
            public long began,gap,render,finish;
            public int tick,frame;
        }
        Refresh current;
        internal void StartRound()
        {
            commands.Clear();
            round++;
            active=received=null;
        }
        internal void Queued(int seq)=>commands[seq]=Stamp();
        internal Request Open(int packet,int baseline,Cmd[] batch,int target,bool lost)
        {
            var row=new Request{round=round,packet=packet,baseTick=baseline,target=target,lost=lost};
            if(batch.Length!=0)
            {
                row.first=batch[0].seq;
                row.last=batch[batch.Length-1].seq;
                commands.TryGetValue(row.first,out row.queued);
            }
            samples.Add(row);
            active=row;
            return row;
        }
        internal void Parsed(Request row,PlayReply reply)
        {
            row.Parsed(reply);
            active=null;
        }
        internal void Applied(Request row)
        {
            row.handed=Stamp();row.accepted=true;
            received=row;
        }
        internal void BeginFrame()
        {
            long now=Stamp(),gap=entered==0?0:now-entered;
            current=new Refresh{began=now,gap=gap,frame=Time.frameCount};
            entered=now;
            if(active!=null)active.maxGap=Math.Max(gap,active.maxGap);
        }
        internal void BeginRender()
        {
            current.render=Stamp();Phase("callbacks",current.render);
        }
        internal void Submitted(int tick)
        {
            if(current.began==0)return;
            current.finish=Stamp();
            Phase("overlay",current.finish);
            current.tick=tick;
            if(received!=null&&tick>=received.tick)
            {
                received.drawn=current.finish;
                received=null;
            }
            frames.Add(current);
            current=default;
        }
        internal void Save(string dir,bool rejoin)
        {
            string prefix=rejoin?"return-":"";
            WriteLoads(dir,prefix);
            using(var output=new StreamWriter(Path.Combine(dir,prefix+"exchange.csv"),false,new UTF8Encoding(false)))
            {
                output.WriteLine("processUtcMs,openedMs,round,packet,baseline,replyTick,ack,firstSeq,lastSeq,http,dropped,error,applied,full,sentBytes,receivedBytes,conditionMs,reportMs,queueMs,prepareMs,requestToMainMs,serverMs,mainToPollMs,readMs,jsonMs,decodeMs,applyMs,sceneMs,renderFromOpenMs,renderFromOrderMs,longestFrameMs,held");
                foreach(var r in samples)
                {
                    output.WriteLine(string.Join(",",utc,Span(start,r.open),r.round,r.packet,r.baseTick,r.tick,r.ack,r.first,r.last,
                        r.http,r.lost&&r.polled!=0?1:0,r.failed?1:0,r.accepted?1:0,r.full?1:0,r.sentBytes,r.gotBytes,r.target,
                        Span(r.open,r.polled),Span(r.queued,r.open),Span(r.open,r.sent),Span(r.sent,r.complete),Num(r.server),
                        Span(r.complete,r.polled),Span(r.polled,r.read),Span(r.read,r.parsed),Span(r.beginDecode,r.decoded),
                        Span(r.decoded,r.handed),Span(r.handed,r.drawn),Span(r.open,r.drawn),Span(r.queued,r.drawn),
                        Num(r.maxGap*1000d/Stopwatch.Frequency),r.held?1:0));
                }
            }
            using(var output=new StreamWriter(Path.Combine(dir,prefix+"display.csv"),false,new UTF8Encoding(false)))
            {
                output.WriteLine("processUtcMs,enteredMs,frame,tick,periodMs,updateMs,renderMs");
                foreach(var f in frames)
                    output.WriteLine(string.Join(",",utc,Span(start,f.began),f.frame,f.tick,Num(f.gap*1000d/Stopwatch.Frequency),
                        Span(f.began,f.render),Span(f.render,f.finish)));
            }
        }
    }
}
