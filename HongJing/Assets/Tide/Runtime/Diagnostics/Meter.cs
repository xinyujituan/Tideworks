#if !TIDE_PUBLIC
using System;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Unity.Profiling;
using Tide.Sim;
using Debug=UnityEngine.Debug;

namespace Tide.Client
{
    // One observation per real rendered frame, timed without the fixed-step clamp.
    // This path is opt-in and doesn't use the player's settings, accounts, or replay folder.
    public sealed partial class TideGame
    {
        [Serializable] sealed class Quantiles
        {
            public int n;
            public double mean,min,p50,p95,p99,max,over16,over33,over40,over50;
        }
        // Histograms in 0.01 ms buckets, with the precise maximum retained for stalls > one second.
        sealed class Distribution
        {
            readonly int[] bucket=new int[100001];
            int count,over16,over33,over40,over50;
            double sum,min=double.MaxValue,max;
            public void Push(double value)
            {
                if(value<0||double.IsNaN(value)||double.IsInfinity(value))return;
                int i=(int)Math.Min(100000,Math.Round(value*100));
                bucket[i]++;count++;sum+=value;
                if(value<min)min=value;
                if(value>max)max=value;
                if(value>1000.0/60)over16++;
                if(value>1000.0/30)over33++;
                if(value>40)over40++;
                if(value>50)over50++;
            }
            double P(double ratio)
            {
                int rank=(int)Math.Ceiling(count*ratio);
                for(int j=0;j<bucket.Length;j++)if((rank-=bucket[j])<=0)return j*.01;
                return max;
            }
            public Quantiles Finish()=>count==0?new Quantiles():new Quantiles{
                n=count,mean=sum/count,min=min,max=max,p50=P(.5),p95=P(.95),p99=P(.99),
                over16=over16/(double)count,over33=over33/(double)count,over40=over40/(double)count,over50=over50/(double)count};
        }
        [Serializable] sealed class MeasureResult
        {
            public string version,rule,engine,platform,processor,gpu,graphics,mode,quality,scenario;
            public int width,height,seats=8,seed=42,workers,deviceRamMB,gpuRamMB,desiredUnits,desiredBuildings,scenarioId;
            public bool reveal,refill,rendered,completed;
            public int drawnMin=int.MaxValue,structuresMin=int.MaxValue,framesAtScale,framesAtScale2000;
            public int sampledSeconds,fromTick,toTick,drawnPeak,structuresPeak,unitsMin=int.MaxValue,unitsMax,
                buildingsMin=int.MaxValue,buildingsMax,drawOpsPeak,particlesPeak,frameWith1000,frameWith2000,frameCount,issued,acknowledged,
                spawns,produced,ore,kills,extraUnits,extraBuildings,extraCredits,extraOre,gc0,gc1,gc2,errors,drawCounterSamples;
            public long damage,movement,visibility,aiDecisions,qpcHz,qpcStart,qpcEnd;
            public double seconds,averageFps,hertz,avgUnits,avgBuildings,avgDrawn,avgDrawnBuildings,avgDrawOps,avgRecorderDraws,managedStartMB,managedMaxMB,allocatedMaxMB;
            public Quantiles wall,step,frameTimingCpu,frameTimingGpu,submission;
            public Quantiles inputMs,simulationMs,acceptMs,hudMs,drawMs,renderMs,betweenMs,observerMs;
        }
        sealed class MeterState
        {
            public readonly MeasureResult data=new MeasureResult();
            public readonly Distribution wall=new Distribution(),step=new Distribution(),cpu=new Distribution(),gpu=new Distribution(),intent=new Distribution();
            public readonly FrameTiming[] timing=new FrameTiming[1];
            public ProfilerRecorder draws;
            public StreamWriter rows,stalls;
            public long qpc,boundary;
            public readonly Distribution[] phases=Array.ConvertAll(phaseNames,_=>new Distribution());
            public string folder;
            public double start,previous,begin,warm,period,second,peak,sumDt;
            public int secFrames,secSteps,secLong,group,calibration,previousCollected,previousMade,previousKills;
            public int baseReinf,baseBuild,baseGrant,baseOre,baseSpawn;
            public long baseMovement,baseDamage,baseView,baseAI;
            public bool live,done;
            public readonly int[] gc=new int[3];
            public double maxStep,sumStep;
            public ulong lastStamp;
        }
        static readonly string[] phaseNames={"between","input","advance","accept","hud","draw","observer","render"};
        MeterState meter;
        partial void SamplePhase(int index)
        {
            var m=meter;
            if(m==null||!m.live||m.done)return;
            long q=MeterStamp();
            if(m.boundary>0)
            {
                double ms=(q-m.boundary)*(1000.0/m.data.qpcHz);
                m.phases[index].Push(ms);
                if(ms>16.667)NoteDelay(phaseNames[index],ms,m.boundary,q);
            }
            m.boundary=q;
        }
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long value);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryPerformanceFrequency(out long value);
        static long MeterStamp(){QueryPerformanceCounter(out long q);return q;}
        static long MeterFrequency(){QueryPerformanceFrequency(out long hz);return hz;}
#else
        static long MeterStamp()=>Stopwatch.GetTimestamp();
        static long MeterFrequency()=>Stopwatch.Frequency;
#endif
        void NoteDelay(string kind,double ms,long from,long to)
        {
            meter.stalls.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3:F3},{4},{5},{6}",kind,from,to,ms,Time.frameCount,Game.Simulation.Tick,GC.CollectionCount(0)-meter.gc[0]));
        }
        static int ReadInt(string[] a,string key,int fallback,int min,int max)
        {
            int i=Array.IndexOf(a,key);
            if(i<0||i+1>=a.Length||!int.TryParse(a[i+1],NumberStyles.Integer,CultureInfo.InvariantCulture,out int x))return fallback;
            return Math.Max(min,Math.Min(max,x));
        }
        partial void LaunchMeter(ref bool began)
        {
            var args=Environment.GetCommandLineArgs();
            if(Array.IndexOf(args,"-tidePerf")<0)return;
            began=true;
            meter=new MeterState();
            var m=meter;var r=m.data;
            int count=ReadInt(args,"-tidePerf",1000,250,2000);
            int scenario=ReadInt(args,"-tideScenario",0,0,3);
            m.period=ReadInt(args,"-tideSeconds",30,4,6800);
            m.warm=ReadInt(args,"-tideWarm",6,3,30);
            Options.quality=Array.IndexOf(args,"-tideLow")>=0?0:1;
            Options.fps=ReadInt(args,"-tideLimit",120,60,240);
            Options.music=Options.sfx=0;
            Options.Apply();Configure();
            r.rule=World.RulesVersion;r.version=Application.version;r.engine=Application.unityVersion;
            r.mode=proofSurface?"URP-RenderTexture":"Player-window";
            r.platform=SystemInfo.operatingSystem;r.processor=SystemInfo.processorType;r.workers=SystemInfo.processorCount;
            r.gpu=SystemInfo.graphicsDeviceName;r.graphics=SystemInfo.graphicsDeviceVersion;
            r.deviceRamMB=SystemInfo.systemMemorySize;r.gpuRamMB=SystemInfo.graphicsMemorySize;
            r.quality=Options.quality==0?"low":"detail";
            r.width=Screen.width;r.height=Screen.height;
            r.desiredUnits=count;r.desiredBuildings=count/5;r.reveal=Array.IndexOf(args,"-tideFog")<0;
            r.scenarioId=scenario;r.scenario=BenchNames[scenario];
            r.refill=Array.IndexOf(args,"-tideAttrition")<0;
            m.folder=Path.Combine(Application.persistentDataPath,"Reports","meter-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Directory.CreateDirectory(m.folder);
            Debug.Log("[TIDE-METER] "+m.folder);
            Application.logMessageReceived+=MeterIssue;
            m.rows=new StreamWriter(Path.Combine(m.folder,"plot.csv"),false,new System.Text.UTF8Encoding(false)){AutoFlush=true};
            m.rows.WriteLine("elapsed,timeTicks,frames,meanFrameMs,maxFrameMs,framesOver16ms,steps,meanStepMs,maxStepMs,livingUnits,buildings,visibleUnits,visibleBuildings,submittedWorldDraws,particles,managedMB,allocatedMB,gc0,commands,accepted,damage,movement,vision,spawned,refills");
            m.stalls=new StreamWriter(Path.Combine(m.folder,"stalls.csv"),false,new System.Text.UTF8Encoding(false));
            m.stalls.WriteLine("kind,fromQpc,toQpc,elapsedMs,frame,tick,gc");
            StartBenchmark(count,scenario,r.reveal);
            Game.Simulation.MaintainBenchmark=r.refill;
            Game.Timed+=MeasureStep;
            try {m.draws=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1);} catch(InvalidOperationException){}
            m.start=Time.realtimeSinceStartupAsDouble;

        }
        void MeterIssue(string log,string trace,LogType kind)
        {
            if(meter!=null&&(kind==LogType.Error||kind==LogType.Assert||kind==LogType.Exception))meter.data.errors++;
        }
        void MeasureStep(double value)
        {
            var m=meter;
            if(m==null||!m.live||m.done)return;
            if(value>=16.667)
            {
                long now=MeterStamp();
                NoteDelay("step",value,now-(long)(value*m.data.qpcHz*.001),now);
            }
            m.step.Push(value);m.secSteps++;m.maxStep=Math.Max(m.maxStep,value);m.sumStep+=value;
        }
        void CalibrateMeter(MeterState m)
        {
            if(m.calibration!=0)return;
            m.calibration=1;
            var pic=CaptureFrame();
            if(!pic)return;
            float lo=1,hi=0;
            for(int i=0;i<52;i++)for(int j=0;j<38;j++)
            {
                float y=pic.GetPixel((2*i+1)*pic.width/104,(2*j+1)*pic.height/76).grayscale;
                if(y<lo)lo=y;
                if(y>hi)hi=y;
            }
            m.data.rendered=hi-lo>.161f;
            File.WriteAllBytes(Path.Combine(m.folder,"warm.png"),pic.EncodeToPNG());
            Destroy(pic);
        }
        void StartSample(MeterState m,double now)
        {
            var s=Game.Simulation;var r=m.data;
            m.begin=now;m.previous=now;m.second=now;m.live=true;
            r.qpcHz=MeterFrequency();r.qpcStart=m.qpc=MeterStamp();
            r.fromTick=s.Tick;
            m.baseDamage=s.Damage;m.baseMovement=s.Movement;m.baseView=s.VisionUpdates;m.baseAI=s.StepsAI;
            m.baseReinf=s.BenchmarkReinforcements;m.baseBuild=s.BenchmarkRebuilds;m.baseGrant=s.BenchmarkGrants;
            m.baseOre=s.BenchmarkOreRefills;m.baseSpawn=s.Spawned;
            var all=s.View(-1);
            foreach(var p in all.players)
            {
                m.previousCollected+=p.gathered;m.previousMade+=p.produced;m.previousKills+=p.kills;
            }
            for(int i=0;i<=GC.MaxGeneration&&i<3;i++)m.gc[i]=GC.CollectionCount(i);
            r.managedStartMB=GC.GetTotalMemory(false)/1048576.0;
            File.WriteAllText(Path.Combine(m.folder,"start.json"),JsonUtility.ToJson(r,true));
        }
        void MeterCamera(MeterState m)
        {
            int s=m.data.scenarioId,t=Game.View.tick;
            int center=Game.Map.width/2;
            float phase=t*.0063f;
            if(s==0)
            {
                Rig.Seek(new Vector2(center,center),true);
                Rig.SetSize(61.5f,true);
            }
            else if(s==1)
            {
                int i=t/160%8;
                Rig.Seek(new Vector2(Game.Map.spawnX[i],Game.Map.spawnZ[i]),true);
                Rig.SetSize(16.5f+Mathf.Sin(phase)*3,true);
            }
            else if(s==2)
            {
                Rig.Seek(new Vector2(center+18*Mathf.Sin(phase),center+18*Mathf.Cos(phase)),true);
                Rig.SetSize(48+12*Mathf.Cos(phase*1.27f),true);
            }
            else
            {
                Rig.Seek(new Vector2(center+46*Mathf.Cos(phase),center+46*Mathf.Sin(phase)),true);
                Rig.SetSize(Mathf.Lerp(8.7f,68,.5f+.5f*Mathf.Cos(phase*6)),true);
                if(t>0 && (t/80)>m.group)
                {
                    m.group=t/80;
                    for(int j=0;j<8;j++)
                    {
                        var group=new List<int>(256);
                        var snap=Game.Simulation.View(j);
                        foreach(var e in snap.Renderable())if(e.owner==j&&e.kind!=Kind.Harvester&&!Catalog.Get(e.kind).building)group.Add(e.id);
                        if(group.Count==0)continue;
                        var order=new Cmd{op=Op.AttackMove,ids=group.ToArray(),tick=t,x=m.group%2==0?Game.Map.width-23:20,z=24+(Game.Map.height-52)*j/7};
                        long at=Stopwatch.GetTimestamp();
                        var err=Game.Simulation.Submit(j,order);
                        if(m.live)
                        {
                            m.data.issued++;
                            if(err=="")m.data.acknowledged++;
                            m.intent.Push((Stopwatch.GetTimestamp()-at)*1000.0/Stopwatch.Frequency);
                        }
                    }
                }
            }
        }
        partial void MeterUpdate()
        {
            var m=meter;
            if(m==null||m.done)return;
            var r=m.data;var s=Game.Simulation;
            double now=Time.realtimeSinceStartupAsDouble;
            if(!m.live)
            {
                if(now-m.start>1&&Time.frameCount>3)CalibrateMeter(m);
                MeterCamera(m);
                if(now-m.start>=m.warm&&m.calibration>0)StartSample(m,Time.realtimeSinceStartupAsDouble);
                return;
            }
            double dt=(now-m.previous)*1000;
            long stamp=MeterStamp();
            if(dt>=1000.0/30)NoteDelay("frame",dt,m.qpc,stamp);
            m.qpc=stamp;
            m.previous=now;
            m.wall.Push(dt);m.secFrames++;m.peak=Math.Max(m.peak,dt);m.sumDt+=dt;
            if(dt>1000.0/60)m.secLong++;
            r.frameCount++;
            r.drawnMin=Math.Min(r.drawnMin,Fleet.VisibleUnits);
            r.structuresMin=Math.Min(r.structuresMin,Fleet.VisibleBuildings);
            if(Fleet.VisibleUnits>=1000)r.frameWith1000++;
            if(Fleet.VisibleUnits>=1000&&Fleet.VisibleBuildings>=200)r.framesAtScale++;
            if(Fleet.VisibleUnits>=2000&&Fleet.VisibleBuildings>=400)r.framesAtScale2000++;
            if(Fleet.VisibleUnits>=2000)r.frameWith2000++;
            int u=s.LivingUnits,b=s.LivingBuildings;
            r.unitsMin=Math.Min(r.unitsMin,u);r.unitsMax=Math.Max(r.unitsMax,u);
            r.buildingsMin=Math.Min(r.buildingsMin,b);r.buildingsMax=Math.Max(r.buildingsMax,b);
            r.avgUnits+=u;r.avgBuildings+=b;
            r.avgDrawn+=Fleet.VisibleUnits;r.avgDrawnBuildings+=Fleet.VisibleBuildings;
            r.drawnPeak=Math.Max(r.drawnPeak,Fleet.VisibleUnits);r.structuresPeak=Math.Max(r.structuresPeak,Fleet.VisibleBuildings);
            r.avgDrawOps+=Fleet.WorldDraws;r.drawOpsPeak=Math.Max(r.drawOpsPeak,Fleet.WorldDraws);
            r.particlesPeak=Math.Max(Fleet.Particles,r.particlesPeak);
            if(m.draws.Valid&&m.draws.Count>0&&m.draws.LastValue>0){r.drawCounterSamples++;r.avgRecorderDraws+=m.draws.LastValue;}
            FrameTimingManager.CaptureFrameTimings();
            if(FrameTimingManager.GetLatestTimings(1,m.timing)>0)
            {
                var f=m.timing[0];
                if(f.frameStartTimestamp!=m.lastStamp)
                {
                    if(f.cpuFrameTime>0)m.cpu.Push(f.cpuFrameTime);
                    if(f.gpuFrameTime>0)m.gpu.Push(f.gpuFrameTime);
                    m.lastStamp=f.frameStartTimestamp;
                }
            }
            r.seconds=now-m.begin;r.toTick=s.Tick;
            if(now-m.second>=1||r.seconds>=m.period||Game.Over)
            {
                double mem=GC.GetTotalMemory(false)/1048576.0,allocated=UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()/1048576.0;
                r.managedMaxMB=Math.Max(r.managedMaxMB,mem);r.allocatedMaxMB=Math.Max(r.allocatedMaxMB,allocated);
                r.gc0=GC.CollectionCount(0)-m.gc[0];if(GC.MaxGeneration>0)r.gc1=GC.CollectionCount(1)-m.gc[1];if(GC.MaxGeneration>1)r.gc2=GC.CollectionCount(2)-m.gc[2];
                r.damage=s.Damage-m.baseDamage;r.movement=s.Movement-m.baseMovement;r.visibility=s.VisionUpdates-m.baseView;
                r.aiDecisions=s.StepsAI-m.baseAI;r.spawns=s.Spawned-m.baseSpawn;
                r.extraUnits=s.BenchmarkReinforcements-m.baseReinf;r.extraBuildings=s.BenchmarkRebuilds-m.baseBuild;
                r.extraCredits=s.BenchmarkGrants-m.baseGrant;r.extraOre=s.BenchmarkOreRefills-m.baseOre;
                m.rows.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "{0:F4},{1},{2},{3:F4},{4:F4},{5},{6},{7:F4},{8:F4},{9},{10},{11},{12},{13},{14},{15:F2},{16:F2},{17},{18},{19},{20},{21},{22},{23},{24}",
                    r.seconds,s.Tick,m.secFrames,m.sumDt/Math.Max(m.secFrames,1),m.peak,m.secLong,m.secSteps,m.sumStep/Math.Max(1,m.secSteps),m.maxStep,u,b,
                    Fleet.VisibleUnits,Fleet.VisibleBuildings,Fleet.WorldDraws,Fleet.Particles,mem,allocated,r.gc0,r.issued,r.acknowledged,r.damage,r.movement,r.visibility,r.spawns,r.extraUnits));
                r.sampledSeconds++;m.secFrames=m.secSteps=m.secLong=0;m.maxStep=m.sumDt=m.peak=m.sumStep=0;m.second=now;
            }
            if(r.seconds>=m.period||Game.Over||r.errors>0)
            {
                m.done=true;r.qpcEnd=stamp;m.stalls.Flush();
                r.averageFps=r.frameCount/r.seconds;r.hertz=(r.toTick-r.fromTick)/r.seconds;
                r.avgUnits/=r.frameCount;r.avgBuildings/=r.frameCount;r.avgDrawn/=r.frameCount;r.avgDrawnBuildings/=r.frameCount;
                r.avgDrawOps/=r.frameCount;r.avgRecorderDraws/=Math.Max(r.drawCounterSamples,1);
                r.betweenMs=m.phases[0].Finish();r.inputMs=m.phases[1].Finish();r.simulationMs=m.phases[2].Finish();
                r.acceptMs=m.phases[3].Finish();r.hudMs=m.phases[4].Finish();r.drawMs=m.phases[5].Finish();
                r.observerMs=m.phases[6].Finish();r.renderMs=m.phases[7].Finish();
                r.wall=m.wall.Finish();r.step=m.step.Finish();r.frameTimingCpu=m.cpu.Finish();r.frameTimingGpu=m.gpu.Finish();r.submission=m.intent.Finish();
                var full=s.View(-1);
                foreach(var p in full.players){r.ore+=p.gathered;r.produced+=p.produced;r.kills+=p.kills;}
                r.ore-=m.previousCollected;r.produced-=m.previousMade;r.kills-=m.previousKills;
                r.completed=r.seconds>=m.period&&r.errors==0&&r.rendered&&r.wall.n>0&&r.step.n>0;
                File.WriteAllText(Path.Combine(m.folder,"result.json"),JsonUtility.ToJson(r,true));
                Debug.Log("[TIDE-COMPLETE] "+r.completed+" / "+r.wall.p95+" ms / "+r.step.p99+" ms / "+r.hertz+" Hz");
                Application.Quit(r.completed?0:4);
                return;
            }
            MeterCamera(m);
        }
        partial void MeterClose()
        {
            if(meter==null)return;
            Application.logMessageReceived-=MeterIssue;
            if(meter.draws.Valid)meter.draws.Dispose();
            meter.stalls?.Dispose();meter.rows?.Dispose();meter=null;
        }
    }
}
#endif
