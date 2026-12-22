#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using Tide.Sim;
namespace Tide.Client
{
    public sealed partial class TideGame
    {
        IEnumerator PlayColumn()
        {
            yield return PressUI("雪镇突击");
            yield return PressUI("开始对局");
            yield return new WaitUntil(()=>!stagingHarbor);
            bool loaded=Game!=null&&Game.Column&&Game.Map.id==SnowTown.Id&&!Game.Harbor&&!Game.Network;
            Check(loaded,"snowtown paid opening selected");
            if(!loaded)yield break;
            Check(Game.View.players[1].ai==2&&Game.Me.ai==0&&Game.Me.spent>=2900&&Game.Me.tech==1&&Game.View.victory==1,
                "human control and paid research vs live AI");
            var teams=Command.Groups;
            Check(teams[0].Count>=13&&teams[1].Count>=2&&teams[2].Count>=2&&teams[3].Count>=1&&
                teams[1].Concat(teams[2]).Concat(teams[3]).Distinct().OrderBy(x=>x).SequenceEqual(teams[0].OrderBy(x=>x)),
                "armour, infantry and support groups cover army");
            int first=Game.View.tick;
            yield return Picture("09-winter-start",.152f);
            Command.Group(1,false);
            Check(Command.Selected.Count>0&&Command.Selected.All(id=>Game.View.Find(id).kind==Kind.Bastion||
                Game.View.Find(id).kind==Kind.Surge),"tanks group");
            Command.Order(Op.AttackMove,new Vector2(35,35));
            Check(Game.Commands==1&&Game.Me.lastSeq==1,"first tank order acknowledged");
            yield return new WaitUntil(()=>Game.View.tick>=first+67);
            yield return Picture("10-winter-contact",.126f);
            Check(Game.View.Renderable().Any(e=>e.owner==1&&HarborOpening.CombatUnit(e)),"visible enemy contact");
            Check(StoreLocal(true),"saved during exchange of fire");
            var slot=WatchFiles.Load(activeSave);
            var resumed=new Battle(slot);
            Check(resumed.Column&&!resumed.Harbor&&resumed.Simulation.StateHash()==Game.Simulation.StateHash()&&
                resumed.Me.lastSeq==1&&resumed.View.players[1].ai==2,"snow checkpoint with command handover");
            yield return new WaitUntil(()=>Game.View.tick>=first+151);
            Check(Game.Me.kills+Game.Me.losses>0,"active battle");
            Command.Submit(new Cmd{op=Op.Surrender});
            yield return null;
            var replay=new ReplayPlayer(Game.Simulation.Replay());
            while(replay.Step()){}
            Check(replay.Verified&&replay.World.Winner==1,"snow replay hash and result");
            yield return PressUI("再来一局");
            yield return new WaitUntil(()=>!stagingHarbor);
            Check(Game!=null&&Game.Column&&Game.Commands==0&&Game.Me.lastSeq==0&&Math.Abs(Game.View.tick-first)<24,
                "restart winter column");
            RetireSave();Port();
        }
        IEnumerator Journey()
        {
            yield return Picture("00-home",.12f);
            yield return PressUI("剧情战役");
            yield return PressUI("基础操作练习");
            var first=Game;
            Game.Speed=4;
            yield return new WaitUntil(()=>lesson==1);
            Check(Game.Me.gathered>0,"step 1 delivery");
            yield return PlaceFromPanel(Kind.Turbine,16,10,false);
            yield return new WaitUntil(()=>lesson>=2||Game.View.tick>520);
            Check(lesson==2,"step 2 power");
            yield return PlaceFromPanel(Kind.Barracks,11,16,true);
            yield return WaitBuilt(Kind.Barracks);
            yield return PlaceFromPanel(Kind.Yard,11,6,true);
            yield return new WaitUntil(()=>lesson>=3||Game.View.tick>1000);
            Check(lesson==3,"step 3 factory");
            var factory=Owned(Kind.Yard);
            if(factory.id==0)yield break;
            yield return LayoutReady();
            TapAt(FocusPoint(factory.x,factory.z,1.16f),false);
            Check(Command.Primary==factory.id,"factory picked");
            for(int i=0;i<3;i++)yield return PressUI("进队",Kind.Lancer);
            yield return LayoutReady();
            TapAt(FocusPoint(18,12),false,true);
            var barracks=Owned(Kind.Barracks);
            yield return LayoutReady();
            TapAt(FocusPoint(barracks.x,barracks.z,.79f),false);
            Check(Command.Primary==barracks.id,"barracks picked");
            for(int i=0;i<5;i++)yield return PressUI("进队",Kind.Guard);
            yield return LayoutReady();
            TapAt(FocusPoint(18,12),false,true);
            yield return Picture("01-yard",.11f);
            yield return new WaitUntil(()=>Game.Me.produced>=6||Game.View.tick>2360);
            Check(lesson==4&&Game.Me.produced>=6,"step 4 troops ready");
            yield return PressUI("全军");
            yield return PressUI("进攻");
            yield return LayoutReady();
            TapAt(MiniPixel(53,53),false,true);
            Check(lesson==5&&Command.Selected.Count>=10,"steps 5 and 6 reached");
            var nextPush=Game.View.tick+15*World.Hz;
            var nextQueue=Game.View.tick;
            bool photographed=false;
            while(!Game.Over&&Game.View.tick<16500)
            {
                int step=Game.View.tick;
                var objective=Game.View.Renderable().FirstOrDefault(e=>e.kind==Kind.Core&&e.owner==1);
                if(objective.id==0)objective=Game.View.Renderable().FirstOrDefault(e=>e.owner==1&&Catalog.Get(e.kind).building);
                if(step>=nextQueue)
                {
                    foreach(var kind in new[]{Kind.Yard,Kind.Barracks})
                    {
                        var plant=Owned(kind);
                        if(plant.id<=0)continue;
                        Command.Select(plant.id);
                        for(int i=0;i<2;i++)
                            if(!Command.Facility(Op.Train,kind==Kind.Yard?Kind.Lancer:Kind.Guard))break;
                    }
                    nextQueue=step+12*World.Hz;
                }
                if(step>=nextPush)
                {
                    Command.Troops(false);
                    if(objective.id!=0)Command.Order(Op.Attack,new Vector2(objective.x,objective.z),objective.id);
                    else Command.Order(Op.AttackMove,new Vector2(53,53));
                    nextPush=step+15*World.Hz;
                }
                if(!photographed&&objective.id>0)
                {
                    photographed=true;
                    Rig.Seek(new Vector2(50,50),true);
                    yield return Picture("02-breakthrough",.04f);
                }
                yield return null;
            }
            yield return null;
            Check(photographed&&Game.Over&&ScreenPage==Page.Result&&Game.View.winner==0&&Game.Me.kills>0,
                "first victory by eliminating hostile buildings");
            if(!Game.Over)yield break;
            File.WriteAllText(Path.Combine(report,"teaching-win.json"),JsonUtility.ToJson(Game.Simulation.Replay()));
            yield return Picture("03-victory",.08f);
            var playback=new ReplayPlayer(Game.Simulation.Replay());
            while(playback.Step()){}
            Check(playback.Verified&&playback.World.Winner==0,"winning replay verified");
            yield return PressUI("再来一局");
            Check(Game!=first&&Game.Commands==0&&Game.Options.tutorial&&lesson==0,"guided restart");
            Game.Speed=12;
            yield return new WaitUntil(()=>Game.Over||Game.View.tick>12500);
            yield return null;
            Check(Game.Over&&Game.View.winner==1&&ScreenPage==Page.Result,"unattended defeat");
            yield return Picture("04-defeat",.05f);
            if(!Game.Over)yield break;
            yield return CheckPlayback();
            yield return PressUI("返回主菜单");
            yield return PressUI("遭遇战设置");
            Check(ScreenPage==Page.Skirmish,"setup returns");
            for(int i=0;i<MapData.Names.Length;i++)
            {
                yield return PressUI("选择地图");
                yield return PressUI(MapData.Names[i]);
                Check(mapIndex==i&&!picker,"selected map "+i);
                mode=MapData.Capacities[i]/2-1;
                side=i%2;
                level=i%3+1;style=i%4;
                if(i==5)mode=4;
                Open(Page.Skirmish);
                yield return Picture("05-setup-"+i,.05f);
                yield return PressUI("部署与结盟");
                Check(ScreenPage==Page.Council&&DraftGame().Validate()=="","prematch and allies "+i);
                yield return Picture("05a-brief-"+i,.05f);
                yield return PressUI("开始对局");
                yield return new WaitUntil(()=>Game.View.tick>7);
                Check(Game.Map.id==i&&Game.View.players.Length==MapData.Capacities[i]&&Game.Me.faction==side&&
                    !Game.Network&&Game.Simulation!=null,"map and seats "+i);
                CheckHighSelection();
                yield return Picture("06-field-"+i,.05f);
                Open(Page.Pause);
                yield return PressUI("投降");
                yield return PressUI("确认");
                yield return new WaitUntil(()=>Game.Me.eliminated||Game.Over);
                Check(Game.Me.eliminated||Game.Over,"surrender on map "+i);
                // Team games can continue after this seat is eliminated.
                if(Game.Over)
                {
                    yield return null;
                    yield return PressUI("返回主菜单");
                }
                else{RetireSave();Port();}
                if(i+1<MapData.Names.Length)yield return PressUI("遭遇战设置");
            }
            yield return PlayHarbor();
            yield return PlayColumn();
            yield return PressUI("战术演练");
            yield return PressUI("自动观测");
            yield return PressUI("开始演练");
            Check(Game.Practice&&Game.Benchmark&&Game.BenchmarkCount==1000,"playable command exercise");
        }
    }
}
#endif
