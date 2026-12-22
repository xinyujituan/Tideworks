using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Tide.Client
{
    internal sealed partial class ExchangeTrace
    {
        // Optional monotonic spans for a network scene change. No player,
        // session, room or map contents are written. Work outside the test
        // run pays for null checks only.
        internal sealed class Load
        {
            readonly ExchangeTrace trace;
            readonly int match,map,index;
            readonly long begin;
            long prior,priorCpu,beginSlice,active;
            int sliceCount;
            internal void BeginSlice(long start){beginSlice=start;sliceCount++;}
            internal void Slice(long start,int percent)
            {
                long end=Stamp();
                active+=end-start;
                trace.slices.Add(new LoadSlice {index=index,match=match,map=map,percent=percent,frame=Time.frameCount,start=start,end=end});
                beginSlice=0;
            }
            readonly string pass;
            internal Load(ExchangeTrace owner,int mapId,string scope,int span)
            {
                trace=owner;match=owner.round;map=mapId;
                index=span;pass=scope;begin=prior=Stamp();
            }
            internal void Mark(string phase)
            {
                long now=Stamp();
                long cpu=sliceCount==0?now-begin:active+(beginSlice==0?0:now-beginSlice);
                trace.loadMarks.Add(new LoadMark
                {
                    match=match,map=map,pass=pass,phase=phase,index=index,
                    frame=Time.frameCount,begin=begin,prior=prior,at=now,work=cpu-priorCpu
                });
                prior=now;priorCpu=cpu;
            }
        }
        struct LoadMark
        {
            internal long begin,prior,at,work;
            internal int match,map,frame,index;
            internal string pass,phase;
        }
        struct LoadSlice
        {
            internal long start,end;
            internal int match,map,index,frame,percent;
        }
        readonly List<LoadSlice> slices=new List<LoadSlice>(160);
        int loadCounter;
        readonly List<LoadMark> loadMarks=new List<LoadMark>(96);
        internal Load StartLoad(int map,string phase)=>new Load(this,map,phase,++loadCounter);
        internal Load Activation;

        // Subdivide only the first presented frame of each entry. Keep
        // load.csv and display.csv on their original independent boundaries.
        struct Step
        {
            internal int round,map,frame;
            internal long from,to;
            internal string part;
        }
        readonly List<Step> activationSteps=new List<Step>(64);
        int activationFrame=-1,activationMap;
        long activationAt;
        internal void StartFirstFrame(int map)
        {
            activationFrame=current.frame;activationMap=map;activationAt=Stamp();
        }
        internal void Phase(string part,long timestamp=0)
        {
            if(current.began==0||current.frame!=activationFrame)return;
            long now=timestamp>0?timestamp:Stamp();
            activationSteps.Add(new Step{round=round,map=activationMap,frame=activationFrame,
                from=activationAt,to=now,part=part});
            activationAt=now;
        }
        void WriteLoads(string dir,string prefix)
        {
            using(var output=new StreamWriter(Path.Combine(dir,prefix+"activation.csv"),false,new UTF8Encoding(false)))
            {
                output.WriteLine("round,map,frame,stage,fromMs,toMs,elapsedMs");
                foreach(var step in activationSteps)
                    output.WriteLine(string.Join(",",step.round,step.map,step.frame,step.part,
                        Span(start,step.from),Span(start,step.to),Span(step.from,step.to)));
            }
            using(var steps=new StreamWriter(Path.Combine(dir,prefix+"slices.csv"),false,new UTF8Encoding(false)))
            {
                steps.WriteLine("round,map,segment,frame,progress,enteredMs,elapsedMs");
                foreach(var s in slices)
                    steps.WriteLine(string.Join(",",s.match,s.map,s.index,s.frame,s.percent,Span(start,s.start),Span(s.start,s.end)));
            }
            using(var file=new StreamWriter(Path.Combine(dir,prefix+"load.csv"),false,new UTF8Encoding(false)))
            {
                file.WriteLine("round,map,pass,segment,frame,stage,openedMs,stepMs,elapsedMs,activeMs");
                foreach(var m in loadMarks)
                    file.WriteLine(string.Join(",",m.match,m.map,m.pass,m.index,m.frame,m.phase,
                        Span(start,m.begin),Span(m.prior,m.at),Span(m.begin,m.at),Num(m.work*1000d/Stopwatch.Frequency)));
            }
        }
    }
}
