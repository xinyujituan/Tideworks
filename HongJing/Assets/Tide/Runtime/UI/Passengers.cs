using System;
using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class CommandPost
    {
        int boardingTarget;
        // A grouped unloading is a two-click deploy action on a small screen.
        // Do not trust a local request. Match a seat-filtered transfer event,
        // a changed manifest, and only newly visible soldiers of our own side.
        int ramp,rampTick,rampManifest,rampCursor;
        readonly System.Collections.Generic.HashSet<int> onFoot=new System.Collections.Generic.HashSet<int>();
        readonly int[] rampSquad=new int[4];

        void WatchRamp(EntityState e)
        {
            ramp=0;
            if(e.kind==Kind.Modular||Selected.Count!=1)return;
            onFoot.Clear();
            foreach(var p in Frame.Renderable())
                if(p.owner==Battle.Self&&CombinedArms.Infantry(p.kind))onFoot.Add(p.id);
            ramp=e.id;rampManifest=e.manifest;rampTick=Frame.tick;
            var events=Frame.events;
            rampCursor=events==null||events.Length==0?0:events[events.Length-1].id;
        }

        void ReselectSquad()
        {
            if(ramp==0)return;
            if(Primary!=ramp||Selected.Count!=1||Frame.tick<rampTick||Frame.tick>rampTick+World.Hz*3||
               HasMode||Battle.Spectating){ramp=0;return;}
            var host=Frame.Find(ramp);
            if(host.id==0){ramp=0;return;}
            int exited=CombinedArms.Count(rampManifest)-CombinedArms.Count(host.manifest);
            if(exited<=0||Frame.events==null)return;
            int confirmed=0;
            float x=host.x,z=host.z;
            foreach(var evt in Frame.events)
            {
                if(evt.id<=rampCursor||evt.entity!=ramp||evt.owner!=Battle.Self||evt.kind!=EventKind.Disembarked)continue;
                x=evt.x;z=evt.z;++confirmed;
            }
            if(confirmed==0)return;
            ramp=0;
            if(confirmed!=exited)return;
            int found=0,used=0;
            foreach(var p in Frame.Renderable())
            {
                if(p.owner!=Battle.Self||!CombinedArms.Infantry(p.kind)||onFoot.Contains(p.id))continue;
                float dx=x-p.x,dz=z-p.z;
                if(dx*dx+dz*dz>15f)continue;
                bool trained=false;
                foreach(var evt in Frame.events)
                    if(evt.id>rampCursor&&evt.entity==p.id&&evt.kind==EventKind.Trained){trained=true;break;}
                if(trained)continue;
                for(int j=0;j<exited;j++)
                {
                    if((used&(1<<j))!=0||CombinedArms.Passenger(rampManifest,j)!=p.kind)continue;
                    used|=1<<j;rampSquad[found++]=p.id;break;
                }
            }
            if(found!=exited)return;
            Selected.Clear();Nearby.Clear();
            for(int i=0;i<found;i++)Selected.Add(rampSquad[i]);
            Primary=rampSquad[0];
            Notify();
            int remaining=CombinedArms.Count(host.manifest);
            Feedback?.Invoke(remaining>0?
                found+" 人已撤出并选中，仍有 "+remaining+" 人在"+(host.kind==Kind.House?"楼内":"车内")+"，请让出空位":
                host.kind==Kind.House?found+" 名驻军已撤出，现已选中":
                found+" 名步兵已选中，点「登车 / 驻楼」再点黄标楼房",false);
        }

        public bool HasInfantry
        {
            get
            {
                if(!Frame.UsesCombinedArms||!IsArmy)return false;
                foreach(int id in Selected)
                {
                    var e=Frame.Find(id);
                    if(e.owner==Battle.Self&&CombinedArms.Infantry(e.kind))return true;
                }
                return false;
            }
        }
        public bool BoardTarget(EntityState host) =>
            host.id!=0&&CombinedArms.Capacity(host.kind)>0&&!Selected.Contains(host.id)&&
            (host.owner==Battle.Self||host.kind==Kind.House&&host.owner<0)&&HasInfantry;

        void Embark(EntityState host,bool append)
        {
            if(!BoardTarget(host))
            {
                Feedback?.Invoke("选中步兵，再点己方载具或可进入的楼房",true);
                return;
            }
            int room=CombinedArms.Capacity(host.kind)-CombinedArms.Count(host.manifest);
            if(room<=0){Feedback?.Invoke("已经满员，先点乘员让他出来",true);return;}
            // Small groups board in walking distance order. Keep any overflow
            // where it was, instead of sending the full army to a single door.
            var ids=new int[room];var dist=new float[room];int n=0;
            foreach(int id in Selected)
            {
                var e=Frame.Find(id);
                if(!CombinedArms.CanEnter(host,e,Battle.Self))continue;
                float dx=e.x-host.x,dz=e.z-host.z,d=dx*dx+dz*dz;
                int i=n;
                while(i>0&&(d<dist[i-1]||d==dist[i-1]&&id<ids[i-1]))
                {
                    if(i<room){ids[i]=ids[i-1];dist[i]=dist[i-1];}
                    --i;
                }
                if(i>=room)continue;
                ids[i]=id;dist[i]=d;if(n<room)++n;
            }
            if(n==0){Feedback?.Invoke(SpecialSelection==Kind.Spy?"间谍只能搭乘装甲运兵车":SpecialSelection==Kind.Sniper?"狙击手可以驻楼或乘运兵车":"没有适合进入的步兵",true);return;}
            if(n<ids.Length)Array.Resize(ref ids,n);
            if(!Submit(new Cmd{op=Op.Board,ids=ids,target=host.id,x=host.x,z=host.z,append=append||Chain}))return;
            boardingTarget=host.id;
            scene.Pulse(host.x,host.z,Mint,1.2f);
            string verb=host.kind==Kind.House?"前往驻防":"前往登车";
            Feedback?.Invoke(n+" 名步兵"+verb+(Selected.Count>n?"，其余部队保持原令":""),false);
            if(!append&&!Chain)Mode=Op.None;
            Notify();
        }

        public void Disembark(int id,int expected,int slot=0)
        {
            var e=Frame.Find(id);
            if(id!=Primary||e.owner!=Battle.Self||expected==0||expected!=e.manifest)
            {Feedback?.Invoke("乘员已经变化，请重新选择",true);Notify();return;}
            ramp=0;
            if(slot==0)WatchRamp(e);
            if(!Submit(new Cmd{op=Op.Disembark,ids=new[]{id},index=slot,
                kind=slot==0?Kind.None:CombinedArms.Passenger(expected,slot-1),x=e.x,z=e.z})){ramp=0;return;}
            scene.Pulse(e.x,e.z,Mint);
            Mode=Op.None;boardingTarget=0;Box=Multi=Remove=Chain=false;
            ReselectSquad();
            Notify();
        }
    }

    public sealed partial class TideGame
    {
        static string PassengerHint(EntityState b)
        {
            int n=CombinedArms.Count(b.manifest);
            if(b.kind==Kind.Modular) return n==0?"空车装机炮，换乘不同步兵改变功能":CombinedArms.ModuleName(b.module)+"  ·  点乘员下车，可重新换装";
            if(b.kind==Kind.House) return "驻军 "+n+" / 4   ·   侦察兵扩展视野，导弹兵防空";
            return "乘员 "+n+" / 4   ·   选中步兵后点车登乘";
        }
        static string SoldierName(Kind k)=>k switch {
            Kind.Sniper=>"狙击手",Kind.Spy=>"间谍",Kind.Guard=>"装甲兵",Kind.Scout=>"侦察兵",Kind.Engineer=>"工程兵",Kind.Medic=>"医疗兵",Kind.Missile=>"导弹兵",_=>"空位"};
        void TransportPanel(EntityState host,float top)
        {
            bool building=host.kind==Kind.House;
            if(!building)UnitPanel(top,true);
            int n=CombinedArms.Count(host.manifest),slots=CombinedArms.Capacity(host.kind);
            string label=slots==1?CombinedArms.ModuleName(host.module):building?"楼内驻军":"载员舱";
            ui.Label(label+"   "+n+" / "+slots,10,-151,180,26,16,Mint);
            if(n>0)ui.Label("点兵种单独撤出",197,-151,139,26,15,Muted);
            for(int i=0;i<slots;i++)
            {
                int index=i+1;
                Kind k=CombinedArms.Passenger(host.manifest,i);
                float x=8+i*83,w=slots==1?327:78;
                string title=slots==1?(n>0?SoldierName(k)+"  ·  点此下车":"可搭载一名步兵"):SoldierName(k);
                var b=ui.Button(title,x,-120,w,52,k==Kind.None?null:()=>Command.Disembark(host.id,host.manifest,index),
                    k==Kind.None?Ink:Steel,k==Kind.None?Muted:Text,slots==1&&n>0?MarkFor(k):null,15);
                b.name="Btn·载员"+index;
                if(k!=Kind.None)ui.Fill(x+6,-72,w-12,2,(k==Kind.Engineer||k==Kind.Medic)?Ok:k==Kind.Missile?Amber:Mint);
            }
            ui.Button("取消选择",8,-59,132,48,()=>Command.Cancel(true),Deck,Muted,Mark.Cross,15);
            ui.Button(building?"撤出驻军":slots==1?"卸下乘员":"全部下车",145,-59,190,48,
                n>0?()=>Command.Disembark(host.id,host.manifest):null,n>0?Amber:Deck,n>0?Ink:Muted,Mark.Units,17,true);
        }
    }
}
