#if !TIDE_PUBLIC
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Tide.Sim;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        IEnumerator CouncilChecks()
        {
            yield return PressUI("快速开战");
            Check(ScreenPage==Page.Council&&SeatCount==2&&draftTeam[0]!=draftTeam[1],"duel preflight");
            yield return Picture("01-duel",.12f);
            int original=side;
            yield return PressUI(Catalog.Factions[side]);
            if(ScreenPage!=Page.Country){Check(false,"no picker");yield break;}
            Check(flags.Length==Nations.Count&&flags.All(t=>t&&t.height>40&&t.width>=t.height)
                &&flags.Distinct().Count()==Nations.Count,"all country flags");
            var origins=new HashSet<string>();
            var cards=new HashSet<int>();
            for(int i=0;i<Nations.Count;i++)
            {
                yield return PressUI(Catalog.Factions[i]);
                if(previewCountry.kind!=Kind.Bastion)yield return PressUI("专属坦克");
                Check(previewCountry.choice==i&&gallery!=null&&!gallery.Building&&gallery.Pieces>=2
                    &&gallery.Pieces==gallery.Active,"distinct armour preview "+i);
                Check(side==original&&draftNation[0]==original,"preview keeps seat "+i);
                if(i==Nations.Ukraine)
                    Check(FleetAssembly.Variant(Kind.Bastion,i)==Nations.Chassis(i)&&
                        AirOps.Available(i,Kind.Drone,true)&&!AirOps.Available(2,Kind.Drone,true),"Ukraine equipment");
                else Check(origins.Add(FleetAssembly.Group(Kind.Bastion,i))&&cards.Add(FleetAssembly.Card(Kind.Bastion,i))
                    &&cards.Add(FleetAssembly.Card(Kind.Yard,i)),"artwork "+i);
                yield return PressUI("炮塔演示");
                Check(gallery.Action==1,"tank traverse "+i);
                yield return Picture("02-"+FlagCodes[i],.08f);
                yield return PressUI("战车工厂");
                Check(gallery.Building&&gallery.Active==gallery.Pieces&&gallery.Pieces>=5,"working factory "+i);
                yield return PressUI("施工演示");
                Check(gallery.Stage==0&&gallery.Active==1,"foundation first "+i);
                yield return PressUI("施工演示");
                Check(gallery.Stage==4&&gallery.Active==gallery.Pieces,"factory assembled "+i);
                if(i==1||i==4||i==10)yield return Picture("03-"+FlagCodes[i],.08f);
                if(i==Nations.Ukraine)
                {
                    yield return PressUI("自爆无人机");
                    Check(previewCountry.kind==Kind.Drone&&!gallery.Building&&gallery.Pieces>0&&gallery.Active==gallery.Pieces,"drone preview");
                    yield return PressUI("飞行演示");
                    Check(gallery.Action==1&&side==original&&draftNation[0]==original,"drone flight leaves seat unchanged");
                    yield return Picture("03-ua-flight",.59f);
                }
            }
            yield return PressUI("取消");
            Check(side==original&&ScreenPage==Page.Council&&gallery==null,"cancel leaves national identity unchanged");
            yield return PressUI(Catalog.Factions[side]);
            yield return PressUI("日本");
            yield return PressUI("确认选择");
            yield return PressUI(Catalog.Factions[draftNation[1]]);
            yield return PressUI("瑞典");
            yield return PressUI("确认选择");
            yield return PressUI("开始对局");
            if(!Session){Check(false,"duel missing");yield break;}
            Check(Game.Me.faction==6&&Game.View.players[1].faction==9&&Game.View.victory==1,"selected duel");
            RetireSave();Port();
            yield return PressUI("遭遇战设置");
            yield return PressUI("地图预览");
            yield return PressUI(MapData.Names[5]);
            for(int i=0;i<4;i++)yield return PressUI(Modes[i]);
            yield return PressUI("部署与结盟");
            if(ScreenPage!=Page.Council||SeatCount!=8){Check(false,"eight seat council");yield break;}
            Check(draftTeam.Distinct().Count()==8,"free for all");
            for(int i=1;i<8;i++)yield return PressUI("结盟"+i);
            Check(draftTeam.All(t=>t==draftTeam[0])&&DraftGame().Validate()!=""&&
                !ui.Base.GetComponentsInChildren<Button>().Any(b=>b.interactable&&b.name=="Btn·开始对局"),"cannot start without opposition");
            PlaySetup();
            Check(!Session&&ScreenPage==Page.Council,"reject friendly-only launch");
            yield return Picture("04-no-enemy",.12f);
            yield return PressUI("恢复预设");
            yield return PressUI("结盟3");
            yield return PressUI("结盟4");
            yield return PressUI("结盟4");
            yield return PressUI("盟号6");
            yield return PressUI("难度3");
            Check(draftTeam[3]==draftTeam[0]&&draftTeam[4]!=draftTeam[0]&&draftTeam[6]==draftTeam[7]&&
                draftAI[3]!=level,"join leave and edit computer");
            yield return PressUI(Catalog.Factions[side]);
            yield return PressUI("巴西");
            yield return PressUI("确认选择");
            var assigned=DraftGame().seats;
            Check(assigned[0].faction==10&&assigned[4].faction==10&&assigned[4].team!=assigned[0].team,
                "same country in opposition");
            yield return Picture("05-council",.13f);
            yield return PressUI("开始对局");
            if(!Session){Check(false,"multiteam launch missing");yield break;}
            Game.Paused=true;
            bool SameSeats(Snapshot view)=>view.players.Length==assigned.Length&&assigned.Select((s,i)=>
                view.players[i].team==s.team&&view.players[i].faction==s.faction&&view.players[i].ai==s.ai).All(x=>x);
            Check(SameSeats(Game.View),"deployed lineup");
            Check(Game.View.Renderable().Any(e=>e.kind==Kind.Core&&e.owner==3)&&
                !Game.View.Renderable().Any(e=>e.kind==Kind.Core&&e.owner==4),"shared sight follows alliance only");
            int hash=Game.Simulation.StateHash();
            bool called=false;
            PickCountry(0,"locked",_=>called=true);
            LaunchCouncil(true);
            draftNation[0]=0;draftTeam[3]=6;
            Check(!called&&ScreenPage==Page.Board&&previewCountry==null&&SameSeats(Game.View)&&
                Game.Simulation.StateHash()==hash,"live seats immutable under draft edits");
            yield return Picture("06-locked",.08f);
            Check(StoreLocal(true),"save locked lineup");
            var restored=new Battle(WatchFiles.Load(activeSave));
            Check(SameSeats(restored.View)&&restored.Simulation.StateHash()==hash,"restore exact lineup and hash");
            Restart();
            Check(SameSeats(Game.View),"restart preserves lineup");
            RetireSave();Port();
            yield return null;
            yield return DistrictChecks();
            yield return CheckFlightDeck();
        }
    }
}
#endif
