using System;
using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        static readonly int Motion=Shader.PropertyToID("_Pose");
        static readonly string[] regiments={"UnionScout","UnionGuard","AccordScout","AccordGuard","ArcEngineer","ArcMissile","ArcMedic","ArcSpy","ArcSniper"};
        static readonly string[] reductions={"","_M","_L"};
        readonly Mesh[] uniforms=new Mesh[regiments.Length*3];
        readonly Material[] tunics=new Material[9];
        Texture2D drill;
        internal static bool IsInfantry(Kind kind)=>CombinedArms.Infantry(kind);
        static int Regiment(Kind k,int faction)=>k==Kind.Engineer?4:k==Kind.Missile?5:k==Kind.Medic?6:k==Kind.Spy?7:k==Kind.Sniper?8:faction*2+(k==Kind.Guard?1:0);
        internal static string UniformName(Kind kind,int faction)=>regiments[Regiment(kind,faction)];
        const int BasicFrames=68, FallFrames=48, CareFrames=72;
        const int LimpStart=BasicFrames+FallFrames, BraceStart=LimpStart+32, TreatmentStart=BraceStart+16;
        internal static float LimpFrame(float progress01)=>LimpStart+31f*Mathf.Clamp01(progress01);
        internal static float CareFrame(float progress01)=>TreatmentStart+23f*Mathf.Clamp01(progress01);
        internal static Texture2D ReadDrill()
        {
            const int width=48,frames=BasicFrames+FallFrames+CareFrames;
            var upload=new byte[width*frames*8];
            void Append(string path,int first,int count)
            {
                var asset=Resources.Load<TextAsset>(path);
                var data=asset?asset.bytes:null;
                if(data==null||data.Length!=12+width*count*8||BitConverter.ToInt32(data,0)!=0x31474952||
                    BitConverter.ToInt32(data,4)!=width||BitConverter.ToInt32(data,8)!=count)
                    throw new InvalidOperationException("步兵动作数据缺失或不兼容 "+path);
                Buffer.BlockCopy(data,12,upload,first*width*8,data.Length-12);
            }
            Append("Tide/Frost/RifleDrill",0,BasicFrames);
            Append("Tide/Frost/Knockdown",BasicFrames,FallFrames);
            Append("Tide/Modern/Personnel/FieldCare",LimpStart,CareFrames);
            var palette=new Texture2D(width,frames,TextureFormat.RGBAHalf,false,true)
            {name="16 骨骼 · "+frames+" 帧",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            palette.SetPixelData(upload,0);palette.Apply(false,true);
            return palette;
        }
        void PrepareInfantry()
        {
            drill=ReadDrill();
            var shader=Resources.Load<Shader>("Tide/FieldKit");
            for(int i=0;i<tunics.Length;i++)
            {
                var m=tunics[i]=new Material(shader){name="野战服 "+i,enableInstancing=SystemInfo.supportsInstancing};
                m.SetTexture("_Drill",drill);
            }
            for(int j=0;j<uniforms.Length;j++)
            {
                string folder=FleetAssembly.Personnel(regiments[j/3])?"Tide/Modern/Personnel/":"Tide/Frost/";
                var mesh=Resources.Load<Mesh>(folder+regiments[j/3]+reductions[j%3]);
                if(!mesh||!mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))
                    throw new InvalidOperationException("未导入步兵 "+regiments[j/3]+reductions[j%3]);
                uniforms[j]=mesh;
            }
        }
        void ReleaseInfantry()
        {
            if(drill)UnityEngine.Object.Destroy(drill);
            foreach(var coat in tunics)UnityEngine.Object.Destroy(coat);
        }
        // Modest enlargement at command zoom maintains a clickable silhouette.
        float SoldierScale=>Mathf.Clamp(1.083f+rig.Size*.12f,1.28f,2.68f);
        // Live poses, including the extended weapon, fit a 64-unit disc.
        static float UniformScale(Kind kind,float requested)=>kind switch {
            Kind.Guard=>Mathf.Min(requested,2.45f),
            Kind.Missile=>Mathf.Min(requested,2.18f),
            Kind.Sniper=>Mathf.Min(requested,2.04f),
            _=>requested};
        void Rifleman(ref Pose p,EntityState e,V pos,Quaternion rot,int faction,int team,float step,float pixel,int tick,bool far,bool usesFieldDamage)
        {
            float size=UniformScale(e.kind,SoldierScale);
            int detail=Low?(far?2:1):rig.Size>20f||pixel>.0215f?2:pixel>.00725f||rig.Size>7.8f?1:0;
            int model=Regiment(e.kind,faction)*3+detail;
            bool cast=!Low&&rig.Size<18;
            int key=2000000+32*model+team+(cast?0:16);
            if(!batches.TryGetValue(key,out var b))
                batches[key]=b=new Batch(camera,uniforms[model],tunics[team],cast,true);
            float clock=tick-1+step;
            float idle=Mathf.Repeat(clock*.0187f+e.id*.726975f,1);
            float elapsed=e.lastAction>0?clock-e.lastAction:100;
            bool hurt=usesFieldDamage&&FieldDamage.Limping(e), medic=e.kind==Kind.Medic;
            float stand=(hurt?BraceStart:0)+idle*15;
            if(medic)
            {
                // The target is exposed only during the first part of the aid
                // contact. Finish the kneel and return to neutral after it clears.
                float cycle=Catalog.Get(e.kind).cooldown;
                if(elapsed<cycle&&(e.target>0||elapsed>=1))stand=CareFrame((elapsed+1)/cycle);
            }
            else if(elapsed<4)stand=60+7*Mathf.Clamp01((elapsed+.93f)*.211f);
            else if(!hurt&&(e.target>0||elapsed<12))stand=48+11*idle;
            float stride=Mathf.Repeat(p.phaseStart+(p.phase-p.phaseStart)*step,1);
            float run=Mathf.LerpUnclamped(p.walkStart,p.walk,step);
            float gait=hurt?LimpFrame(stride):16+stride*31;
            // Foot units have no wheel tracks. Latch one belt-pouch release on
            // crossing the damage threshold, independent of subsequent hits.
            float drop=0;
            if(hurt)
            {
                if(p.lastTrail<=0)p.lastTrail=tick;
                drop=1+Mathf.Clamp01((clock-p.lastTrail)/(World.Hz*.64f));
            }
            else p.lastTrail=0;
            // A direct sample is three half-precision texel fetches. Crossfade only on transitions.
            Vector4 sample=run>=.999f?new Vector4(gait,0,0,drop):new Vector4(stand,gait,run,drop);
            b.Add(Matrix4x4.TRS(pos,rot,V.one*size),sample);
        }
        static void StepFeet(ref Pose p,bool spawn,bool moving,float distance,float seconds,int id,float alpha)
        {
            if(spawn)
            {
                p.phase=p.phaseStart=Mathf.Repeat(id*.61803399f,1);
                p.walkStart=p.walk=0;
                return;
            }
            p.phaseStart=Mathf.Repeat(Mathf.LerpUnclamped(p.phaseStart,p.phase,alpha),1);
            p.phase=p.phaseStart+(moving?Mathf.Min(distance*1.89f,seconds*3.11f):0);
            p.walkStart=Mathf.LerpUnclamped(p.walkStart,p.walk,alpha);
            p.walk=Mathf.MoveTowards(p.walkStart,moving?1:0,seconds*9.6f);
        }
        static V RifleTip(Kind k,V origin,V aim,float size)
        {
            var forward=V.ProjectOnPlane(aim,V.up).normalized;
            return origin+(forward*(k==Kind.Sniper?1.314f:k==Kind.Guard?1.151f:.979f)+V.Cross(V.up,forward)*.169f+V.up*1.462f)*(UniformScale(k,size)/6f);
        }
    }
}
