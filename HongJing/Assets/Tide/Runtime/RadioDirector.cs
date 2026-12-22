using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using Tide.Sim;

namespace Tide.Client
{
    // One half-duplex voice channel. The position of an attack is carried by a separate alarm.
    internal sealed class RadioDirector
    {
        enum Lane { Input, Production, Report, Threat, End }
        enum Risk { None, Field, Air, Hauler, Site, Lost, Core }
        struct Message
        {
            public string key;
            public int versions;
            public float until;
        }
        readonly ClientOptions settings;
        readonly AudioSource voice,alarm;
        readonly Dictionary<string,AudioClip> clips=new Dictionary<string,AudioClip>(288);
        readonly Dictionary<string,int> turns=new Dictionary<string,int>();
        readonly Dictionary<string,int> played=new Dictionary<string,int>();
        readonly Dictionary<string,float> next=new Dictionary<string,float>();
        readonly Message[] waiting=new Message[5];
        readonly float[] warnings=new float[7];
        float clock,free,fieldAt,baseAt,orderAt,readyAt;
        Risk strongest,lastRisk;
        Kind victim;
        float side;
        bool silenced;
        public float Duck {get;private set;}
        public bool Loaded=>clips.Count>=281;
        public RadioDirector(ClientOptions options,AudioSource speech,AudioSource bell)
        {
            settings=options;
            voice=speech;alarm=bell;
            voice.priority=8;alarm.priority=5;
            foreach(var clip in Resources.LoadAll<AudioClip>("Tide/Radio"))clips.Add(clip.name,clip);
            if(!Loaded)Debug.LogWarning("战场语音库不完整 · "+clips.Count);
        }
        public void Reset()
        {
            voice.Stop();alarm.Stop();
            Array.Clear(waiting,0,waiting.Length);
            Array.Clear(warnings,0,warnings.Length);
            next.Clear();turns.Clear();
            strongest=lastRisk=Risk.None;
            clock=free=fieldAt=baseAt=orderAt=readyAt=Duck=0;
            silenced=false;
        }
        static string Role(Kind kind,int faction)=>
            faction==11&&(kind==Kind.Scout||kind==Kind.Wisp)?"Drone"+kind:kind.ToString();

        // Medics share the infantry acknowledgements. Production and damage
        // still use the dispatcher's generic announcements below.
        static string InputRole(Kind kind,int faction)=>
            Role(kind==Kind.Medic?Kind.Guard:kind,faction);

        void Queue(Lane lane,string key,float ttl,float repeat=0,int versions=1)
        {
            if(settings.sfx<=0||settings.radio<=0||silenced||key==null)return;
            if(next.TryGetValue(key,out var available)&&available>clock)return;
            if(repeat>0)next[key]=clock+repeat;
            waiting[(int)lane]=new Message{key=key,versions=versions,until=clock+ttl};
        }
        public void Select(Battle game,EntityState e)
        {
            if(game.Spectating||game.Over||e.id<=0||e.owner!=game.Self||Catalog.Get(e.kind).building)return;
            Queue(Lane.Input,InputRole(e.kind,game.Me.faction)+"_Select",.55f,.38f,e.kind is Kind.Guard or Kind.Medic?4:3);
        }
        public void Order(Battle game,Cmd cmd)
        {
            if(game.Spectating||game.Over)return;
            switch(cmd.op)
            {
                case Op.Build: Queue(Lane.Input,"Control_Build",1.1f,3);return;
                case Op.Rally: Queue(Lane.Input,"Control_Rally",.8f,3);return;
                case Op.Cancel: Queue(Lane.Input,"Field_Cancel",.7f,3);return;
                case Op.Repair:
                    if(!game.Network&&cmd.ids?.Length>0&&game.View.Find(cmd.ids[0]).repairing)
                        Queue(Lane.Input,"Field_Repair",1,3);
                    return;
            }
            if(cmd.ids==null||clock<orderAt)return;
            // Choose one spokesperson even for a whole-map mixed selection.
            foreach(int id in cmd.ids)
            {
                var e=game.View.Find(id);
                if(e.id<=0||e.owner!=game.Self||Catalog.Get(e.kind).building)continue;
                bool support=e.kind==Kind.Mender||e.kind==Kind.Engineer||e.kind==Kind.Medic;
                bool unarmed=support||e.kind==Kind.Harvester||e.module==Kind.Engineer||e.module==Kind.Medic||FieldDamage.Disabled(e);
                string action=cmd.op switch
                {
                    Op.Move=>"Move",
                    Op.Harvest=>e.kind==Kind.Harvester?"Attack":"Move",
                    Op.Follow when e.kind==Kind.Medic=>"Move",
                    Op.Follow when support=>"Attack",
                    Op.Attack or Op.ForceFire or Op.AttackMove=>unarmed?"Move":"Attack",
                    Op.Hold or Op.Stop=>"Hold",Op.Retreat=>"Retreat",
                    _=>null
                };
                if(action!=null)
                    Queue(Lane.Input,InputRole(e.kind,game.Me.faction)+"_"+action,1.15f,.45f,action=="Attack"||action=="Move"?2:1);
                else
                {
                    string field=cmd.op switch
                    {
                        Op.Board=>"Field_Board",Op.Patrol=>"Field_Patrol",Op.Scatter=>"Field_Scatter",
                        Op.Follow=>"Field_Guard",_=>null
                    };
                    if(field==null)return;
                    Queue(Lane.Input,field,1,3);
                }
                orderAt=clock+.28f;
                return;
            }
        }

        public void Report(string key,float repeat=4)=>Queue(Lane.Report,key,3.6f,repeat);
        public void Built(Kind k)
        {
            string name="Built_"+k;
            Queue(Lane.Report,clips.ContainsKey(name)?name:"Control_Built",4,1);
        }
        public void Ready(Kind k,int faction)
        {
            if(clock<readyAt)return;
            readyAt=clock+3;
            string name=Role(k,faction)+"_Ready";
            Queue(Lane.Production,clips.ContainsKey(name)?name:"Field_Unit",2.5f);
        }
        public void End(int winner,int team)
        {
            Reset();
            Queue(Lane.End,winner<0?"Control_Draw":winner==team?"Control_Win":"Control_Loss",4);
        }

        // Resolve all simultaneous hits once, before spending a cooldown on a lower-risk target.
        public void Damage(Kind k,float pan,bool lost)
        {
            Risk risk=k==Kind.Core?Risk.Core:Catalog.Get(k).building?(lost?Risk.Lost:Risk.Site):
                k==Kind.Harvester?Risk.Hauler:Catalog.Get(k).air?Risk.Air:Risk.Field;
            if(risk<=strongest||clock<warnings[(int)risk])return;
            if(clock<baseAt&&risk<=lastRisk||clock<fieldAt&&risk<Risk.Site&&risk!=Risk.Hauler)return;
            strongest=risk;victim=k;side=pan;
        }
        public void Dispatch(int faction)
        {
            var risk=strongest;strongest=Risk.None;
            if(risk==Risk.None||silenced||settings.sfx<=0)return;
            bool site=risk>=Risk.Site;
            warnings[(int)risk]=clock+(risk==Risk.Core?7:site?10:risk==Risk.Hauler?14:19);
            if(site)
            {
                baseAt=clock+6;
                lastRisk=risk;
                warnings[(int)Risk.Site]=Mathf.Max(warnings[(int)Risk.Site],baseAt);
            }
            fieldAt=clock+(site?9:10);
            if(settings.alarms>0)
            {
                var key=risk==Risk.Core?"Alarm_Core":site?"Alarm_Base":"Alarm_Field";
                if(clips.TryGetValue(key,out var clip))
                {
                    alarm.clip=clip;alarm.panStereo=side*.63f;
                    alarm.volume=settings.sfx*settings.alarms*.39f;
                    alarm.Play();Count(key);
                }
            }
            waiting[(int)Lane.Input]=default;
            if(risk==Risk.Core||risk==Risk.Site)
                Queue(Lane.Threat,risk==Risk.Core?"Alert_Core":"Alert_Base",3.4f,0,2);
            else if(risk==Risk.Lost)Queue(Lane.Threat,"Alert_Lost",3);
            else
            {
                var key=risk==Risk.Hauler?"Alert_Haul":risk==Risk.Air?"Alert_Air":"Alert_Unit";
                turns.TryGetValue(key,out int n);turns[key]=n+1;
                string call=Role(victim,faction)+"_Hit";
                Queue(Lane.Threat,n%2==0&&clips.ContainsKey(call)?call:key,2.8f);
            }
            if(settings.alarms>0)free=Mathf.Max(free,clock+.17f);
        }
        public void Step(float dt,bool damp)
        {
            clock+=dt;
            silenced=damp;
            voice.volume=settings.sfx*settings.radio*(damp?.21f:.77f);
            alarm.volume=settings.sfx*settings.alarms*(damp?.13f:.39f);
            if(damp||settings.sfx<=0||settings.radio<=0)Array.Clear(waiting,0,waiting.Length);
            else if(clock>=free&&!voice.isPlaying)
            {
                for(int i=waiting.Length-1;i>=0;i--)
                {
                    var msg=waiting[i];waiting[i]=default;
                    if(msg.key==null||clock>msg.until)continue;
                    string name=msg.key;
                    if(msg.versions>1)
                    {
                        turns.TryGetValue(name,out int n);
                        turns[name]=n+1;
                        int version=n%msg.versions+1;
                        if(version!=1||!name.StartsWith("Alert_",StringComparison.Ordinal))name+=version;
                    }
                    if(!clips.TryGetValue(name,out var clip))continue;
                    voice.clip=clip;voice.Play();Count(name);
                    free=clock+clip.length+.065f;
                    break;
                }
            }
            Duck=Mathf.MoveTowards(Duck,(voice.isPlaying&&voice.volume>0||alarm.isPlaying&&alarm.volume>0)?1:0,
                dt*(voice.isPlaying||alarm.isPlaying?15:3.4f));
        }
        void Count(string key)
        {
            played.TryGetValue(key,out int times);played[key]=times+1;
        }
        public void Save(string folder)
        {
            var rows=new StringBuilder("clip,times,lengthSeconds\n");
            foreach(var item in clips)
            {
                played.TryGetValue(item.Key,out int times);
                rows.AppendLine(FormattableString.Invariant($"{item.Key},{times},{item.Value.length:F3}"));
            }
            File.WriteAllText(Path.Combine(folder,"radio.csv"),rows.ToString());
        }
    }
}
