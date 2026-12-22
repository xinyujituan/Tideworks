using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Tide.Sim;
using Object=UnityEngine.Object;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;
namespace Tide.Client
{
    // Simulation data never lives on a GameObject. A batch is one mesh and one team's paint.
    public sealed partial class FleetRenderer : IDisposable
    {
        sealed class Batch
        {
            public readonly Mesh model;
            public readonly RenderParams arg;
            public int count,calls;
            readonly Matrix4x4[] transforms=new Matrix4x4[500];
            readonly Vector4[] samples;
            public Batch(Camera camera,Mesh m,Material material,bool shadows,bool animate=false)
            {
                model=m;
                if(animate)samples=new Vector4[transforms.Length];
                arg=new RenderParams(material){matProps=animate?new MaterialPropertyBlock():null,camera=camera,shadowCastingMode=shadows? ShadowCastingMode.On:ShadowCastingMode.Off,
                    lightProbeUsage=LightProbeUsage.Off,reflectionProbeUsage=ReflectionProbeUsage.Off};
            }
            public void Add(Matrix4x4 m)
            {
                if(count==transforms.Length) Flush();
                transforms[count++]=m;
            }
            public void Add(Matrix4x4 m,Vector4 sample)
            {
                if(count==transforms.Length) Flush();
                samples[count]=sample;
                transforms[count++]=m;
            }
            public void Flush()
            {
                if(count==0) return;
                calls+=SystemInfo.supportsInstancing?1:count;
                if(SystemInfo.supportsInstancing)
                {
                    if(samples!=null)arg.matProps.SetVectorArray(Motion,samples);
                    Graphics.RenderMeshInstanced(arg,model,0,transforms,count);
                }
                else for(int i=0;i<count;i++)
                {
                    if(samples!=null)arg.matProps.SetVector(Motion,samples[i]);
                    Graphics.RenderMesh(arg,model,0,transforms[i]);
                }
                count=0;
            }
        }
        struct Pose
        {
            public WearState wear;
            public V start,end;
            public float yaw,toYaw,heading,toHeading,shutter,tilt,toTilt,scan,bank;
            public float phase,phaseStart,walk,walkStart;
            public int id,lastAction,lastHit,lastTrail,lastSmoke,manifest,transfer;
            public float odo0,odo,gunLift,dump0,dump;
            public int muzzleEvent,rail;
            public int material,tipAt;
            public Gait gait;
        }
        struct Effect
        {
            public V a,b,course,anchor,wingUp;
            public float t,life,size;
            public Color color;
            public bool ray,rifle,round,fatal,secondary,building,infantry,fragments;
            public int victim;
            public Kind source;
        }
        readonly Dictionary<int,Batch> batches=new Dictionary<int,Batch>();
        readonly Dictionary<int,Mesh> models=new Dictionary<int,Mesh>();
        // The neutral and eight nation coats occupy 0–8. Keep the
        // translucent placement materials separate from objective ownership.
        const int ValidSite=9,InvalidSite=10,CutSite=11,FriendlyNode=12,OpposingNode=13;
        readonly Material[] enamel=new Material[CutSite+1],mirror=new Material[ValidSite];
        readonly Camera camera;
        readonly CommandCamera rig;
        readonly Signals fx,markers;
        readonly Aerosols air;
        Island island;
        MapData motionMap;
        readonly MotionClearance clearance = new MotionClearance();
        internal Island Coastline=>island;
        // Network and offline views are sorted. Merge the current visible prefix
        // by stable ID so replacing thousands of casualties never grows this cache.
        Pose[] poses=new Pose[2048],nextPose=new Pose[2048];
        int poseCount;
        readonly Stack<Gait> parked=new Stack<Gait>(128);
        void Park(ref Pose p)
        {
            if(p.gait==null)return;
            p.gait.ready=false;
            if(parked.Count<384)parked.Push(p.gait);
            p.gait=null;
        }
        Gait WalkCycle()=>parked.Count==0?new Gait():parked.Pop();
        readonly Effect[] effects=new Effect[224];
        readonly ProjectileContacts shots=new ProjectileContacts();
        readonly List<EntityState> hits=new List<EntityState>(64);
        readonly Batch missiles,shells,pylons;
        int effectIndex,priorTick=-1,lastFx;
        float age,interval=.05f;
        public int VisibleUnits {get;private set;}
        public int VisibleBuildings {get;private set;}
        public int Batches {get;private set;}
        internal int CloseDetails {get;private set;}
        public int Particles=>air.ParticleCount;
        public int WorldDraws {get;private set;}
        public bool ReduceFlash,HideSignals;
        public bool Low;
        internal AudioDirector Mixer;
        void SoundAt(Cue cue,V point,float gain)
        {
            if(Mixer==null||rig.Size>24)return;
            Vector2 screen=rig.Pixel(point.x,point.z,point.y);
            float x=screen.x/Screen.width*2-1,y=screen.y/Screen.height*2-1;
            if(Mathf.Abs(x)>1.244f||Mathf.Abs(y)>1.278f)return;
            Mixer.WorldCue(cue,x*.82f,gain*Mathf.Clamp(1.05f-.32f*(x*x+y*y),.24f,1));
        }
        public bool Accessible;

        public FleetRenderer(CommandCamera rig)
        {
            this.rig=rig; camera=rig.Output; fx=new Signals(camera);markers=new Signals(camera,true);air=new Aerosols(rig);
            PrepareCoats();
            missiles=new Batch(camera,Ordnance.Model(true),surface[0],false);
            pylons=new Batch(camera,Ordnance.Pylon(),surface[0],false);
            shells=new Batch(camera,Ordnance.Model(false),surface[0],false);
            PrepareCompounds();
            PrepareInfantry();
            PrepareMines();
            tipper=MotorAssets(TipperNames);
            FitConvoy();
            FitSupport();
            FitWings();
            FitAssaultWing();
            var shader=Resources.Load<Shader>("Tide/Ceramic");
            var water=Resources.Load<Shader>("Tide/WetMirror");
            for(int i=0;i<mirror.Length;i++)mirror[i]=new Material(water){name="雨后倒影 "+i,enableInstancing=SystemInfo.supportsInstancing};
            Shader.SetGlobalTexture("_PaintPatina",Resources.Load<Texture2D>("Tide/Gravel"));
            for(int i=0;i<enamel.Length;i++)
            {
                enamel[i]=new Material(shader){name="堤港釉彩 "+i,enableInstancing=SystemInfo.supportsInstancing};
                if(i>=ValidSite)
                {
                    enamel[i].SetFloat("_Ghost",1);
                    enamel[i].SetColor("_Fleet",i==ValidSite?Ok:i==CutSite?Amber:Danger);
                }
            }
        }
        // This is a blank board for one match only. No sensor state,
        // player colours, selection or effects survive the transfer.
        Island prepared;
        string preparedMatch;
        bool prepareFailed;
        bool SameBoard(string id,int map)=>!string.IsNullOrEmpty(id)&&preparedMatch==id&&prepared!=null&&prepared.Number==map;
        internal int LoadingProgress(string id,int index)
        {
            if(SameBoard(id,index))return prepared.ReadyPercent;
            return 0;
        }
        internal void CancelPreparation()
        {
            prepared?.Dispose();prepared=null;
            preparedMatch=null;prepareFailed=false;
        }
        internal void Prepare(string id,int index,ExchangeTrace trace)
        {
            if(string.IsNullOrEmpty(id)||(uint)index>=MapData.Names.Length){CancelPreparation();return;}
            if(prepareFailed&&preparedMatch==id)return;
            if(!SameBoard(id,index))
            {
                CancelPreparation();
                preparedMatch=id;
                var marks=trace?.StartLoad(index,"prepare");
                prepared=new Island(MapData.Create(index),camera,enamel[0],marks,true);
            }
            if(prepared.Ready)return;
            try
            {
                prepared.Slice(7.4);
            }
            catch(Exception ex)
            {
                // Do not claim readiness after a failed load. The player may
                // return to the room when the server cancels the match.
                prepared.Dispose();prepared=null;
                prepareFailed=true;
                Debug.LogError("加载地图失败 "+ex.GetType().Name);
            }
        }
        internal bool LoadingFailed=>prepareFailed;
        public void Begin(MapData map)=>Begin(map,null,null);
        internal void Begin(MapData map,ExchangeTrace.Load loading,string matchId)
        {
            Island ready=null;
            if(SameBoard(matchId,map.id))
            {
                ready=prepared;
                prepared=null;
            }
            End();
            motionMap=map;
            loading?.Mark("release");
            if(ready!=null)
            {
                island=ready;
                bool finished=ready.Ready;
                // A running game may return a snapshot immediately on a
                // fresh process. Finish any pending geometry before showing it.
                island.Complete();
                island.Activate();
                loading?.Mark(finished?"prepared":"resume-build");
            }
            else island=new Island(map,camera,enamel[0],loading);
        }
        public void End()
        {
            CancelPreparation();
            motionMap=null;
            island?.Dispose();island=null;
            ClearFrame();
        }
        public void ClearFrame()
        {
            ResetFragments();
            island?.InvalidateFog();
            air.Clear();
            poseCount=0;parked.Clear();
            fallenHead=fallenCount=DrawnFallen=0;lastAudience=int.MinValue;
            for(int i=0;i<linearSpace.Length;i++)linearSpace[i]=1f;
            Array.Clear(poses,0,poses.Length);Array.Clear(nextPose,0,nextPose.Length);
            Array.Clear(effects,0,effects.Length);
            priorTick=-1;lastFx=0;age=0;interval=.05f;waypoints=0;
        }
        public void Dispose()
        {
            End();
            Object.Destroy(missiles.model);
            Object.Destroy(pylons.model);
            Object.Destroy(shells.model);
            foreach(var m in models.Values) Object.Destroy(m);
            foreach(var m in enamel)Object.Destroy(m);
            foreach(var m in mirror)Object.Destroy(m);
            foreach(var m in surface)Object.Destroy(m);
            foreach(var m in winterCoats)if(m)Object.Destroy(m);
            ReleaseFieldPaint();
            ReleaseInfantry();
            fx.Dispose();markers.Dispose();air.Dispose();
        }
        Batch Use(int index,int faction,int team,bool far,bool wet=false)
        {
            int key=(index*4+faction*2+(far?1:0));
            int id=key*64+team+(Low?16:0)+(wet?32:0);
            if(!batches.TryGetValue(id,out var batch))
            {
                if(!models.TryGetValue(key,out var m))
                    models[key]=m=ModelYard.MeshFor(index,faction==1,far);
                batches[id]=batch=new Batch(camera,m,wet?mirror[team]:enamel[team],!wet&&!Low&&team<9);
            }
            return batch;
        }
        public void Pulse(float x,float z,Color color,float radius=1.2f,float life=.65f)
        {
            effects[effectIndex++%effects.Length]=new Effect{a=new V(x,.088f,z),color=color,life=life,size=radius};
        }
        static V Locate(EntityState e) => new V(e.x,Catalog.Get(e.kind).air?Altitude(e):.009f,e.z);
        int lastAudience=int.MinValue;
        public void Accept(Snapshot view,int self,float duration=.05f)
        {
            if(priorTick>=0&&(view.tick<priorTick||view.seat!=lastAudience))ClearFrame();
            lastAudience=view.seat;
            if(view.tick==priorTick)return;
            shots.Begin();
            hits.Clear();
            float alpha=Mathf.Clamp01(age/interval);
            int old=0,n=0;
            bool sweep=view.UsesTraffic&&motionMap!=null;
            if(sweep)clearance.Begin(motionMap,view.EntityCount,view);
            if(view.EntityCount>nextPose.Length)Array.Resize(ref nextPose,Math.Max(view.EntityCount,nextPose.Length*2));
            foreach(var e in view.Renderable())
            {
                while(old<poseCount&&poses[old].id<e.id)Park(ref poses[old++]);
                ref Pose p=ref nextPose[n++];
                p=old<poseCount&&poses[old].id==e.id?poses[old++]:default;
                V at=Locate(e);
                bool spawn=priorTick<0||p.id!=e.id||(p.end-at).sqrMagnitude>12f;
                if(spawn&&p.gait!=null)p.gait.ready=false;
                var v=at-p.end;
                p.start=spawn?at:V.LerpUnclamped(p.start,p.end,alpha);
                p.end=at;
                if(sweep)clearance.Add(e.kind,at.x,at.z,p.start.x,p.start.z);
                p.yaw=spawn?(e.owner==0?42:219):Mathf.LerpAngle(p.yaw,p.toYaw,alpha);
                p.heading=spawn?p.yaw:Mathf.LerpAngle(p.heading,p.toHeading,alpha);
                p.id=e.id;
                if(spawn){p.transfer=0;p.gunLift=0;p.muzzleEvent=0;p.rail=(e.id&1)==0?1:-1;}
                else if(p.manifest!=e.manifest)p.transfer=view.tick;
                p.manifest=e.manifest;
                bool moving=v.sqrMagnitude>.0001f&&!spawn;
                if(moving)p.toYaw=Mathf.MoveTowardsAngle(p.yaw,Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg,Mathf.Min(85,duration*429));
                else if(spawn)p.toYaw=p.yaw;
                if(e.kind==Kind.Runner||e.kind==Kind.Modular||e.kind==Kind.Surge||e.kind==Kind.Rook||e.kind==Kind.Harvester||e.kind==Kind.Lancer||e.kind==Kind.Weaver||e.kind==Kind.Mender||e.kind==Kind.Carrier||
                   e.kind==Kind.Bastion&&e.owner>=0&&Tidemark27.Matches(e.kind,view.players[e.owner].faction))
                    Roll(ref p,e,spawn,v,alpha,view);
                if(e.flight!=FlightStage.None)
                {
                    if(spawn){p.bank=0;p.yaw=p.toYaw=135;}
                    if(v.x*v.x+v.z*v.z<.0001f)p.toYaw=p.yaw;
                    float align=Mathf.SmoothStep(0,1,Mathf.InverseLerp(120,820,e.altitude));
                    p.toYaw=Mathf.LerpAngle(135,p.toYaw,align);
                }
                p.toHeading=spawn?p.toYaw:moving?Mathf.MoveTowardsAngle(p.heading,p.toYaw,Mathf.Min(96,duration*478)):p.toHeading;
                bool foot=IsInfantry(e.kind);
                if(foot)StepFeet(ref p,spawn,moving,v.magnitude,duration,e.id,alpha);
                bool flak=e.kind==Kind.Flak,battery=e.kind==Kind.Spire||flak,weaver=e.kind==Kind.Weaver;
                bool assault=AssaultAircraft(e.kind);
                bool independent=battery||Armoured(e.kind)||CrewVehicle(e.kind);
                if(weaver)
                {
                    p.tilt=spawn?WeaverRig.Rest:Mathf.Lerp(p.tilt,p.toTilt,alpha);
                    p.toTilt=Mathf.MoveTowards(p.tilt,WeaverRig.Rest,duration*49);
                }
                if(battery)
                {
                    float rest=flak?-16f:0;
                    p.tilt=spawn?rest:Mathf.Lerp(p.tilt,p.toTilt,alpha);
                    if(e.target==0)p.toTilt=Mathf.MoveTowards(p.tilt,rest,duration*54);
                }
                if(e.target>0&&(assault||weaver||independent&&!Low&&rig.UnitsPerPixel<.04f))
                {
                    var focus=view.Find(e.target);
                    if(focus.id==e.target)
                    {
                        float orient=Mathf.Atan2(focus.x-at.x,focus.z-at.z)*Mathf.Rad2Deg;
                        p.toHeading=Mathf.MoveTowardsAngle(p.heading,orient,duration*729);
                        if(assault)p.toYaw=Mathf.MoveTowardsAngle(p.yaw,orient,duration*540);
                        if(weaver)p.toTilt=WeaverElevation(at,p.toYaw,TargetPoint(focus,Locate(focus)));
                        else if(flak)p.toTilt=FlakTilt(at,Quaternion.Euler(0,orient,0),TargetPoint(focus,Locate(focus)));
                        else if(battery)p.toTilt=Tilt(at,Quaternion.Euler(0,orient,0),TargetPoint(focus,Locate(focus)));
                    }
                }
                bool building=Catalog.Get(e.kind).building;
                if(!spawn && !building && !foot && !Catalog.Get(e.kind).air && v.sqrMagnitude>.00007f && view.tick>=p.lastTrail)
                {
                    air.Wake(at,v,e.kind==Kind.Harvester||e.kind==Kind.Bastion);
                    p.lastTrail=view.tick+2;
                }
                if(e.progress==1000 && view.tick>=p.lastSmoke)
                {
                    if(e.kind==Kind.Depot)
                    {
                        bool rear=((view.tick+e.id)/5&1)==1;
                        air.Exhaust(at+new V(-1.1197f,rear?2.295f:2.111f,rear?.897f:.369f),false);
                    }
                    else if(e.kind==Kind.Turbine)air.Exhaust(at+new V(((e.id+view.tick)/5&1)==1?.6258f:1.034f,2.264f,.903f),false);
                    else if(e.kind==Kind.Yard && e.train>0)air.Exhaust(at+new V(1.419f,2.462f,1.061f),false);
                    if(!foot&&e.hp<e.maxHp*.38f&&e.owner>=0)air.Exhaust(at+V.up*(building?1.42f:.55f),true);
                    p.lastSmoke=view.tick+3+(e.id%3);
                }
                if(e.lastHit>0&&e.lastHit!=p.lastHit&&!spawn&&view.tick-e.lastHit<6)hits.Add(e);
                TrackWear(ref p,e,spawn,view.tick);
                p.lastHit=e.lastHit;
                bool round=Catalog.FiresProjectile(e.kind);
                bool shellPoint=round&&view.UsesLogistics ? e.impactPoint!=0 :
                    e.order==Op.ForceFire&&e.target==0&&view.tick-e.lastAction<6;
                if(e.lastAction>0 && e.lastAction!=p.lastAction && (e.target>0||e.impactTarget>0||shellPoint) && !spawn && (!building||battery||e.kind==Kind.House))
                {
                    var b=ProjectileContacts.Resolve(view,e,out int deathTick);
                    if(shellPoint||b.id!=0 && (e.kind!=Kind.Harvester||(at-Locate(b)).sqrMagnitude<9))
                    {
                        V target=e.impactPoint!=0?new V(e.impactX,.046f,e.impactZ):
                            shellPoint?new V(e.dx,.046f,e.dz):Locate(b);
                        if(shellPoint&&view.UsesFrontline&&motionMap!=null)
                        {
                            int tx=Rules.Snap(target.x),tz=Rules.Snap(target.z);
                            if(Demolition.CanClear(motionMap,tx,tz)&&!Demolition.Cleared(view,tz*motionMap.width+tx))
                                target.y=.84f;
                        }
                        if(shellPoint&&!round)air.Hit(target,false,false);
                        if(RepairTool(e))SoundAt(Cue.Mend,at,.713f);
                        else if(e.kind!=Kind.Harvester)
                            SoundAt(e.kind==Kind.Scout||e.kind==Kind.Guard||e.kind==Kind.Jetpack?Cue.Pulse:Cue.Arc,at,1);
                        p.toHeading=Mathf.Atan2(target.x-at.x,target.z-at.z)*Mathf.Rad2Deg;
                        if(!independent && !AirOps.FixedWing(e.kind))p.toYaw=p.toHeading;
                        var color=e.kind==Kind.Harvester?Amber:RepairTool(e)?Ok:
                            self>=0&&view.players[e.owner].team==view.players[self].team?C(0xffd597):C(0xff913e);
                        var direction=(target-at).normalized;
                        float range=shellPoint?0:Catalog.Get(b.kind).building?Catalog.Get(b.kind).size*.377f:.192f;
                        float tip=!independent?.82f:e.kind==Kind.Lancer?1.39f:e.kind==Kind.Guard?1.21f:e.kind==Kind.Bastion?1.48f:.628f;
                        V aim=shellPoint?target:TargetPoint(b,target);
                        if(weaver)p.toTilt=WeaverElevation(at,p.toYaw,aim);
                        else if(flak)p.toTilt=FlakTilt(at,Quaternion.Euler(0,p.toHeading,0),aim);
                        else if(battery)p.toTilt=Tilt(at,Quaternion.Euler(0,p.toHeading,0),aim);
                        V start=foot?RifleTip(e.kind,at,direction,SoldierScale):flak?FlakTip(at,p.toHeading,aim,e.lastAction):
                            battery?BatteryTip(at,p.toHeading,aim):assault?AssaultMuzzle(e.kind,at,direction):
                            e.kind==Kind.House?Window(e,at,direction):CrewVehicle(e.kind)?
                            at+(V.up*.489f+direction*.309f)*VehicleScale:
                            independent?Muzzle(e.kind,at,direction):Catalog.Get(e.kind).air?
                            at-V.up*.069f+direction*(e.kind==Kind.Tempest?.038f:.521f):
                            at+V.up*(building?2.46f:.59f)+direction*(building?.53f:tip);
                        V end=shellPoint?target:Catalog.Get(b.kind).air?aim:target+V.up*(IsInfantry(b.kind)?SoldierScale*.197f:Catalog.Get(b.kind).building?1.05f:.46f)-direction*(IsInfantry(b.kind)?.03f:range);
                        bool missile=AirOps.FixedWing(e.kind);
                        if(missile)p.rail=-p.rail;
                        bool secondary=round&&b.id>0&&!shots.Claim(b.id,deathTick>0?deathTick:e.lastAction,effectIndex+1);
                        effects[effectIndex++%effects.Length]=new Effect{a=start,b=end,
                            round=round,course=missile?Quaternion.Euler(0,p.toYaw,0)*V.forward:direction,wingUp=V.up,
                            victim=round?b.id:0,anchor=target,fatal=deathTick>0,secondary=secondary,
                            building=b.id!=0&&Catalog.Get(b.kind).building,infantry=b.id!=0&&IsInfantry(b.kind),
                            color=color,ray=true,source=RepairTool(e)?Kind.Mender:e.kind,rifle=(foot||e.kind==Kind.Jetpack||e.kind==Kind.House)&&e.kind!=Kind.Missile&&!RepairTool(e),
                            life=round?Ordnance.Seconds(e.kind,(end-start).magnitude):foot||e.kind==Kind.Jetpack?.129f:.205f,size=.43f};
                        // Defer smoke and flash to the displayed barrel pose.
                        if(missile||GunMount.Hinged(e.kind)||FieldKit3D.Gun(e.kind)||assault||flak||weaver)p.muzzleEvent=effectIndex;
                        else if(!foot&&e.kind!=Kind.House&&e.kind!=Kind.Harvester&&!RepairTool(e))
                            air.Backblast(start,direction,e.kind);
                    }
                }
                p.lastAction=e.lastAction;
            }
            // A target can precede its shooter in the frame. Decide after
            // every shot has been recorded so it never flashes prematurely.
            foreach(var hit in hits)
            {
                if(shots.Claimed(hit.id,hit.lastHit))continue;
                V point=Locate(hit);
                bool infantry=IsInfantry(hit.kind),structure=Catalog.Get(hit.kind).building;
                if(!infantry&&hit.kind!=Kind.Jetpack)air.Hit(point,false,structure);
                SoundAt(Cue.Glance,point,structure?1:infantry?.34f:.81f);
            }
            if(sweep)
            {
                clearance.Resolve(motionMap,view.tideOpen);
                for(int i=0;i<n;i++)
                    if(clearance.Stationary(i))nextPose[i].start=nextPose[i].end;
            }
            while(old<poseCount)Park(ref poses[old++]);
            int previousCount=poseCount;
            var swap=poses;poses=nextPose;nextPose=swap;poseCount=n;
            if(view.events!=null) foreach(var s in view.events)
            {
                if(s.id<=lastFx)continue;
                lastFx=s.id;
                if(view.tick-s.tick>13&&s.kind!=EventKind.Ping)continue;
                if(s.kind==EventKind.DroneStrike)
                {
                    var impact=new V(s.x,.18f,s.z);
                    air.Hit(impact,true,false);
                    SoundAt(Cue.Breakup,impact,.92f);
                    Pulse(s.x,s.z,Amber,2.95f,.62f);
                }
                else if(s.kind==EventKind.Destroyed&&view.tick-s.tick<=6)
                {
                    if(IsInfantry(s.type)||s.type==Kind.Jetpack)
                    {
                        Fall(view,s,previousCount,alpha);
                        continue;
                    }
                    BreakMachine(view,s,previousCount,alpha);
                    if(shots.Claimed(s.entity,s.tick))continue;
                    var point=new V(s.x,.083f,s.z);
                    bool large=Catalog.Get(s.type).building;
                    air.Hit(point,true,large);
                    SoundAt(Cue.Breakup,point,large?1.23f:.925f);
                }
                else if(s.kind==EventKind.Built||s.kind==EventKind.Trained)Pulse(s.x,s.z,Mint,1.2f);
                else if(s.kind==EventKind.Embarked||s.kind==EventKind.Disembarked)
                {
                    if(s.owner==self){SoundAt(Cue.Mend,new V(s.x,0,s.z),.38f);Pulse(s.x,s.z,Mint,.96f,.36f);}
                }
                else if(s.kind==EventKind.Ping)Pulse(s.x,s.z,Amber,2.3f,1.6f);
            }
            age=0;interval=Mathf.Clamp(duration,.02f,.21f);priorTick=view.tick;
        }
        void RankStars(V centre,V right,V up,int count)
        {
            // Five tips at a fixed display size, batched with the other signals.
            V span=right*(5*count+.5f),pad=up*5.1f;
            markers.Quad(centre-span-pad,centre-span+pad,centre+span+pad,centre+span-pad,Ink);
            Color32 gold=C(0xffd465);
            V a=up*4.6f,b=right*4.38f+up*1.42f,c=right*2.7f-up*3.72f;
            V d=-right*2.7f-up*3.72f,e=-right*4.38f+up*1.42f;
            V ab=(a+b)*.25f,bc=(b+c)*.25f,cd=(c+d)*.25f,de=(d+e)*.25f,ea=(e+a)*.25f;
            for(int i=0;i<count;i++)
            {
                V p=centre+right*((2*i+1-count)*5);
                markers.Quad(p,p+ea,p+a,p+ab,gold);
                markers.Quad(p,p+ab,p+b,p+bc,gold);
                markers.Quad(p,p+bc,p+c,p+cd,gold);
                markers.Quad(p,p+cd,p+d,p+de,gold);
                markers.Quad(p,p+de,p+e,p+ea,gold);
            }
        }
        public void Draw(Snapshot view,int self,HashSet<int> selection,Kind place,Vector2 site,bool legal,float dt,bool narrowLane=false,bool cutsLane=false,bool showHealth=false)
        {
            if(HideSignals)place=Kind.None;
            air.Reset(Low,ReduceFlash);
            island.Draw(view,place!=Kind.None,air,Low||rig.Size>22);
            age+=dt;
            float alpha=Mathf.Clamp01(age/interval);
            int previousVisible=VisibleUnits;
            // In lightweight mode the 3D viewport can be much smaller than
            // the UI. Preserve the factory equipment and silhouettes close
            // to the ground. Never request more geometry at army zoom.
            bool closeView=Low&&rig.Size<=10.5f&&previousVisible<112;
            int works=6,trucks=3,aircraft=8,armour=20,boots=18;
            CloseDetails=0;
            VisibleUnits=VisibleBuildings=Batches=collected=0;
            int sides=Low||rig.Size>14?12:26;
            float pixel=rig.UnitsPerPixel;
            float pad=6.5f/pixel;
            int width=Screen.width,height=Screen.height;
            float mark=pixel*Mathf.Clamp(height/800f,.93f,1.78f);
            V markRight=camera.transform.right*mark,markUp=camera.transform.up*mark;
            bool reflective=view.map!=SnowTown.Id&&!Low&&rig.Size<16.21f&&place==Kind.None&&SystemInfo.supportsInstancing;
            for(int i=0;i<view.players.Length;i++)
            {
                Color color=!Accessible&&i==self?C(0x078b9a):Team(i,self,view.players,Accessible);
                enamel[i+1].SetColor("_Fleet",color);
                surface[i+1].SetColor("_Fleet",color);
                tunics[i+1].SetColor("_Fleet",Team(i,self,view.players,Accessible));
                if(reflective)mirror[i+1].SetColor("_Fleet",color);
            }
            int index=0,travelling=0,industry=0;
            int shownObstacle=-1;
            float pan=0;
            foreach(var e in view.Renderable())
            {
                while(index<poseCount&&poses[index].id<e.id)index++;
                if(index==poseCount||poses[index].id!=e.id)continue;
                ref Pose p=ref poses[index++];
                Vector2 pixelPoint=rig.Pixel(e.x,e.z,Catalog.Get(e.kind).air?Altitude(e):0);
                if(pixelPoint.x < -pad || pixelPoint.y < -pad ||pixelPoint.x>width+pad ||pixelPoint.y>height+pad)continue;
                V pos=V.LerpUnclamped(p.start,p.end,alpha);
                var d=Catalog.Get(e.kind);
                bool building=d.building;
                bool vehicle=!building && e.kind!=Kind.Ore;
                bool block=e.kind==Kind.House;
                int country=e.owner<0?0:view.players[e.owner].faction;
                int faction=Nations.Family(country);
                bool foot=IsInfantry(e.kind);
                var motor=vehicle?vehicles[(int)e.kind*Nations.Count+country]:null;
                int team=e.owner+1;
                var camp=building?camps[(int)e.kind*Nations.Count+country]:null;
                bool far=Low||pixel>(building?.064f:.039f);
                if(closeView&&pixelPoint.x>=0&&pixelPoint.x<width&&pixelPoint.y>=0&&pixelPoint.y<height)
                {
                    // Each category is bounded independently. A passing
                    // column cannot downgrade a nearby airport or refinery.
                    if(building && !block && e.progress==1000 && pixel<=.043f)far=works--<=0;
                    else if(e.kind==Kind.Harvester && pixel<=.037f)far=trucks--<=0;
                    else if(d.air && pixel<=.037f)far=aircraft--<=0;
                    else if(foot && pixel<=.022f)far=boots--<=0;
                    else if(motor!=null && pixel<=.037f)far=armour--<=0;
                    if(!far)CloseDetails++;
                }
                float r=foot?SoldierScale*.141f:d.air?WingSpan(e.kind):vehicle?.72f:d.size*.48f;
                bool chosen=!HideSignals&&selection.Contains(e.id);
                if(chosen&&e.order==Op.ForceFire&&view.UsesFrontline&&motionMap!=null)
                {
                    int tx=Rules.Snap(e.dx),tz=Rules.Snap(e.dz);
                    int cell=tz*motionMap.width+tx;
                    if(cell!=shownObstacle&&Demolition.CanClear(motionMap,tx,tz)&&view.fog[cell]==2)
                    {
                        int damage=Demolition.DamageAt(view,cell);
                        if(damage<255)
                        {
                            shownObstacle=cell;
                            V centre=new V(tx,1.82f,tz);
                            V side=camera.transform.right*pixel*21;
                            markers.ScreenBeam(centre-side,centre+side,pixel*6.4f,Ink);
                            markers.ScreenBeam(centre-side,centre+side*(1-2*damage/255f),pixel*3.6f,Amber);
                        }
                    }
                }
                bool dumping=e.kind==Kind.Harvester&&view.UsesRefinerySlots&&e.train>1;
                float angle=vehicle?Mathf.LerpAngle(p.yaw,p.toYaw,alpha):0;
                Quaternion rot=Quaternion.Euler(0,angle,0);
                V scale=V.one;
                if(vehicle)
                {
                    if(pixelPoint.x>=0&&pixelPoint.y>=0&&pixelPoint.x<width&&pixelPoint.y<height)
                    {
                        VisibleUnits++;
                        if(!foot&&!far&&p.start!=p.end&&!d.air){travelling++;pan+=pixelPoint.x;}
                    }
                    if(d.air && e.flight==FlightStage.None)pos.y+=.061f*Mathf.Sin(Time.time*2.6f+e.id);

                }
                else if(building)
                {
                    if(pixelPoint.x>=0 && pixelPoint.y>=0 && pixelPoint.x<width && pixelPoint.y<height)VisibleBuildings++;
                    scale.y=Mathf.Clamp(e.progress*.001f,.09f,1);
                    if(!block&&camp==null&&!far&&e.progress==1000&&rig.Size<18&&d.size>=3)
                        Adjacent(e.x,e.z,d.size*.5f,faction,team);
                    if(!far&&e.progress==1000&&(e.kind==Kind.Depot||e.kind==Kind.Yard||e.kind==Kind.Core)&&
                       pixelPoint.x>=0&&pixelPoint.y>=0&&pixelPoint.x<width&&pixelPoint.y<height)industry++;
                    if(camp==null&&!far&&e.progress<1000)
                        Assembly(e,pos,faction,team,scale.y,view.tick);


                }
                else scale=V.one*Mathf.Lerp(.63f,1,(float)e.hp/Math.Max(1,e.maxHp));
                BeginWear(ref p,e,pos,rot,view.tick,far,dt);
                if(block)StreetBlock(e,pos,team,far,pixel,self,view);
                else if(CrewVehicle(e.kind))PersonnelVehicle(ref p,e,pos,rot,team,alpha,pixel,far,view.tick,previousVisible,e.owner==self);
                else if(camp!=null)Camp(camp,e,ref p,pos,faction,team,far,view.tick+alpha,dt,alpha,
                    view.players[e.owner].Powered);
                else if(e.kind==Kind.Ore)OreField(e,pos,far,view.tick,pixel);
                else if(e.kind==Kind.Harvester)DumpTruck(ref p,e,pos,rot,faction,team,far,alpha,view);
                else if(foot)Rifleman(ref p,e,pos,rot,faction,team,alpha,pixel,view.tick,far,view.UsesFieldDamage);
                else if(AssaultAircraft(e.kind))FlyAssault(ref p,e,pos,rot,team,alpha,pixel,far,dt,view.tick,previousVisible);
                else if(d.air)Fly(ref p,e,faction,team,pos,rot,pixel,far,dt,alpha);
                else if(motor!=null)Tank(motor,ref p,e,pos,rot,team,far,alpha,pixel,view.tick,previousVisible,
                    view.UsesTraffic&&motionMap!=null?index-1:-1,dt);
                else if(!far&&vehicle&&ModelYard.Turntable(e.kind,faction==1))
                {
                    float elevation=Mathf.Sin(8.61f*Time.time+e.id)*.392f;
                    Quaternion upper=Quaternion.Euler(elevation,Mathf.LerpAngle(p.heading,p.toHeading,alpha),0);
                    Use(64+(int)e.kind,faction,team,false).Add(Matrix4x4.TRS(pos,rot,scale));
                    Use(96+(int)e.kind,faction,team,false).Add(Matrix4x4.TRS(pos,upper,scale));
                }
                else Use((int)e.kind,faction,team,far).Add(Matrix4x4.TRS(pos,rot,scale));
                EndWear();
                if(e.kind==Kind.Depot&&view.UsesRefinerySlots&&e.progress==1000)
                    RefineryBays(view,pos,far,chosen);
                if(!block&&!CrewVehicle(e.kind)&&motor==null&&camp==null&&e.kind!=Kind.Harvester&&!foot&&reflective&&e.owner>=0&&!d.air&&!far)Use((int)e.kind,faction,team,true,true).Add(Matrix4x4.TRS(pos,rot,scale));
                V ground=new V(pos.x,.045f,pos.z);
                if(!far||Low||d.air)
                {
                    if(foot)air.Ground(ground,.082f*SoldierScale,.108f*SoldierScale,rot,.45f,.145f);
                    else if(vehicle)
                    {
                        if(e.kind==Kind.Jetpack)air.Ground(ground,.25f,.33f,rot,.32f,.15f);
                        else if(e.kind==Kind.Drone)air.Ground(ground,.46f,.57f,rot,.28f,.21f);
                        else if(e.kind==Kind.Rotor)air.Ground(ground,1.26f,1.74f,rot,.39f,.31f);
                        else air.Ground(ground,.87f,1.1f,rot,d.air?.34f:.76f,.29f);
                        if(!CrewVehicle(e.kind)&&!d.air&&motor==null&&e.kind!=Kind.Harvester)air.Running(pos,rot,e.kind,p.start!=p.end);
                    }
                    else
                    {
                        float size=building?r*1.36f:1.46f;
                        air.Ground(ground,size,size,rot,building?.87f:.673f,.82f);
                        if(!block&&camp==null&&building)air.Marker(e.kind,pos,scale.y,e.id,view.tick,faction==1);
                    }
                    if(!HideSignals&&chosen&&d.air)fx.ScreenBeam(ground,pos,pixel,Fade(Muted,.42f));
                }
                if(chosen)
                {
                    if(d.air)ground=pos-V.up*.113f;
                    Color c=e.owner==self?Mint:e.owner<0?Amber:Danger;
                    // Size the stroke in display pixels. Otherwise the selection
                    // ring becomes a solid band through the wings at close zoom.
                    float radius=r+(foot?.044f:.13f);
                    float stroke=pixel*(foot?1.68f:2.06f);
                    fx.Ring(ground+V.up*.02f,radius,stroke,Fade(c,d.air?.66f:.86f),
                        !Low&&radius>pixel*92?64:sides);
                    if(d.air && !far)
                        markers.Sectors(ground+V.up*.021f,radius+pixel*5,pixel*2.9f,Fade(c,.94f));
                    else if(!far||selection.Count<=72)
                        markers.Brackets(ground+V.up*.021f,r+(foot?.125f:.32f),stroke,Fade(c,.926f));
                    if(!dumping&&e.owner==self && (building||selection.Count<=3&&waypoints==0) && (e.dx!=0||e.dz!=0))
                    {
                        V goal=new V(e.dx,.10f,e.dz);
                        V delta=goal-ground;
                        if(delta.sqrMagnitude>radius*radius)
                            fx.Beam(ground+V.up*.08f+delta.normalized*radius,goal,pixel*1.68f,Fade(c,.56f));
                        fx.Ring(goal,.37f,.07f,c,14);
                    }
                }
                if(!HideSignals&&Operations.Special(e.kind))
                {
                    V pin=pos+V.up*(foot?SoldierScale*.302f:.22f)-camera.transform.up*(pixel*1.6f);
                    V right=camera.transform.right*(pixel*5),up=camera.transform.up*(pixel*4);
                    Color stripe=e.owner==self?e.kind==Kind.Spy?Mint:Amber:Team(e.owner,self,view.players,Accessible);
                    if(e.kind==Kind.Sniper)
                    {
                        markers.ScreenBeam(pin-right,pin+right,pixel*2,stripe);
                        markers.ScreenBeam(pin-up,pin+up,pixel*2,stripe);
                    }
                    else
                    {
                        markers.ScreenBeam(pin-right,pin+up,pixel*2,stripe);
                        markers.ScreenBeam(pin+up,pin+right,pixel*2,stripe);
                        markers.ScreenBeam(pin+right,pin-up,pixel*2,stripe);
                        markers.ScreenBeam(pin-up,pin-right,pixel*2,stripe);
                    }
                }
                else if(foot&&!HideSignals&&!chosen&&view.seat>=0)
                {
                    // Opposing chevrons keep team cues distinct from bars at the
                    // command zoom when a two-centimetre cloth patch no longer can.
                    float opacity=Mathf.SmoothStep(0,.97f,Mathf.InverseLerp(2.82f,6.62f,rig.Size));
                    if(opacity>0)
                    {
                        bool ally=view.players[e.owner].team==view.players[self].team;
                        V pin=pos+V.up*(SoldierScale*.302f+pixel*3.4f);
                        V x=camera.transform.right*pixel*(ally?2.4f:3f),y=camera.transform.up*pixel*(ally?-1.34f:1.8f);
                        Color tint=Fade(Team(e.owner,self,view.players,Accessible),opacity);
                        markers.ScreenBeam(pin-x+y,pin-y,pixel*4.27f,Fade(Ink,opacity));
                        markers.ScreenBeam(pin-y,pin+x+y,pixel*4.27f,Fade(Ink,opacity));
                        markers.ScreenBeam(pin-x+y,pin-y,pixel*2.47f,tint);
                        markers.ScreenBeam(pin-y,pin+x+y,pixel*2.47f,tint);
                    }
                }
                if(!HideSignals&&e.kind==Kind.Harvester&&e.cargo>0&&!dumping&&(rig.Size>=9||chosen||Accessible))
                    markers.Ring(pos+V.up*.988f,pixel*4.8f,pixel*1.713f,Amber,4);
                if(!HideSignals&&e.owner>=0&&e.kind!=Kind.Ore)
                {
                    bool working=dumping||building&&(e.progress<1000||e.train>0&&e.train<1000);
                    bool health=showHealth&&e.hp>0&&e.maxHp>0;
                    int stars=vehicle&&(chosen||health)?e.stars:0;
                    if(working||health||stars>0)
                    {
                        float y=block?RoofMarker(Block(e)):building?ModelYard.Roof(e.kind,faction==1,far)*scale.y:
                            foot?SoldierScale*.302f:d.air?Mathf.Max(.88f,r+.18f):e.kind==Kind.Harvester?1.49f:1.12f;
                        V top=pos+V.up*y;
                        if(working)
                        {
                            V bar=top+camera.transform.up*(pixel*5f);
                            V dir=camera.transform.right*(pixel*Mathf.Clamp(r*.76f/pixel,10,building?48:30));
                            markers.ScreenBeam(bar-dir,bar+dir,pixel*5.5f,Ink);
                            markers.ScreenBeam(bar-dir,bar+dir*((e.progress<1000?e.progress:e.train)*.002f-1),pixel*3.1f,Amber);
                        }
                        // Leave space for the amber work bar, infantry chevrons and crew lights.
                        top+=markUp*(working?13:(foot&&!chosen||CrewVehicle(e.kind))?11:6);
                        if(health)
                        {
                            float half=Mathf.Clamp(r*.76f/mark,foot?7:building?18:11,foot?14:building?48:27);
                            float hp=Mathf.Clamp01((float)e.hp/e.maxHp);
                            V left=top-markRight*half,right=top+markRight*half;
                            markers.ScreenBeam(left-markRight,right+markRight,mark*5.6f,Ink);
                            markers.ScreenBeam(left,left+markRight*Mathf.Max(1,2*half*hp),mark*3.4f,hp<=.25f?Danger:hp<=.5f?Amber:Ok);
                            top+=markUp*9;
                        }
                        if(stars>0)RankStars(top,markRight,markUp,stars);
                    }
                    if(Accessible && self>=0 && view.players[e.owner].team!=view.players[self].team)
                        fx.Ring(ground,.97f*r,pixel*2,Amber,4);
                }
            }
            if(!HideSignals&&view.story.id!=0&&view.seat==0)
            {
                var m=view.story;
                V point=new V(m.x,.096f,m.z);
                float radius=m.Goal.type switch {
                    ObjectiveType.Reach=>4, ObjectiveType.Secure=>5,
                    ObjectiveType.Build when m.id==16=>m.Goal.kind==Kind.Beacon?4:6,
                    _=>2.35f};
                fx.Ring(point,radius,Mathf.Max(.048f,pixel*2.4f),Fade(Amber,.94f),48,true);
                fx.Sectors(point,radius+.18f,pixel*2.7f,Amber);
                markers.Brackets(point,.53f,pixel*2.1f,Amber);
            }
            if(place!=Kind.None)
            {
                V g=new V(site.x,.1f,site.y);
                var col=!legal?Danger:narrowLane?Amber:Ok;
                int coat=!legal?InvalidSite:cutsLane?CutSite:ValidSite;
                var preview=camps[(int)place*Nations.Count+view.players[self].faction];
                if(preview!=null)Coated(preview.pieces[4],preview.key+4,coat,g,Quaternion.identity,V.one,false);
                else Use((int)place,Nations.Family(view.players[self].faction),coat,false).Add(Matrix4x4.TRS(g,Quaternion.identity,new V(.87f,.69f,.87f)));
                float span=Catalog.Get(place).size*.5f;
                fx.Tile(g,span,Fade(col,.39f));
                markers.Brackets(g,span*1.28f,Mathf.Max(.08f,pixel*3.46f),col);
                if(place==Kind.Depot&&legal&&view.UsesRefinerySlots)RefineryBays(view,g,true,true,true);
            }
            DrawCoverage(view,self,selection,place,site,pixel);
            DrawCasualties(view,width,height,alpha,pixel);
            DrawFragments(view,width,height,alpha,pixel);
            Occupation(view,self,pixel,dt);
            foreach(var batch in batches.Values)
            {
                if(batch.count>0)batch.Flush();
                Batches+=batch.calls;batch.calls=0;
            }
            for(int i=0;i<effects.Length;i++)
            {
                ref var e=ref effects[i];
                if(e.t>=e.life)continue;
                e.t+=dt;
                float f=Mathf.Min(e.t/e.life,1f);
                Color c=Fade(e.color,(1-f)*(ReduceFlash?.47f:1));
                if(e.ray)
                {
                    if(e.round)DrawRound(ref e,view,f,dt,pixel);
                    else if(e.rifle)air.Tracer(e.a,e.b,f,pixel);else air.Trace(e.a,e.b,f,e.color,e.source);
                }
                else
                {
                    if(HideSignals)continue;
                    fx.Ring(e.a,e.size*(.22f+f),.06f+pixel,c,32);
                    for(int k=0;k<6;k++)
                    {
                        var v=new V(Mathf.Cos(k*1.047f),2*(1-f),Mathf.Sin(k*1.047f));
                        fx.Tile(e.a+v*(e.size*f),.09f*(1-f),c);
                    }
                }
            }
            FlushRounds(missiles);
            FlushRounds(pylons);
            FlushRounds(shells);
            if(!HideSignals)PathHints(view,self,selection,pixel);
            Mixer?.Field(travelling,industry,travelling==0?0:pan/(width*travelling)*2-1);
            air.Render(dt);
            WorldDraws=Batches+island.DrawCalls+(fx.Submitting?1:0)+(markers.Submitting?1:0)+(air.Submitting?1:0);
            fx.Paint();markers.Paint();
        }
    }
}
