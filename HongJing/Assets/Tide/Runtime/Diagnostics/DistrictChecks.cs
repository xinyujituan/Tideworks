#if !TIDE_PUBLIC
using System.Collections;
using System.Linq;
using UnityEngine;
using Tide.Sim;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        IEnumerator CheckFlightDeck()
        {
            yield return PressUI("街区突围");
            yield return PressUI(Catalog.Factions[side]);
            yield return PressUI("美国");
            yield return PressUI("确认选择");
            yield return PressUI("空中突袭");
            Check(DraftGame().seed==FrontierOpening.AirSeed && side==1,"air doctrine and nation committed");
            yield return Picture("13-raid",.062f);
            yield return PressUI("开始对局");
            float limit=Time.realtimeSinceStartup+50;
            while(!Session && ScreenPage==Page.Resuming && Time.realtimeSinceStartup<limit)yield return null;
            yield return LayoutReady();
            if(!Session||!Game.AirRaid){Check(false,"missing air raid");yield break;}
            int plane=Owned(Kind.Tempest).id,field=Owned(Kind.Tempest).airfield;
            Check(Game.View.UsesAirOps && Game.Me.tech==2 && field>0 &&
                Command.Selected.Count==3 && Command.Selected.All(id=>Game.View.Find(id).kind==Kind.Jetpack)&&
                Command.Groups[2].Count==2 && Command.Groups[3].Single()==plane && Command.Groups[4].Count==2,
                "air raid grouped and live, jet rifle team selected");
            Check(AirOps.Assigned(Game.View,field)==2 && Owned(Kind.Flak).id>0 && Owned(Kind.Missile).id==0,"gun access and two bays");
            int start=Game.View.tick;
            // Observe the actual air operation. Arrival varies with traffic,
            // and several room ticks can elapse between frames on mobile.
            while(Game.View.tick<start+4*World.Hz && Owned(Kind.Tempest).flight!=FlightStage.Sortie &&
                Time.realtimeSinceStartup<limit)yield return null;
            Check(Owned(Kind.Tempest).flight==FlightStage.Sortie&&Owned(Kind.Tempest).altitude==1000,"scramble reaches altitude");
            Check(Game.View.Renderable().Any(e=>e.owner==0&&e.kind==Kind.Jetpack&&e.train==0&&e.lastAction>0),"rifles fire in flight");
            yield return Picture("14-jetpack",.037f);
            yield return PressUI("步兵");
            Check(cardCount==(Game.View.UsesOperations?7:Game.View.UsesFieldDamage?5:4) &&
                (!Game.View.UsesOperations||cards.Take(cardCount).Any(c=>c.def.kind==Kind.Spy)&&
                    cards.Take(cardCount).Any(c=>c.def.kind==Kind.Sniper)) &&
                (!Game.View.UsesFieldDamage||cards.Take(cardCount).Any(c=>c.def.kind==Kind.Medic)) &&
                cards.Take(cardCount).Any(c=>c.def.kind==Kind.Jetpack) &&
                !cards.Take(cardCount).Any(c=>c.def.kind==Kind.Missile),"national infantry tab");
            int budget=Game.Me.spent;
            yield return PressUI("增援",Kind.Jetpack);
            Check(Game.Me.spent==budget+CurrentDef(Kind.Jetpack).cost,"recruit one flyer");
            yield return Picture("15-barracks",.07f);
            yield return PressUI("建造");
            Check(cardCount==11 && cards.Take(cardCount).Any(c=>c.def.kind==Kind.Flak),"flak constructible");
            yield return Picture("16-gun-build",.064f);
            var airfield=Game.View.Find(field);
            Command.Select(field);Rig.Seek(new Vector2(airfield.x,airfield.z),true);Rig.SetSize(4.2f,true);
            yield return LayoutReady();
            Check(berths.All(t=>t!=null) && apronIds.All(id=>id==plane) && cardCount==4,"two linked bomber bays, 4 recipes");
            int prior=Game.Me.spent;
            yield return PressUI("满位",Kind.Wisp);
            Check(Game.Me.spent==prior,"no double booking");
            yield return PressUI("机位1");
            Check(Command.Primary==plane,"select bomber by berth");
            while(Game.View.tick<start+12*World.Hz && Owned(Kind.Tempest).flight!=FlightStage.Returning &&
                Time.realtimeSinceStartup<limit)yield return null;
            Check(Owned(Kind.Tempest).flight==FlightStage.Returning && Owned(Kind.Tempest).cargo==0,"bomb released and homebound");
            Check(StoreLocal(true),"save mid-flight");
            var back=new Battle(WatchFiles.Load(activeSave));
            Check(back.AirRaid&&back.View.Find(plane).flight==FlightStage.Returning&&back.Simulation.StateHash()==Game.Simulation.StateHash(),"restore air raid in flight");
            var airborne=Owned(Kind.Tempest);
            Rig.Seek(Rig.Above(airborne.x,airborne.z,FleetRenderer.Altitude(airborne)),true);
            Rig.SetSize(3.04f,true);
            yield return Picture("16b-pass",.04f);
            Command.Select(field);
            while(Game.View.tick<start+24*World.Hz && Owned(Kind.Tempest).flight!=FlightStage.Landing &&
                Time.realtimeSinceStartup<limit)yield return null;
            var inbound=Owned(Kind.Tempest);
            Check(inbound.flight==FlightStage.Landing && inbound.altitude>0,"controlled final approach");
            Rig.Seek(Rig.Above(inbound.x,inbound.z,FleetRenderer.Altitude(inbound)),true);
            yield return Picture("16c-approach",.04f);
            Rig.Seek(new Vector2(airfield.x,airfield.z),true);Rig.SetSize(4.2f,true);
            while(Game.View.tick<start+27*World.Hz && Owned(Kind.Tempest).flight!=FlightStage.Rearming &&
                Time.realtimeSinceStartup<limit)yield return null;
            Check(Owned(Kind.Tempest).flight==FlightStage.Rearming && Owned(Kind.Tempest).altitude==0,"on apron rearming");
            yield return Picture("17-berths",.079f);
            yield return PressUI("机位2");
            yield return LayoutReady();
            Check(Command.Primary==plane && Owned(Kind.Tempest).train>0,"second berth same aircraft and reload");
            yield return Picture("18-apron",.079f);
            while(Game.View.tick<start+35*World.Hz && Owned(Kind.Tempest).flight!=FlightStage.Ready &&
                Time.realtimeSinceStartup<limit)yield return null;
            Check(Owned(Kind.Tempest).flight==FlightStage.Ready && Owned(Kind.Tempest).cargo==1,"fully rearmed");
            Check(Command.Groups[1].Count(id=>Game.View.Find(id).hp>0)>=2,"opening rifles survive an unattended first pass");
            Command.Order(Op.AttackMove,new Vector2(90,83));
            int takeoff=Game.View.tick;
            while(Game.View.tick<takeoff+4*World.Hz && Owned(Kind.Tempest).flight!=FlightStage.Sortie &&
                Time.realtimeSinceStartup<limit)yield return null;
            Check(Owned(Kind.Tempest).flight==FlightStage.Sortie,"second takeoff after service");
            yield return PressUI("返航");
            yield return LayoutReady();
            Check(Owned(Kind.Tempest).flight==FlightStage.Returning||Owned(Kind.Tempest).flight==FlightStage.Landing,"manual recall");
            RetireSave();Port();yield return null;
        }

        // Standalone player, public menu buttons, filtered side only.
        IEnumerator DistrictChecks()
        {
            yield return PressUI("街区突围");
            Check(ScreenPage==Page.Council&&DraftGame().map==Frontier.Id&&SeatCount==2,"district brief");
            yield return Picture("07-staging",.069f);
            yield return PressUI("开始对局");
            float limit=Time.realtimeSinceStartup+45;
            while(!Session&&ScreenPage==Page.Resuming&&Time.realtimeSinceStartup<limit)yield return null;
            yield return LayoutReady();
            if(!Session||!Game.District){Check(false,"street battle missing");yield break;}
            var carrier=Owned(Kind.Carrier);
            var kit=Owned(Kind.Modular);
            var block=Game.View.Renderable().FirstOrDefault(e=>e.kind==Kind.House&&e.x==76&&e.z==82);
            Check(Game.Map.id==Frontier.Id&&Game.View.UsesCombinedArms&&Game.Me.spent>=3000&&
                Command.Primary==carrier.id&&CombinedArms.Count(carrier.manifest)==4&&block.id!=0,
                "paid opening; full transport selected");
            Check(Owned(Kind.Bastion).id>0&&Owned(Kind.Runner).id>0&&Owned(Kind.Weaver).id>0&&
                Owned(Kind.Wisp).id>0&&Owned(Kind.Glider).id>0&&Owned(Kind.Rotor).id>0&&
                kit.module==(AirOps.InfantryAA(Game.Me.faction)?Kind.Missile:Kind.Guard)&&
                (Owned(Kind.Jetpack).id>0)==AirOps.FlightTroops(Game.Me.faction),"national land and air");
            Check(Command.Groups[0].Count>=4&&Command.Groups[1].SingleOrDefault()==carrier.id&&
                Command.Groups[2].SingleOrDefault()==kit.id&&Command.Groups[3].Count==(AirOps.FlightTroops(Game.Me.faction)?4:3)&&Command.Groups[4].Count>=4,
                "five hot groups including air and foot");
            yield return Picture("08-street",.07f);
            int people=Game.Me.units,n=Game.Commands;
            int[] existing=Game.View.Renderable().Where(e=>e.owner==0).Select(e=>e.id).ToArray();
            yield return PressUI("全部下车");
            yield return LayoutReady();
            Check(Owned(Kind.Carrier).manifest==0&&Game.Me.units==people&&Game.Commands==n+1,"all leave in one order");
            Check(Command.Selected.Count==4&&Command.Selected.All(id=>!existing.Contains(id)&&
                CombinedArms.Infantry(Game.View.Find(id).kind)),"only the actual squad selected");
            Check(CombinedArms.Count(Owned(Kind.Carrier).manifest)==0&&Game.View.events.Count(ev=>
                ev.kind==EventKind.Disembarked&&ev.entity==carrier.id)==4,"four acknowledged transfer events");
            var dismounted=Command.Selected.ToArray();
            if(dismounted.Length!=4)yield break;
            yield return Picture("09-dismounted",.064f);
            yield return PressUI("登车 / 驻楼");
            yield return LayoutReady();
            var at=FocusPoint(block.x,block.z,1.18f);
            Check(Command.Mode==Op.Board&&Command.Pick(at,true,Options.TapRadius)==block.id,"house touch hit and explicit mode");
            TapAt(at,true);
            Check(Game.Commands==n+2,"one tap dispatch to neutral block");
            int until=Game.View.tick+152;
            while(Game.View.tick<until&&CombinedArms.Count(Game.View.Find(block.id).manifest)!=4)yield return null;
            yield return LayoutReady();
            Check(Command.Primary==block.id&&Command.Focus.owner==0&&CombinedArms.Count(Command.Focus.manifest)==4&&
                dismounted.All(id=>Game.View.Find(id).id==0),"squad arrived and garrison selected");
            if(Command.Primary!=block.id)yield break;
            yield return Picture("10-garrison",.079f);
            Game.Paused=true;
            int hash=Game.Simulation.StateHash();
            Check(StoreLocal(true),"save occupied house");
            var loaded=new Battle(WatchFiles.Load(activeSave));
            Check(loaded.District&&loaded.Simulation.StateHash()==hash&&loaded.View.Find(block.id).manifest==Command.Focus.manifest,
                "restore street and exact passengers");
            Game.Paused=false;
            yield return PressUI("撤出驻军");
            yield return LayoutReady();
            Check(Game.View.Find(block.id).owner<0&&Command.Selected.SetEquals(dismounted),"evacuate gives back exact soldiers and neutral house");
            Command.Group(2,false);
            yield return LayoutReady();
            yield return PressUI("卸下乘员");
            yield return LayoutReady();
            Check(Owned(Kind.Modular).module==Kind.None&&Command.Primary==kit.id,"unload national crew");
            var engineer=Game.View.Renderable().Where(e=>e.kind==Kind.Engineer&&e.owner==0)
                .OrderBy(e=>Mathf.Abs(e.x-kit.x)+Mathf.Abs(e.z-kit.z)).FirstOrDefault();
            Command.Select(engineer.id);
            yield return LayoutReady();
            var point=FocusPoint(kit.x,kit.z,.33f);
            int before=Game.Commands;
            TapAt(point,true);
            Check(Game.Commands==before+1,"context tap infantry to vehicle");
            until=Game.View.tick+165;
            while(Game.View.tick<until&&Owned(Kind.Modular).module!=Kind.Engineer)yield return null;
            yield return LayoutReady();
            Check(Owned(Kind.Modular).module==Kind.Engineer&&Command.Focus.id==kit.id,"repair turret replaces original weapon");
            yield return Picture("11-repair",.061f);
            foreach(string tab in new[]{"步兵","战车","支援","空军"})
            {
                yield return PressUI(tab);
                Check(category>0&&Categories[category]==tab&&cardCount==Roster[category].Length,"roster "+tab+" cards="+cardCount);
                yield return Picture("12-branch-"+category,.065f);
                if(tab=="战车")
                {
                    int spent=Game.Me.spent;
                    yield return PressUI("增援",Kind.Carrier);
                    Check(Game.Me.spent==spent+CurrentDef(Kind.Carrier).cost,"buy another APC for exact price");
                }
            }
            RetireSave();Port();
            yield return null;
        }
    }
}
#endif
