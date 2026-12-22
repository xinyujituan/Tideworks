using System;
using UnityEngine;
using TMPro;
using Tide.Sim;
using static Tide.Client.Palette;
using Image=UnityEngine.UI.Image;
namespace Tide.Client
{
    public sealed partial class TideGame
    {
        TextMeshProUGUI income,energy,army,clock,forecast,orderText,focusText,helpText,panelTitle,benchStats;
        RectTransform actions,box;
        Image hp;
        int hudTick,queueHash;
        bool construction,compact;
        int touchLesson;
        TextMeshProUGUI lessonButton;
        float nextHud;
        float DeckX=>Options.mirror?18:W-18-344*DeckScale;
        float MapX=>Options.mirror?W-232:18;
        float InfoX=>ui.Split?(Options.mirror?ui.GapEnd+12:246):Options.mirror?380:252;
        float InfoW=>ui.Split?(Options.mirror?W-246-ui.GapEnd-12:ui.GapStart-258):W-632;
        bool PinnedBuild=>Desktop&&Options.pinConstruction&&Game?.View?.story.NoBuild!=true;
        void PinBuild(bool pinned)
        {
            Options.pinConstruction=pinned;
            Options.Save();
            SelectCategory(0);
            construction=pinned;
        }
        void ResetHud()
        {
            hudTick=-2;queueHash=0;dirty=true;construction=false;compact=false;nextHud=0;
            category=0;previousPrimary=-1;refundCard=batchFive=false;
        }
        void ToggleBuild()
        {
            if(Game.Spectating)return;
            if(Game.View.story.NoBuild){Note("小队行动，无法建造");return;}
            Command.Cancel();
            if(PinnedBuild){compact=construction&&!compact;construction=true;category=0;dirty=true;return;}
            if(category!=0){category=0;compact=false;construction=true;dirty=true;return;}
            if(Command.Selected.Count==0||Command.Focus.owner!=Game.Self)
            {
                compact=!compact;construction=!compact;
            }
            else {construction=!construction||compact;compact=false;}
            dirty=true;
        }
        void ShowBox(Rect? rect)
        {
            if(!box)return;
            box.gameObject.SetActive(rect.HasValue);
            if(!rect.HasValue)return;
            var r=rect.Value;
            BridgeUI.Layout(box,r.x,r.y,r.width,r.height);
        }
        TextMeshProUGUI watchRoster;
        int watchRemaining;
        bool TeamWatchHeader(float x,float y,float w,float h)
        {
            watchRoster=null;
            if(!Game.WatchingTeam&&!LiveStorySquad)return false;
            income=energy=army=null;
            watchRemaining=-1;
            ui.Icon(Mark.Group,x,y+(h-22)*.5f,22,Mint);
            watchRoster=ui.Label("",x+32,y,w-32,h,Desktop?17:19,Mint,TextAlignmentOptions.MidlineLeft,true,"TeamRoster");
            return true;
        }
        bool LiveStorySquad=>LiveStory&&Game.View.story.NoBuild;
        void RefreshWatchRoster(Snapshot snap)
        {
            if(LiveStorySquad)
            {
                if(watchRemaining==Game.Me.units)return;
                watchRemaining=Game.Me.units;
                watchRoster.text=$"限兵行动    /    小队 {watchRemaining}    /    无建造";
                return;
            }
            int team=Game.Me.team,remaining=0;
            for(int i=0;i<snap.players.Length;i++)
                if(i!=Game.Self&&snap.players[i].team==team&&!snap.players[i].eliminated)remaining++;
            if(remaining==watchRemaining)return;
            watchRemaining=remaining;
            watchRoster.text=remaining==0?$"第 {team+1} 队   ·   本队已出局":$"第 {team+1} 队   ·   {remaining} 位队友仍在场";
        }
        void Hud()
        {
            if(Desktop){Helm();return;}
            dirty=true;
            ui.Panel(18,16,443,55);
            if(!TeamWatchHeader(34,18,409,49))
            {
                HaulShortcut(19,17,146,53);
                ui.Badge(Mark.Quartz,28,29,29,Amber);
                income=ui.Label("",63,18,81,49,22,Amber,TextAlignmentOptions.MidlineLeft,true,"TideCrystals");
                ui.Fill(167,29,1,28,Steel);ui.Badge(Mark.Energy,181,31,24,Mint);
                energy=ui.Label("",214,18,109,49,19,Text,TextAlignmentOptions.MidlineLeft,true,"Grid");
                ui.Fill(319,29,1,28,Steel);ui.Badge(Mark.Units,334,30,25,Muted);
                army=ui.Label("",369,18,88,49,18,Text,TextAlignmentOptions.MidlineLeft,true,"Units");
            }
            ui.Panel(W-354,16,216,55);
            ui.Badge(Mark.Clock,W-339,32,22,Muted);
            clock=ui.Label("",W-307,17,91,51,19,Text,TextAlignmentOptions.MidlineLeft,true);
            forecast=ui.Mid("",W-226,18,83,49,15,Mint);
            ui.Button(Game.WatchingTeam?"队友":Game.View.story.NoBuild?"小队":"基地",W-128,16,50,55,()=>Command.Home(),Navy,Mint,null,17,true);
            ui.Button("",W-68,16,50,55,()=>Open(Page.Pause),Navy,Text,Mark.Menu);
            if(StoryBoard)MissionPanel();
            else if(tutorial)
            {
                ui.Panel(18,83,455,109,Fade(Ink,.91f));
                ui.Fill(18,83,4,109,Amber);
                touchLesson=0;
                panelTitle=ui.Label("",36,89,272,36,18,Amber,TextAlignmentOptions.MidlineLeft,true);
                var guide=ui.Button("",315,87,103,39,()=>{touchLesson=(touchLesson+1)%5;Lesson();},Steel);
                guide.name="Btn·触控指引";
                lessonButton=ui.Mid("",315,87,103,39,16,Mint,true);
                helpText=ui.Wrap("",36,132,418,60,15,Text);
                ui.Button("",427,88,37,36,()=>{tutorial=false;Open(Page.Board);},Ink,Muted,Mark.Cross);
            }
            else if(Game.Benchmark)
            {
                ui.Panel(18,81,447,124);
                benchStats=ui.Label("",32,86,423,112,16,Mint,TextAlignmentOptions.MidlineLeft);
            }
            else if(Game.View.victory==TideLine.Mode)
            {
                float width=ui.Split?408:Mathf.Min(W-838,488);
                LinePanel(ui.Split?W-426:(W+107-width)*.5f,ui.Split?82:16,width,55);
            }
            else
            {
                float x=ui.Split?W-368:464,w=ui.Split?364:W-824,top=ui.Split?85:21;
                ui.Fill(x+14,top,w-27,43,Fade(Ink,.79f));
                ui.Mid(Demonstrating?"通关示范  ·  "+Game.Map.name:Game.Player!=null?"回放  ·  "+Game.Map.name:Objective,x+16,top,w-32,43,17,Text);
            }
            ui.Panel(MapX,H-234,214,216,Fade(Ink,.97f));
            input.Minimap=new Rect(MapX+7,H-227,200,200);
            ui.Picture(chart.Image,input.Minimap.x,input.Minimap.y,200,200);
            ui.Fill(MapX+7,H-27,200,2,Mint);
            radarHeading=ui.Button(Game.Map.name,MapX,H-278,214,41,()=>Command.Home(),Navy,Text,Mark.Map,16)
                .GetComponentInChildren<TextMeshProUGUI>();
            RadarPanel();
            float start=InfoX;
            BuildGroupBar();
            ui.Panel(start,H-168,InfoW,93,Fade(Ink,.89f),true,"战况");
            focusText=ui.Label("",start+16,H-163,InfoW-32,39,19,Text,TextAlignmentOptions.MidlineLeft,true,"Selection");
            orderText=ui.Label("",start+16,H-122,InfoW-32,36,15,Muted);
            hp=ui.Fill(start,H-78,0,3,Mint);
            if(!Game.Spectating)
            {
                float w=(InfoW-15)*.25f;
                ui.Button("全军",start,H-223,w,47,()=>Command.Troops(false),Navy,Text,Mark.Units,16);
                ui.Button("闲置",start+w+5,H-223,w,47,()=>Command.Troops(true),Navy,Text,Mark.Clock,16);
                ui.Button("框选",start+(w+5)*2,H-223,w,47,()=>{Command.Box=!Command.Box;dirty=true;},Navy,Text,Mark.Group,16);
                ui.Button("标记",start+(w+5)*3,H-223,w,47,()=>Command.SetMode(Op.Ping),Navy,Text,Mark.Outpost,16);
            }
            SelectionRectangle();
            RefreshHud();
        }
        void RefreshHud()
        {
            if(Desktop)HoverCard();
            if(Game.Player!=null)RefreshBar();
            var snap=Game.View;
            chart.Update(snap,Game.Self,Rig,Options.accessible);
            RefreshRadar(snap);
            if(StoryBoard)RefreshMission(snap);
            var b=Command.Focus;
            int hash=17;
            unchecked
            {
                hash=hash*31+(b.progress==1000?1:0);
                hash=hash*31+(b.repairing?1:0);
                hash=hash*31+Game.Me.tech;
                hash=hash*31+(Game.Me.Powered?1:0);
                hash=hash*31+(int)Command.SpecialSelection;
                if(DefenceReach.Shows(Command.Blueprint))hash=hash*31+
                    (Game.Me.power+CurrentDef(Command.Blueprint).power>=Game.Me.used?1:0);
                hash=hash*31+b.manifest;
                hash=hash*31+b.owner;
                hash=hash*31+(int)b.module;
                hash=hash*31+(int)b.kind;
            }
            if(hash!=queueHash){dirty=true;queueHash=hash;}
            bool rebuild=dirty;
            if(rebuild){Actions();dirty=false;}
            TrackFacilityActions(b);
            bool refresh=rebuild||hudTick!=snap.tick&&Time.unscaledTime>=nextHud;
            if(refresh)
            {
                RefreshGroups(snap);
                hudTick=snap.tick;nextHud=Time.unscaledTime+.09f;
            }
            UpdateGroupPreview();
            if(!refresh&&Command.Blueprint==Kind.None)return;
            var me=Game.Me;
            RefreshCards(b);
            UpdateLine(snap);
            if(watchRoster)RefreshWatchRoster(snap);
            else
            {
                income.SetText("{0}",(float)me.credits);
                if(!Game.Spectating)HaulStatus(snap);
                if(me.outageUntil>snap.tick)energy.SetText("停电 {0}s",(float)((me.outageUntil-snap.tick+World.Hz-1)/World.Hz));
                else energy.SetText("{0}/{1}",(float)me.used,(float)me.power);
                energy.color=!me.Powered?Danger:Text;
                army.SetText("{0}/{1}",(float)me.units,(float)Catalog.UnitLimit);
                army.color=me.units>=Catalog.UnitLimit?Amber:Text;
            }
            clock.text=TimeLabel(snap.tick);
            forecast.text=Game.Map.id==Frontier.Id?"陆战":snap.tideTicks==0?"稳潮":(snap.tideOpen?"涨潮 ":"退潮 ")+(snap.tideTicks+19)/20+"s";
            bool rising=snap.tideOpen&&snap.tideTicks>0&&snap.tideTicks<=10*World.Hz;
            forecast.color=rising?Danger:Mint;
            if(tideNotice&&toast&&toast.gameObject.activeSelf)
            {
                if(rising)message.SetText("{0} 秒后涨潮，尽快撤出潮道",(float)((snap.tideTicks+World.Hz-1)/World.Hz));
                else{tideNotice=false;toast.gameObject.SetActive(false);}
            }
            if(economicDeadline>snap.tick)
            {
                forecast.color=Danger;
                forecast.text="平局 "+((economicDeadline-snap.tick+World.Hz-1)/World.Hz)+"s";
            }
            if(tutorial)Lesson();
            if(Game.Benchmark)
            {
                int live=Game.Simulation.LivingUnits,houses=Game.Simulation.LivingBuildings;
                benchStats.text=(Game.Reveal?"全显基准":"迷雾基准")+"    /    "+BenchNames[Game.Scenario]+"\n存活 "+live+"    建筑 "+houses+"    绘制 "+Fleet.VisibleUnits+" + "+Fleet.VisibleBuildings+
                    "\n模拟 "+Game.LastStepMs.ToString("0.00")+" ms    帧 "+(Time.smoothDeltaTime*1000).ToString("0.0")+" ms";
            }
            float fraction=0;
            string caption,hint;
            if(Command.Blueprint!=Kind.None)
            {
                var d=CurrentDef(Command.Blueprint);
                caption="建造  /  "+d.name+"    "+d.cost+" 潮晶";
                hint=Command.Problem==""?(WantsTouch||input.TouchUsed?"同格点两次建造，或拖动后点确认":"左键放置，右键取消"):Command.Problem;
                orderText.color=Command.Problem==""?Mint:Danger;
                if(Command.NarrowLane)
                {
                    hint=Command.CutsLane?"将截断车道    ·    移位或确认封路":"车道过窄    ·    单行至少 2 格";
                    orderText.color=Amber;
                }
                else if(Command.MineGap<4)
                {
                    hint=Command.MineGap==2?"矿路 2 格    ·    留 4 格能会车":"矿路 3 格    ·    留 4 格能会车";
                    orderText.color=Amber;
                }
            }
            else
            {
                orderText.color=Muted;
                if(b.id==0)
                {
                    caption=Game.Spectating?"观战   /   "+Game.Map.name:CountryName(me.faction,snap.UsesNations)+"     ·     "+Game.Map.name;
                    hint=Game.Player!=null?(Desktop?"空格 暂停    PgUp / PgDn 跳转    Tab 视野":"拖动时间轴定位，轻点视野切换观察席位"):
                        Game.WatchingTeam?"仅本队视野，可拖动镜头":
                        Game.Spectating?"拖动镜头或点击小地图，自由观察战局":
                        !Desktop?"单指拖框选兵，双指拖动或缩放":Options.leftOrders?"左键选择与下令    ·    右键取消":"左键拖框    ·    右键下令    ·    Ctrl 强攻    ·    Alt 强移";
                }
                else
                {
                    var d=Catalog.Get(b.kind,b.owner<0?0:snap.players[b.owner].faction,snap);
                    caption=Command.Selected.Count>1?"已选 "+Command.Selected.Count+" 个单位    /    "+d.name:d.name;
                    if(snap.UsesVeterancy&&Command.Selected.Count<=1&&b.owner>=0&&!d.building&&b.kind!=Kind.Harvester)
                    {
                        if(b.stars>0)caption+="  "+b.stars+"星";
                        if(b.owner==Game.Self)
                            caption+=b.stars==3?"  +30%":"  经验 "+b.experience+"/"+Veterancy.Threshold(b.stars+1);
                    }
                    if(b.owner>=0&&b.owner!=Game.Self)caption+="    "+snap.players[b.owner].name;
                    hint=b.blocked&&b.kind!=Kind.Ore?(me.units>=Catalog.UnitLimit?"人口已满，空出名额后继续生产":"生产出口堵塞，请移开单位"):b.progress<1000?"施工中  "+b.progress/10+"%":
                        b.queue!=null&&b.queue.Length>0?"生产中   "+Catalog.Get(b.queue[0],b.owner<0?0:snap.players[b.owner].faction,snap).name+"   "+b.train/10+"%    /    "+b.queue.Length+" 项":
                        b.kind==Kind.Harvester?"已装载 "+b.cargo+" 潮晶    ·    "+(Desktop&&!Options.leftOrders?"右键":"点选")+"晶床换矿":d.description;
                    if(b.kind==Kind.House&&b.owner<0)hint="空楼可驻扎四名步兵，进驻后自动据守";
                    if(b.id>0&&b.owner==Game.Self&&CombinedArms.Capacity(b.kind)>0&&Command.Selected.Count==1)
                        hint=PassengerHint(b);
                    fraction=d.building&&b.progress<1000?b.progress*.001f:d.building&&b.train>0?b.train*.001f:0;
                    if(snap.UsesAirOps)
                    {
                        bool own=b.owner==Game.Self;
                        if(b.kind==Kind.Ore)
                        {
                            if(snap.UsesManeuvers)
                            {
                                bool shown=snap.fog[Mathf.RoundToInt(b.z)*Game.Map.width+Mathf.RoundToInt(b.x)]==2;
                                caption="潮晶矿场    ·    "+(!shown?"上次侦察":b.blocked?"已采尽":b.hp>0?"开采区":"回补中");
                                hint=!shown?"上次存量 "+b.hp+"    ·    进入视野更新库存":
                                    b.blocked?"已采尽，侦察新矿点后矿车会自动转场":
                                    b.train>0?$"约 {SecondsLeft(b.train)} 秒回补 {World.NextSeam(b.cargo)}    ·    剩 {b.cargo} 轮":
                                    "存量 "+b.hp+(b.cargo>0?$"    ·    还可回补 {b.cargo} 轮":"    ·    最后一批");
                                if(shown&&!b.blocked&&!Game.Spectating)
                                {
                                    int trucks=Servicing(snap,b.id);
                                    if(trucks>0)caption+="    ·    矿车 "+trucks;
                                    if(trucks>8){hint="矿区拥堵，建议分车到其他矿点    ·    存量 "+b.hp;orderText.color=Amber;}
                                }
                                if(b.hp<=0)orderText.color=Amber;
                            }
                            else if(b.hp<=0)
                            {
                                caption="潮晶矿场    ·    回补中";
                                hint=b.train>0?"约 "+SecondsLeft(b.train)+" 秒后产出 720 潮晶    ·    矿车可原地等候":"视野外    ·    派侦察兵查看库存";
                                orderText.color=Amber;
                            }
                            else hint="存量 "+b.hp+"    ·    采空后约 12 至 20 秒回补";
                        }
                        else if(snap.UsesRefinerySlots&&own&&b.kind==Kind.Harvester&&b.train>0)
                        {
                            if(b.train>1)
                            {
                                hint=(b.train<200?"对准料斗":"卸矿 "+b.train/10+"%")+"    ·    "+b.cargo+" 潮晶待入账";
                                orderText.color=Mint;
                            }
                            else if(!HasRefinery(snap))
                            {
                                hint="等待精炼厂    ·    保留 "+b.cargo+" 潮晶";
                                orderText.color=Amber;
                            }
                            else if(b.dx==b.x&&b.dz==b.z)
                            {
                                hint="等待车位    ·    请保持卸矿通道畅通";
                                orderText.color=Amber;
                            }
                            else hint="返厂卸矿    ·    已装载 "+b.cargo+" 潮晶";
                        }
                        else if(snap.UsesManeuvers&&own&&b.kind==Kind.Harvester&&b.target>0)
                        {
                            int trucks=Servicing(snap,b.target);
                            var site=snap.Find(b.target);
                            if(b.order==Op.Harvest && b.cargo==0 && site.blocked)
                            {hint="本矿已采尽    ·    侦察新矿点后自动转场";orderText.color=Amber;}
                            else if(b.order==Op.Harvest && b.cargo==0 && site.kind==Kind.Ore && site.hp==0 &&
                                site.train>0 && snap.fog[Rules.Snap(site.z)*Game.Map.width+Rules.Snap(site.x)]==2)
                            {
                                hint=$"等矿  ·  约 {SecondsLeft(site.train)} 秒回补 {World.NextSeam(site.cargo)}  ·  可换矿";
                                orderText.color=Amber;
                            }
                            else if(trucks>8){hint="本矿已派 "+trucks+" 辆车    ·    建议点选其他矿场分流";orderText.color=Amber;}
                        }
                        else if(b.kind==Kind.Hangar&&own&&b.progress>=1000)
                        {
                            caption=d.name+"    机位 "+AirOps.Assigned(snap,b.id)+" / 2";
                            if(!b.blocked && (b.queue==null||b.queue.Length==0))hint="点机位选飞机    ·    轰炸机占两个，直升机不占位";
                        }
                        else if(AirOps.FixedWing(b.kind))
                        {
                            string status=FlightName(b.flight);
                            if(!own)hint=status+"    ·    "+d.name;
                            else
                            {
                                string extra=b.flight switch {
                                    FlightStage.Ready=>"点目标出击",
                                    FlightStage.Rearming=>(!me.Powered?"缺电  ":"")+SecondsLeft(b.train*(!me.Powered?3:1))+" 秒",
                                    FlightStage.Diverting=>"尽快建造可用机场",
                                    FlightStage.Returning or FlightStage.Landing=>"返场补给",
                                    _=>b.order==Op.Patrol?"巡逻中":"弹尽返航"};
                                if(snap.UsesManeuvers&&b.hp<b.maxHp&&(b.flight==FlightStage.Ready||b.flight==FlightStage.Rearming))
                                {
                                    string service=!me.Powered?"停修":snap.tick-b.lastHit<2*World.Hz?"遇袭停修":"地勤检修";
                                    extra=b.flight==FlightStage.Ready?service+"  可出击":extra+"  "+service;
                                }
                                hint=status+"    ·    弹药 "+b.cargo+"/"+AirOps.Rounds(b.kind)+"    ·    "+extra;
                            }
                        }
                        else if(b.kind==Kind.Jetpack&&own)
                            hint=snap.UsesFrontline?"移动中持续射击，避开防空火力":
                                (b.train>0?"换弹 "+SecondsLeft(b.train)+" 秒":"弹匣 "+b.cargo+"/8")+"    ·    移动射击，避开防空火力";
                        else if(b.kind==Kind.Rotor)hint="可悬停对地射击    ·    不占固定翼机位";
                        else if(snap.UsesManeuvers&&DefenceReach.Shows(b.kind)&&own&&b.progress>=1000)
                        {
                            var coverage=new DefenceReach(d,me,false,snap.UsesTowerRange,snap.UsesOperations);
                            hint=coverage.Readout(b.kind,false);
                            if(!coverage.powered)orderText.color=Amber;
                        }
                        else if(b.kind==Kind.Flak&&own&&!me.Powered)hint="缺电停火    ·    尽快恢复供电";
                    }
                }
                if(!Desktop&&Command.CanSetRally&&!b.blocked&&(b.queue==null||b.queue.Length==0))
                    hint="轻点空地设置集结点，双指轻点取消选择";
                if(b.id>0&&b.owner==Game.Self&&Command.Selected.Count<=1&&snap.UsesFieldDamage)
                {
                    if(FieldDamage.Disabled(b))
                    {
                        hint="武器已脱落，靠近有工程兵的多用途战车维修";
                        orderText.color=Amber;
                    }
                    else if(FieldDamage.Limping(b))
                    {
                        hint="重伤，移动变慢。靠近医疗兵接受治疗";
                        orderText.color=Amber;
                    }
                    else if(b.kind==Kind.Spy)
                        hint=b.order==Op.Infiltrate?"正在潜入    ·    避开侦察兵和通电雷达":"点敌方发电站、精炼厂或雷达站潜入";
                    else if(b.kind==Kind.Sniper)
                        hint="远射地面步兵    ·    不能攻击装甲与建筑";
                    else if(b.kind==Kind.Drone)
                        hint=b.order==Op.Attack?"突击中    ·    可点停止取消":"指定地面敌军突击    ·    一次性";
                    else if(b.kind==Kind.Core&&snap.UsesOperations&&!me.Powered)
                        hint="基地武器停火    ·    等待供电恢复";
                    else if(b.kind==Kind.Medic||b.module==Kind.Medic)
                        hint="自动救治附近的友军步兵";
                    else if(b.module==Kind.Engineer)
                        hint="自动维修附近友军载具和受损武器";
                }
                if(b.waitingFunds&&b.queue!=null&&b.queue.Length>0)
                {
                    var job=Catalog.Get(b.queue[0],snap.players[b.owner].faction,snap);
                    hint=job.name+"等待资金，凑够 "+job.cost+" 潮晶后自动开工";
                    orderText.color=Amber;
                }
                else if(snap.UsesVeterancy&&b.id>0&&b.progress<1000&&snap.tick-b.lastHit<2*World.Hz)
                {
                    hint="受袭停工  "+b.progress/10+"%    ·    停火 2 秒后复工";
                    orderText.color=Amber;
                }
                else if(b.owner==Game.Self&&b.stars==3&&Command.Selected.Count<=1&&
                    (b.hp<b.maxHp||b.weaponDamage>0)&&!AirOps.FixedWing(b.kind))
                {
                    int delay=Veterancy.RecoveryDelay-(snap.tick-b.lastHit);
                    hint=delay>0?(FieldDamage.Disabled(b)?"武器脱落    ·    ":"")+"自愈倒计时 "+SecondsLeft(delay)+" 秒，受伤重置":
                        FieldDamage.Disabled(b)?"自动修复车体和武器中":"自动恢复中    ·    每秒约 2%";
                }
                if(Command.HasMode)
                {
                    hint=(Command.Box?"拖动框选    ":Command.Mode!=Op.None?TargetHint(Command.Mode)+"    ":"")+
                        (Command.Multi?"追加选中    ":"")+(Command.Remove?"剔除选中    ":"")+(Command.Chain?"连续下令    ":"")+(Desktop?"Esc 取消":"");
                    orderText.color=Amber;
                }
            }
            focusText.text=caption;orderText.text=hint;
            hp.rectTransform.sizeDelta=new Vector2((Desktop?StatusW-16:InfoW)*fraction,3);
            if(Desktop)Cockpit(b);
        }
        int Servicing(Snapshot view,int site)
        {
            int count=0;
            foreach(var e in view.Renderable())
                if(e.owner==Game.Self&&e.kind==Kind.Harvester&&e.order==Op.Harvest&&e.target==site)count++;
            return count;
        }
        static int SecondsLeft(int ticks)=>(ticks+World.Hz-1)/World.Hz;
        static string OpName(Op op)=>op switch
        {
            Op.Infiltrate=>"潜入",Op.Attack=>"攻击",Op.Harvest=>"指定矿床",Op.Board=>"登车或驻楼",Op.AttackMove=>"进攻移动",Op.Patrol=>"巡逻",Op.Follow=>"跟随",Op.Ping=>"队友标记",Op.Rally=>"集结点",Op.Move=>"强行移动",Op.ForceFire=>"强制对地开火",Op.Scatter=>"分散",_=>"下令"
        };
        void Lesson()
        {
            var p=Game.Me;
            bool gen=false,barracks=!Game.View.UsesBarracks,yard=false;
            foreach(var e in Game.View.Renderable())
            {
                if(e.owner!=Game.Self||e.progress<1000)continue;
                if(e.kind==Kind.Turbine)gen=true;
                if(e.kind==Kind.Barracks)barracks=true;
                if(e.kind==Kind.Yard)yard=true;
            }
            if(lesson<1&&p.gathered>0)lesson=1;
            if(lesson==1&&gen)lesson=2;
            if(lesson==2&&yard)lesson=3;
            if(lesson==3&&p.produced>0)lesson=4;
            string title,instruction;
            bool tactile=WantsTouch||input.TouchUsed;
            switch(lesson)
            {
                case 0:title="第一车矿石";instruction=Game.View.UsesRefinerySlots?
                    "矿车要回到精炼厂，停进标线内，把矿石倒入漏斗。卸完后，左上角的资金才会增加。":
                    "采矿车已经出发。观察左上角的资金，卸货后就能扩建基地。";break;
                case 1:title="接通电力";instruction=tactile?"点建造，选发电站。在指挥中心右侧空地轻点，预览变绿后再点同一处。也可拖动后点确认建造。":"点建造，选发电站。移到指挥中心右侧空地，变绿后左键放置。";break;
                case 2:
                    if(!barracks){title="建造兵营";instruction="在指挥中心后方找一块 3 × 3 的空地建兵营。完工后可以训练步兵和建战车工厂。";}
                    else {title="建造战车工厂";instruction=tactile?"留出 5 × 5 空地造战车工厂。点兵营后点空地设置集结点。生产卡右侧可撤销一项。":"在指挥中心前方的 5 × 5 空地建战车工厂。施工时可以先训练步兵。";}
                    break;
                case 3:title="步坦协同";instruction=tactile?"训练步兵和战车。双指轻点空地取消选择，单指拖框选兵。点空队号保存，长按已编队号解散。":Game.View.UsesBarracks?
                    "点兵营训练装甲步兵，再点战车工厂生产反装甲车。两座建筑可以同时生产。":
                    "点战车工厂训练装甲步兵。选择集结点，新部队就会在那里集合。";break;
                case 4:title="向东北推进";instruction=tactile||Options.leftOrders?"集结约 10 名士兵和战车，点全军和进攻，再点小地图东北角陆地。":"集结约 10 名士兵和战车，点全军和进攻，右键小地图东北角陆地。";break;
                default:title="清除敌军";instruction=Game.View.victory==0?"补充部队，摧毁敌方指挥中心。":"持续生产部队，先摧毁防御塔和生产设施，再搜索并清除敌方剩余建筑。";break;
            }
            panelTitle.text="引航  0"+(lesson+1)+" / 06     "+title;helpText.text=instruction;
            if(Desktop)return;
            lessonButton.text=touchLesson==0?"触控指引":touchLesson==4?"返回引航":"下一条";
            if(touchLesson==0)return;
            (string topic,string tip)=touchLesson switch
            {
                1=>("选兵和视角","双指轻点战场取消选择，空选时单指拖框选兵。选中后单指可拖地图。双指拖动移镜头，捏合缩放。"),
                2=>("快捷编队","选兵后点空槽保存。图标旁的 +N 表示另有 N 种兵。单点选队看明细，双击定位，长按有兵的队号清空。"),
                3=>("建造和生产","同一位置点两次建造。选中兵营或工厂再点空地设集结点。点生产卡左侧加单，右侧「撤销」退一项。"),
                _=>("清障与交战",Game.View.UsesFrontline?
                    "选能对地攻击的部队，点「强攻」再点山岩、树木路障或废墟。清障后可建设。飞行兵可持续射击。":
                    "选择作战部队，点「强攻」再点要压制的地面。点「停止」解除。")
            };
            panelTitle.text="触控  0"+touchLesson+" / 04     "+topic;helpText.text=tip;
        }
    }
}
