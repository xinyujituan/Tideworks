using System;
using System.IO;
using System.Text;
using UnityEngine;
using Tide.Sim;
namespace Tide.Client
{
    internal enum Cue
    {
        Tap,Select,Order,Build,Ready,Warn,Hit,Power,Win,Loss,Crystal,
        Pulse,Arc,Breakup,Glance,Anchor,Credit,Mend,Beacon,Outage,
        Kit,Treads,Cabin,Blades,Acknowledge,Acquire,Fall,Count
    }
    internal sealed class AudioDirector:IDisposable
    {
        readonly ClientOptions options;
        public readonly RadioDirector Radio;
        readonly AudioSource a,b,waves,engines,plant;
        readonly AudioSource[] pool=new AudioSource[16];
        readonly float[] weights=new float[16];
        const int count=(int)Cue.Count;
        readonly AudioClip[] cues=new AudioClip[count];
        readonly int[] plays=new int[count];
        readonly float[] next=new float[count];
        readonly System.Random random=new System.Random(1086);
        int commandIndex,stageIndex,points;
        public bool AtSea,Damp;
        float fader,sea,rumble,machinery,wake,industrial,steer,dip;
        const int rate=24000;
        public bool Loaded{get;private set;}
        public AudioDirector(GameObject root,ClientOptions settings)
        {
            options=settings;
            AudioSource Make()
            {
                var s=root.AddComponent<AudioSource>();
                s.playOnAwake=false;s.spatialBlend=0;s.dopplerLevel=0;
                return s;
            }
            Radio=new RadioDirector(settings,Make(),Make());
            Loaded=Radio.Loaded;
            AudioClip Read(string name)
            {
                var clip=Resources.Load<AudioClip>("Tide/"+name);
                if(!clip){Loaded=false;Debug.LogWarning("缺少声音资源 "+name);}
                return clip;
            }
            AudioSource Loop(string name,int priority)
            {
                var s=Make();s.priority=priority;
                s.loop=true;s.volume=0;
                s.clip=Read(name);
                if(s.clip)s.Play();
                return s;
            }
            a=Loop("Quay",41);b=Loop("Riptide",41);
            waves=Loop("CoastAudio/Quayside",134);
            engines=Loop("CoastAudio/Drivetrain",111);
            plant=Loop("CoastAudio/Forges",136);
            for(int i=0;i<pool.Length;i++)
            {
                pool[i]=Make();
                pool[i].priority=i<6?24:87;
            }
            for(int i=0;i<count;i++)
                cues[i]=i<(int)Cue.Pulse?Synthesize((Cue)i):Read("CoastAudio/"+((Cue)i).ToString());
        }
        static AudioClip Synthesize(Cue cue)
        {
            float[] notes=cue switch
            {
                Cue.Tap=>new[]{760f},Cue.Select=>new[]{523f,784f},Cue.Order=>new[]{390f,587f},Cue.Build=>new[]{220f,440f,554f},
                Cue.Ready=>new[]{587f,880f,1175f},Cue.Warn=>new[]{392f,294f,392f},Cue.Hit=>new[]{82f},
                Cue.Power=>new[]{350f,220f,165f},Cue.Win=>new[]{293.66f,440f,587.3f,740f,880f},
                Cue.Loss=>new[]{440f,349f,294f,220f},_=>new[]{1046f,1318f}
            };
            float gap=cue==Cue.Win||cue==Cue.Loss?.19f:cue==Cue.Warn?.12f:cue==Cue.Tap?.023f:.061f;
            int length=(int)(rate*(notes.Length+4)*gap);
            var sample=new float[length];var rng=new System.Random((int)cue+236);
            float noise=0;
            for(int j=0;j<notes.Length;j++)
                for(int i=0;i<rate*gap*4;i++)
                {
                    float t=i/(float)rate,w=t*notes[j]*Mathf.PI*2;
                    float env=Mathf.Min(1,t*300)*Mathf.Exp(-t*1.62f/gap);
                    noise=noise*.88f+(float)rng.NextDouble()*.22f-.11f;
                    float value=cue==Cue.Hit?noise*3+Mathf.Sin(w*(1.5f-2*t))*.52f:
                        Mathf.Sin(w)*.63f+Mathf.Sin(w*2.01f)*.24f+Mathf.Sin(w*3.03f)*.12f;
                    sample[(int)(j*gap*rate)+i]+=value*env*.5f;
                }
            var clip=AudioClip.Create("潮界 · "+cue,length,1,rate,false);clip.SetData(sample,0);return clip;
        }
        public void Field(int mobile,int industry,float side)
        {
            wake=Mathf.Sqrt(Mathf.Clamp01(mobile/12f));
            industrial=Mathf.Clamp01(industry/3f);
            steer=Mathf.Clamp(side,-.71f,.71f);
        }
        public void Reset()
        {
            Radio.Reset();
            wake=industrial=rumble=machinery=steer=dip=0;
            for(int j=6;j<pool.Length;j++)pool[j].Stop();
            Array.Clear(next,0,count);
        }
        float previous=-1,duck=1;
        public void Step(float dt)
        {
            fader=Mathf.MoveTowards(fader,AtSea?1:0,dt*.76f);
            dip=Mathf.MoveTowards(dip,0,dt);
            Radio.Step(dt,Damp);
            duck=1-Radio.Duck*.32f;
            float level=options.music*(Damp?.15f:.373f)*(1-dip*.472f)*(1-Radio.Duck*.47f);
            a.volume=level*(1-fader);b.volume=level*fader;
            float space=AtSea?(Damp?.12f:1f):0;
            sea=Mathf.MoveTowards(sea,space,dt*1.03f);
            rumble=Mathf.MoveTowards(rumble,space*wake,dt*1.91f);
            machinery=Mathf.MoveTowards(machinery,space*industrial,dt*1.21f);
            waves.volume=sea*.164f*options.sfx*duck;
            plant.volume=machinery*.182f*options.sfx*duck;
            engines.volume=rumble*.204f*options.sfx*duck;
            engines.pitch=.871f+rumble*.375f;
            engines.panStereo=Mathf.MoveTowards(engines.panStereo,steer,dt*2.7f);
            if(options.sfx*duck!=previous)
            {
                for(int j=0;j<pool.Length;j++)pool[j].volume=options.sfx*weights[j]*duck;
                previous=options.sfx*duck;
            }
        }
        public void WorldCue(Cue cue,float pan,float gain)
        {
            if(!AtSea||Damp)return;
            Play(cue,pan,gain);
        }
        public void Play(Cue cue,float pan=0,float gain=1)
        {
            int i=(int)cue;
            if(Time.unscaledTime<next[i]||options.sfx<=0||!cues[i])return;
            float wait=cue switch
            {
                Cue.Hit=>.268f,Cue.Warn=>1.7f,Cue.Ready=>.45f,Cue.Beacon=>.476f,Cue.Pulse=>.121f,
                Cue.Fall=>.14f,Cue.Kit=>.14f,Cue.Treads=>.16f,Cue.Cabin=>.16f,Cue.Blades=>.16f,
                Cue.Acquire=>.116f,Cue.Acknowledge=>.087f,Cue.Arc=>.212f,Cue.Breakup=>.257f,Cue.Glance=>.209f,Cue.Mend=>1.75f,
                Cue.Credit=>.751f,Cue.Anchor=>.577f,Cue.Outage=>3.25f,_=>.073f
            };
            next[i]=Time.unscaledTime+wait;
            bool combat=cue==Cue.Fall||cue==Cue.Pulse||cue==Cue.Arc||cue==Cue.Glance||cue==Cue.Breakup||cue==Cue.Hit;
            if(cue==Cue.Warn||cue==Cue.Outage||cue==Cue.Win||cue==Cue.Loss)dip=1;
            int idx=combat?6+stageIndex++%10:commandIndex++%6;
            var source=pool[idx];
            source.panStereo=Mathf.Clamp(pan,-.9f,.9f);
            source.pitch=cue==Cue.Win||cue==Cue.Loss?1:1+((float)random.NextDouble()-.5f)*(combat?.245f:.051f);
            float balance=cue switch
            {
                Cue.Fall=>.27f,Cue.Kit=>.44f,Cue.Treads=>.396f,Cue.Blades=>.42f,Cue.Cabin=>.42f,
                Cue.Acknowledge=>.392f,Cue.Acquire=>.405f,Cue.Glance=>.209f,Cue.Pulse=>.316f,Cue.Arc=>.346f,Cue.Breakup=>.407f,
                Cue.Credit=>.235f,Cue.Mend=>.184f,Cue.Outage=>.39f,Cue.Anchor=>.34f,
                Cue.Beacon=>.367f,Cue.Tap=>.393f,Cue.Hit=>.311f,Cue.Win=>.762f,Cue.Loss=>.74f,_=>.629f
            };
            weights[idx]=Mathf.Min(balance*gain,.83f);
            source.volume=options.sfx*weights[idx]*duck;
            source.clip=cues[i];source.Play();
            plays[i]++;points++;
        }
        public int Plays(Cue cue)=>plays[(int)cue];
        public int Total=>points;
        public void Report(string folder)
        {
            var rows=new StringBuilder("cue,times,loaded,lengthSeconds\n");
            for(int i=0;i<count;i++)
                rows.AppendLine(FormattableString.Invariant($"{(Cue)i},{plays[i]},{(cues[i]?1:0)},{(cues[i]?cues[i].length:0):F3}"));
            File.WriteAllText(Path.Combine(folder,"sound.csv"),rows.ToString());
            Radio.Save(folder);
        }
        public void Dispose()
        {
            Radio.Reset();
            foreach(var s in pool)if(s)s.Stop();
            for(int j=0;j<(int)Cue.Pulse;j++)UnityEngine.Object.Destroy(cues[j]);
        }
    }
}
