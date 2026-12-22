#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Tide.Sim;
using UnityEngine;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        // Read the real, bounded presentation state. No test switches in the
        // battle path and no access to simulation-internal actors or orders.
        internal int ReleasedHardware()
        {
            int n=0;
            for(int i=0;i<fragmentCount;i++)
                if(fragments[(fragmentHead+i)%fragments.Length].equipment)n++;
            return n;
        }
        internal bool MissingWeapon(int id)
        {
            for(int i=0;i<poseCount;i++)
                if(poses[i].id==id)return (poses[i].wear.gone&Loss.Weapon)!=0;
            return false;
        }
    }

    public sealed partial class TideGame
    {
        // Standalone, offline rendering test. Call from the port with no live
        // match or gallery. The supplied UI capture target stays in service.
        // Synthetic presentation snapshots never enter a World, replay or save.
        IEnumerator InspectFieldTrauma()
        {
            bool available=Game==null&&gallery==null&&ScreenPage==Page.Port&&Fleet.Coastline==null;
            Check(available,"field inspection starts outside any game");
            if(!available)yield break;
            var board=MapData.Create(SnowTown.Id);
            var frame=new Snapshot{
                map=board.id,seat=0,tick=100,events=Array.Empty<SimEvent>(),
                fog=new byte[board.width*board.height],
                players=new[]{new PlayerState{name="霜牙",faction=Tidemark27.Nation,team=0,power=250},
                              new PlayerState{name="联合",faction=0,team=0,power=250}}
            };
            Array.Fill(frame.fog,(byte)2);
            typeof(Snapshot).GetProperty(nameof(Snapshot.UsesFieldDamage)).SetValue(frame,true);
            var selected=new HashSet<int>();
            var menu=ui.Base.gameObject;
            bool active=menu.activeSelf,low=Fleet.Low,hidden=Fleet.HideSignals,reduce=Fleet.ReduceFlash;
            var mixer=Fleet.Mixer;
            var centre=Rig.Center;
            var desired=Rig.Desired;
            float size=Rig.Size,target=Rig.Target,lens=mainCamera.orthographicSize;
            var screenRight=mainCamera.transform.right;
            var right=new Vector2(screenRight.x,screenRight.z).normalized;
            var square=new Vector2(32,32);
            var screenUp=new Vector2(-right.y,right.x);
            float aspect=(float)Screen.width/Math.Max(1,Screen.height);
            EntityState Unit(int id,Kind kind,float x=0,float z=0,int owner=0)
            {
                Vector2 point=square+x*right+z*screenUp;
                int hp=Catalog.Get(kind).hp;
                return new EntityState{id=id,kind=kind,owner=owner,x=point.x,z=point.y,hp=hp,maxHp=hp,progress=1000};
            }
            void Hit(int index,int remaining,int weapon=0)
            {
                ref var unit=ref frame.entities[index];
                unit.hp=Math.Max(1,unit.maxHp*remaining/100);
                unit.weaponDamage=weapon;
                unit.lastHit=frame.tick+1;
            }
            void StartGroup(params EntityState[] group)
            {
                Fleet.ClearFrame();
                frame.entities=group;
                frame.tick+=90;
                Fleet.Accept(frame,0);
            }
            void Lens(float height,float halfHeight,float halfWidth,float offset=0)
            {
                var at=square+right*offset;
                Rig.Seek(Rig.Above(at.x,at.y,height),true);
                // Macro lens only for the isolated plate. The actual ray,
                // pose, LOD, projection aspect and output target remain live.
                mainCamera.orthographicSize=Mathf.Max(halfHeight,halfWidth/aspect);
            }
            IEnumerator Step(int ticks,string name=null)
            {
                // Queue each animated instance before the same LateUpdate that
                // renders the hidden player's camera and composites its canvas.
                yield return null;
                frame.tick+=ticks;
                Fleet.Accept(frame,0);
                // Advance particles over skipped simulation ticks too, so old
                // smoke cannot survive a several-second repair time jump.
                float dt=Mathf.Max(.051f,ticks/(float)World.Hz);
                Fleet.Draw(frame,0,selected,Kind.None,default,true,dt);
                yield return new WaitForEndOfFrame();
                if(name==null)yield break;
                var photo=CaptureFrame();
                Check(photo!=null,name+" captured");
                if(!photo)yield break;
                try
                {
                    int pink=0,white=0,hullPixels=0;
                    float min=1,max=0;
                    for(int j=1;j<72;j++)for(int i=1;i<128;i++)
                    {
                        Color c=photo.GetPixel(i*photo.width/128,j*photo.height/72);
                        min=Mathf.Min(min,c.grayscale);max=Mathf.Max(max,c.grayscale);
                        // The initial plate is on untouched, light snow. Draw
                        // counters alone cannot detect a stripped instancing pass.
                        if(i>27&&i<101&&j>13&&j<59&&c.grayscale<.49f)hullPixels++;
                        if(c.r>.85f&&c.g<.09f&&c.b>.85f)pink++;
                        if(c.r>.99f&&c.g>.99f&&c.b>.99f)white++;
                    }
                    if(name=="field-27-ready"||name=="field-27-hit"||name=="field-27-restored")
                        Check(hullPixels>=125,name+" visible armour against snow, samples="+hullPixels);
                    Check(max-min>.15f&&pink<10&&white<240&&Fleet.Batches>0&&
                        Fleet.VisibleUnits+Fleet.VisibleBuildings==frame.EntityCount,
                        name+" visible="+(Fleet.VisibleUnits+Fleet.VisibleBuildings)+
                        " pink="+pink+" white="+white+" released="+Fleet.ReleasedHardware());
                    File.WriteAllBytes(Path.Combine(report,name+".png"),photo.EncodeToPNG());
                    File.AppendAllText(Path.Combine(report,"frames.csv"),FormattableString.Invariant(
                        $"{name},{photo.width},{photo.height},{min:F4},{max:F4},{white/(127f*71):F6}\n"));
                }
                finally{Destroy(photo);}
            }

            try
            {
                menu.SetActive(false);
                Fleet.Mixer=null;Fleet.HideSignals=true;Fleet.Low=false;Fleet.ReduceFlash=true;
                Rig.SetSize(1.64f,true);
                Fleet.Begin(board);
                Lens(.31f,.81f,1.27f,.135f);
                StartGroup(Unit(27,Kind.Bastion));
                // A short eastbound approach presents the vehicle in three
                // quarters. It then remains at the same location for repairs.
                frame.entities[0].x+=.08f;
                yield return Step(1);
                frame.entities[0].x+=.08f;
                yield return Step(1);
                // The first Draw initializes the map bounds on the camera
                // rig. Re-seek now so the garage shot uses this board.
                Lens(.31f,.81f,1.27f,.135f);
                yield return Step(2,"field-27-ready");
                Hit(0,56,51);
                yield return Step(1);
                yield return Step(5,"field-27-hit");
                Check(!Fleet.MissingWeapon(27)&&Fleet.ReleasedHardware()==0,"first strike retains the turret");
                Hit(0,31,FieldDamage.Broken);
                yield return Step(1);
                Lens(.56f,1.04f,1.66f,.135f);
                yield return Step(5,"field-27-break");
                Check(Fleet.MissingWeapon(27)&&Fleet.ReleasedHardware()==3,"winter turret, mantlet and barrel released once");
                yield return Step(9);
                Check(Fleet.ReleasedHardware()==3,"steady failure does not repeat ejection");
                Lens(.31f,.81f,1.27f,.135f);
                yield return Step(68);
                yield return Step(1,"field-27-disabled");
                Check(Fleet.MissingWeapon(27)&&Fleet.ReleasedHardware()==0,"broken ring persists after debris expires");
                var tank=frame.entities[0];
                frame.entities=new[]{tank,Unit(28,Kind.Engineer,-.61f,-.35f)};
                yield return Step(1);
                frame.entities[1].target=27;
                frame.entities[1].order=Op.Repair;
                frame.entities[1].lastAction=frame.tick+1;
                yield return Step(1,"field-27-repair");
                var mobile=Unit(29,Kind.Modular,-1.67f,-.13f);
                mobile.module=Kind.Engineer;
                mobile.manifest=3;
                Lens(.34f,1.09f,2.13f,-.72f);
                frame.entities=new[]{tank,mobile};
                yield return Step(1);
                frame.entities[1].target=27;
                frame.entities[1].order=Op.Repair;
                frame.entities[1].lastAction=frame.tick+1;
                yield return Step(2,"field-27-mobile");
                Check(Fleet.MissingWeapon(27)&&CombinedArms.Passenger(mobile.manifest,0)==Kind.Engineer,
                    "mobile engineering crew services a disabled tank");
                Lens(.31f,.81f,1.27f,.135f);
                tank.hp=tank.maxHp;
                tank.weaponDamage=0;
                frame.entities=new[]{tank};
                yield return Step(75);
                yield return Step(1,"field-27-restored");
                Check(!Fleet.MissingWeapon(27)&&Fleet.ReleasedHardware()==0,"repair restores 27 without a second loss");

                Lens(.48f,.97f,1.97f);
                StartGroup(Unit(40,Kind.Weaver,-.94f,0,1),Unit(41,Kind.Weaver,.94f,0,1));
                yield return Step(1,"field-weaver-ready");
                Hit(1,49,74);
                yield return Step(1);
                yield return Step(5,"field-weaver-radar");
                Check(Fleet.ReleasedHardware()==1&&!Fleet.MissingWeapon(41),"independent radar released before the mount");
                Hit(1,23,FieldDamage.Broken);
                yield return Step(1);
                yield return Step(8,"field-weaver-disarmed");
                Check(Fleet.ReleasedHardware()==3&&Fleet.MissingWeapon(41)&&!Fleet.MissingWeapon(40),
                    "only the damaged Weaver loses base and pods");
                // An already disabled vehicle returning into view must not
                // reveal when it was hit or repeat the one-shot displacement.
                var weavers=frame.entities;
                frame.entities=Array.Empty<EntityState>();
                Array.Fill(frame.fog,(byte)0);
                yield return Step(80);
                Array.Fill(frame.fog,(byte)2);
                frame.entities=weavers;
                yield return Step(2);
                Check(Fleet.ReleasedHardware()==0&&Fleet.MissingWeapon(41),"reacquisition does not invent hits");

                Lens(FleetRenderer.FlightLevel,1.42f,2.91f);
                StartGroup(Unit(50,Kind.Glider,-1.38f),Unit(51,Kind.Glider,1.38f));
                yield return Step(1);
                Hit(1,17);
                yield return Step(1);
                yield return Step(5,"field-air-damage");
                Check(Fleet.ReleasedHardware()==2,"two navigation light housings fall from the damaged aircraft");

                Lens(1.09f,2.41f,3.35f);
                StartGroup(Unit(60,Kind.Core));
                yield return Step(1,"field-command-ready");
                Hit(0,20);
                yield return Step(1);
                yield return Step(6,"field-command-damage");
                Check(Fleet.ReleasedHardware()==1&&Fleet.VisibleBuildings==1,"command array detaches while structure remains");

                Lens(.19f,.408f,.696f);
                StartGroup(Unit(70,Kind.Guard,.206f),Unit(71,Kind.Medic,-.206f));
                Hit(0,29);
                yield return Step(1);
                frame.entities[1].target=70;
                frame.entities[1].order=Op.Repair;
                frame.entities[1].lastAction=frame.tick+1;
                yield return Step(1);
                yield return Step(Math.Max(2,Catalog.Get(Kind.Medic).cooldown/2),"field-medic-care");
                Check(FieldDamage.Limping(frame.entities[0]),"injured guard uses the braced pose during treatment");
                frame.entities[0].hp=frame.entities[0].maxHp;
                frame.entities[1].target=0;
                frame.entities[1].order=Op.None;
                yield return Step(40);
                yield return Step(1,"field-medic-restored");
                Check(!FieldDamage.Limping(frame.entities[0]),"treated guard returns to idle");
            }
            finally
            {
                Fleet.End();
                Fleet.Low=low;Fleet.HideSignals=hidden;Fleet.ReduceFlash=reduce;Fleet.Mixer=mixer;
                Rig.SetSize(size,true);Rig.Seek(centre,true);
                Rig.SetSize(target,false);Rig.Seek(desired);
                mainCamera.orthographicSize=lens;
                if(menu)menu.SetActive(active);
            }
            yield return null;
            Check(Game==null&&Fleet.Coastline==null&&Fleet.ReleasedHardware()==0&&ScreenPage==Page.Port,
                "isolated field inspection released its scene");
        }
    }
}
#endif
