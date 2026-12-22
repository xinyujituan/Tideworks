using System;
using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        // The four stages occupy the same local coordinate system throughout
        // construction. The far mesh is used only after a site is complete.
        sealed class Compound
        {
            public readonly int key;
            public readonly Mesh[] pieces,devices;
            public Compound(int key,string name,string forge)
            {
                this.key=key;
                if(forge!=null)devices=MotorAssets(new[]{forge+"Forge_Shutter",forge+"Forge_Trolley"});
                pieces=MotorAssets(new[]{name+"_Base",name+"_Frame",name+"_Wall",name+"_Gear",name+"_L"});
            }
        }
        readonly Compound[] camps=new Compound[Catalog.KindCount*Nations.Count];
        Mesh dish,impeller;
        void RegisterCamp(Kind k,string name)
        {
            int slot=(int)k*Nations.Count;
            for(int i=0;i<Nations.Count;i++)
            {
                int variant=FleetAssembly.Variant(k,i);
                camps[slot+i]=variant==i?new Compound(5600+(slot+i)*8,FleetAssembly.Group(k,i)+name,
                    k==Kind.Yard?FleetAssembly.FactoryPrefix(i):null):camps[slot+variant];
            }
        }
        void PrepareCompounds()
        {
            surface[ValidSite].SetColor("_Fleet",Ok);
            surface[InvalidSite].SetColor("_Fleet",Danger);
            surface[CutSite].SetColor("_Fleet",Amber);
            for(int j=ValidSite;j<=CutSite;j++)surface[j].SetFloat("_Placement",1);
            FitPlant();
            RegisterCamp(Kind.Core,"Command");
            RegisterCamp(Kind.Turbine,"Grid");
            RegisterCamp(Kind.Depot,"Oreworks");
            RegisterCamp(Kind.Barracks,"Billets");
            RegisterCamp(Kind.Yard,"Forge");
            dish=Resources.Load<Mesh>("Tide/Frost/Command_Dish");
            impeller=Resources.Load<Mesh>("Tide/Frost/Grid_Fan");
            if(!dish||!impeller)throw new InvalidOperationException("未导入基地活动设备");
        }
        static readonly float[] When={0,.135f,.376f,.637f};
        static readonly float[] Until={.192f,.534f,.813f,1};
        void Camp(Compound camp,EntityState e,ref Pose pose,V pos,int side,int team,bool far,float ticks,float dt,float alpha,bool powered)
        {
            float progress=e.progress*.001f;
            bool done=e.progress>=1000;
            bool lod=done&&(far||rig.Size>17.1f);
            if(lod)
            {
                Coated(camp.pieces[4],camp.key+4,team,pos,Quaternion.identity,V.one);
            }
            else
            {
                for(int i=0;i<4;i++)
                {
                    if(progress<When[i])break;
                    Mesh part=camp.pieces[i];
                    float built=done?1:SmoothStage((progress-When[i])/(Until[i]-When[i]));
                    float drop=part.bounds.max.y*(1-built);
                    // With the work zone below ground only installed sections
                    // are visible. No scaling of stairs, doors or wall panels.
                    V origin=pos-V.up*drop;
                    // Only loose equipment can be lost. Keep the gun platform,
                    // walls and support frame under an operating defence.
                    bool gear=i==3&&e.kind!=Kind.Spire&&e.kind!=Kind.Flak&&e.kind!=Kind.Hangar;
                    if(gear&&(wear.gone&Loss.Panel)!=0)continue;
                    Coated(part,camp.key+i,team,origin,Quaternion.identity,V.one);
                }
                if(!done)
                {
                    float reach=Catalog.Get(e.kind).size*.393f;
                    float t=ticks*.125f+.861f*e.id;
                    for(int s=-1;s<=1;s+=2)
                        air.Weld(pos+new V(s*reach*Mathf.Cos(t),.098f+.681f*progress,s*reach*Mathf.Sin(t)),t*2.576f+s);
                }
            }
            if(!done)return;
            // Work lights are bolted to the equipment layer, not the roof.
            // Their sources leave with the fixtures and return after repair.
            bool lit=!lod&&(wear.gone&Loss.Panel)==0;
            switch(e.kind)
            {
                case Kind.Core:
                    V post=pos+new V((side==1?-2.923f:-3.923f)/6,1.883f,(side==1?3.563f:3.143f)/6);
                    Coated(dish,94,0,post,Quaternion.Euler(0,160+Mathf.Sin(.027f*ticks+e.id*.516f)*52,0),V.one,role:Loss.Fixture);
                    if(lit)
                    {
                        air.Lamp(pos+new V((side==1?6.524f:5.524f)/6,2.376f,.858f),Danger,ReduceFlash?.3f:.38f+.27f*Mathf.Sin(.24f*ticks),.164f,false);
                        for(int s=-1;s<=1;s+=2)air.Lamp(pos+new V(s*2.276f,1.005f,-2.063f),new Color(1,.839f,.634f),.688f,.336f,false);
                    }
                    break;
                case Kind.Turbine:
                    Coated(impeller,96,0,pos+new V(-.34617f,1.064f,.12467f),Quaternion.Euler(0,ticks*(ReduceFlash?1.55f:4.89f),0),V.one,false,Loss.Fixture);
                    if(lit)air.Lamp(pos+new V(.803f,.867f,-.096f),Amber,.443f,.182f,false);
                    break;
                case Kind.Barracks:
                    if(lit)
                    {
                        air.Lamp(pos+new V(-.623f,.509f,-.911f),e.blocked?Danger:e.train>0?Mint:Amber,.441f,.245f,false);
                        air.Lamp(pos+new V(1.265f,1.116f,.724f),Danger,.238f,.13f,false);
                    }
                    break;
                case Kind.Yard:
                    if(!lod)
                    {
                        bool opening=e.train>=752||e.blocked;
                        pose.shutter=Mathf.MoveTowards(pose.shutter,opening?1:0,dt*2.03f);
                        float rise=SmoothStage(pose.shutter);
                        if(rise<.991f)
                        {
                            // The lower rail winds into a fixed roller at lintel height.
                            V at=pos+new V(-.3302f,.057f+rise*.906f,-1.142f);
                            Coated(camp.devices[0],camp.key+5,team,at,Quaternion.identity,new V(1,1-rise,1),role:Loss.Panel);
                        }
                        float travel=e.train>0?Mathf.Sin(ticks*.037f+e.id)*.572f:.507f;
                        Coated(camp.devices[1],camp.key+6,0,pos+new V(-.33f+travel,1.043f,-1.773f),Quaternion.identity,V.one,role:Loss.Fixture);
                        if(!lit)break;
                        for(int s=-1;s<=1;s+=2)
                            air.Lamp(pos+new V(-.33f+s*.623f,.844f,-1.212f),e.blocked?Danger:opening?Mint:Amber,.55f,.19f,false);
                        if(e.train>0&&e.train<815)air.Weld(pos+new V(-.33f+.183f*Mathf.Sin(ticks*.197f),.232f,-.89f),ticks*.248f);
                    }
                    break;
                default:
                    ActivePlant(e,ref pose,pos,side,team,lod,ticks,dt,alpha,powered);
                    break;
                case Kind.Depot:
                    if(lit)air.Lamp(pos+new V(-.157f,.243f,-.76f),Amber,.661f,.378f,false);
                    break;
            }
        }
    }
}
