using System;
using System.IO;
using Tide.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.Rendering.Universal;
using static Tide.Client.Palette;
namespace Tide.Client
{
    public enum Page { Port, Skirmish, Settings, Logbook, Board, Pause, Result, Confirm, Login, Lobby, Room, Profile, Load, FieldGuide, Saves, Resuming, Country, Council, Story }
    [DefaultExecutionOrder(60)]
    public sealed partial class TideGame:MonoBehaviour
    {
        [SerializeField] Camera mainCamera;
        [SerializeField] Canvas bridge;
        public Page ScreenPage {get;private set;}
        public Battle Game{get;private set;}
        public CommandPost Command{get;private set;}
        public FleetRenderer Fleet{get;private set;}
        public CommandCamera Rig{get;private set;}
        public ClientOptions Options{get;private set;}
        BridgeUI ui;
        BattleInput input;
        AudioDirector sound;
        SeaChart chart, preview;
        TextMeshProUGUI message;
        RectTransform toast,objectiveBar;
        bool inlineNotice;
        float expires;
        bool tideNotice;
        int lastNotice,lastGathered;
        float lastHaptic=-99;
        void Haptic(float interval=2.4f)
        {
            if(!Application.isMobilePlatform||!Options.vibrate||Time.unscaledTime-lastHaptic<interval)return;
            lastHaptic=Time.unscaledTime;
            #if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            Handheld.Vibrate();
            #endif
        }
        int economicDeadline;
        int lastTick=-1;
        float alertCooldown;
        bool dirty,settled,tutorial;
        int lesson;
        string question;
        Action confirmYes,confirmNo;
        float W=>ui.W;
        float H=>ui.H;
        bool Session=>Game!=null;
        partial void NetworkStart();
        partial void NetworkFrame();
        partial void NetworkPage();
        partial void NetworkPort(float x,float y,float size);
        partial void NetworkResult();
        partial void NetworkClose();
        partial void RunChecks();
        partial void EndChecks();
        partial void CheckStart(ref bool began);
        partial void SamplePhase(int index);
        partial void RenderProof();
#if TIDE_PUBLIC
        bool diagnosticDrain=>false;
        bool scripted=>false;
        bool checking=>false;
#endif
        public void Bind(Camera cam,Canvas shell){mainCamera=cam;bridge=shell;}
        void Start()
        {
            platformPass=Starport.Crossing.Take(Starport.Titles.Game);
#if TIDE_PUBLIC
            bool testing=false;
#else
            var flags=Starport.Titles.TestArguments();
            bool testing=platformPass?.Link?.IsCheck==true||Array.IndexOf(flags,"-tidePair")>=0||Array.IndexOf(flags,"-tideValidate")>=0||Array.IndexOf(flags,"-tidePerf")>=0||
                Array.IndexOf(flags,"-tideGestures")>=0||Array.IndexOf(flags,"-tideResumeTest")>=0||
                Array.IndexOf(flags,"-tideJourney")>=0||Array.IndexOf(flags,"-tideDevices")>=0||Array.IndexOf(flags,"-tideNations")>=0||Array.IndexOf(flags,"-tideAtlas")>=0||Array.IndexOf(flags,"-tideFrames")>=0||Array.IndexOf(flags,"-tideReel")>=0;
#endif
            InitProgress(testing);
            if(platformPass!=null&&!testing)
                progressRoot=Path.Combine(progressRoot,"Accounts",LocalKey(platformPass.Origin,platformPass.Owner,Starport.Titles.Tide,0));
            Options=testing?new ClientOptions{SessionOnly=true}:ClientOptions.Load(); Options.Apply();
            EnhancedTouchSupport.Enable();
            Application.runInBackground=true;
            sound=new AudioDirector(gameObject,Options);
            Rig=new CommandCamera(mainCamera);Fleet=new FleetRenderer(Rig){Mixer=sound};
            ui=new BridgeUI(bridge,()=>sound.Play(Cue.Tap));
            gameObject.AddComponent<TouchGuard>().ui=ui;
            Configure();
            NetworkStart();
            bool started=false;CheckStart(ref started);
            if(started)return;
            if(platformPass!=null){EnterFromPlatform();return;}
#if !UNITY_EDITOR || TIDE_PUBLIC
            // A diagnostic flag which didn't instantiate a test harness never
            // opens an interactive game without a launcher pass.
            UnityEngine.SceneManagement.SceneManager.LoadScene(Starport.Titles.Lobby);
            return;
#else
            var args=Environment.GetCommandLineArgs();
            int b=Array.IndexOf(args,"-tideBench");
            if(b>=0){StartBenchmark(b+1<args.Length&&int.TryParse(args[b+1],out int n)?Mathf.Clamp(n,250,2000):1000,0);return;}
            if(LaunchHarbor(args))return;
            if(Array.IndexOf(args,"-tidePlay")>=0){Quick();return;}
            if(FirstCampaignVisit())return;
            if(!UnityEditor.SessionState.GetBool("tide.ShowMenu",false)){Quick();return;}
            Open(Page.Port);
#endif
        }
        void Configure()
        {
            Rig.Resolution();
            ui.TextSize=Options.font;ui.DragUnits=Options.DragDistance;
            FitRenderBudget();
            ui.Measure(Options.scale,Options.avoidFold,ScreenPage==Page.Board||ScreenPage==Page.FieldGuide);
            Fleet.Low=Options.quality==0;
            Fleet.Accessible=Options.accessible;
            Fleet.ReduceFlash=Options.reduce;
            var data=mainCamera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing=Options.quality>0;
            data.antialiasing=Options.quality>0?AntialiasingMode.SubpixelMorphologicalAntiAliasing:AntialiasingMode.None;
            data.antialiasingQuality=AntialiasingQuality.High;
        }
        // With two displays, a fast flick could otherwise skip over the last
        // pixels of the fullscreen viewport. Never grab the desktop in a menu,
        // the editor, a synthetic test, or a window. Alt-Tab remains native.
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        bool confinedByGame;
#endif
        void ConfineToBattle(bool active)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if(active)
            {
                if(Cursor.lockState!=CursorLockMode.None)return;
                Cursor.lockState=CursorLockMode.Confined;
                confinedByGame=true;
            }
            else if(confinedByGame)
            {
                if(Cursor.lockState==CursorLockMode.Confined)Cursor.lockState=CursorLockMode.None;
                confinedByGame=false;
            }
#endif
        }
        void OnApplicationFocus(bool value)
        {
            if(!value){ConfineToBattle(false);input?.DisableUntilRelease();}
        }
        void OnApplicationPause(bool paused)
        {
            input?.DisableUntilRelease();
            if(paused)
            {
                if(ScreenPage==Page.Board&&Session&&!Game.Network)Open(Page.Pause);
                SaveSliders();PreserveProgress();
            }
        }
        void OnDestroy()
        {
            SaveSliders();
            ConfineToBattle(false);
            if(diagnosticDrain)Debug.Log("[TIDE-EXIT] dispose");
            RestoreRenderBudget();ReleaseGallery();ClearReview();PreserveProgress();NetworkClose(); EndChecks();
            chart?.Dispose();preview?.Dispose();Fleet?.Dispose();sound?.Dispose();ui?.Dispose();
            if(flags[Nations.Ukraine])Destroy(flags[Nations.Ukraine]);
            if(EnhancedTouchSupport.enabled)EnhancedTouchSupport.Disable();
            if(diagnosticDrain)Debug.Log("[TIDE-EXIT] disposed");
        }
        public void Quick(bool guided=false)
        {
            var setup=new MatchConfig {map=guided?0:SnowTown.Id,victory=1,seed=42,tutorial=guided,credits=guided?2200:1400,seats=new[]{
                new Seat{name="指挥官",team=0},new Seat{name="渡鸥",team=1,ai=1,faction=1,style=1}}};
            Begin(new Battle(setup),guided);
        }
        public void StartBenchmark(int count=1000,int scenario=0,bool reveal=true,bool control=false)=>Begin(new Battle(count,scenario,reveal,control));
        public void Begin(Battle match,bool guided=false)
        {
            var loading=match.Network?link?.Trace?.Activation:null;
            if(Game!=null&&!Game.Over)PreserveProgress();
            bool sameRecording=fromHub&&match.Player!=null&&Game?.Record==match.Record;
            ClearReview();fromHub=sameRecording;
            followLesson=still=match.Demonstration;trackedTick=trackedOrder=-1;
            chart?.Dispose();
            Game=match;tutorial=guided;missionFolded=false;lesson=0;settled=false;lastTick=-1;lastNotice=0;alertCooldown=0;economicDeadline=0;
            ResetHud();
            sound.Reset();
            sound.AtSea=true;
            lastGathered=match.Me.gathered;
            deliveryTick=match.View.tick;
            if((match.Harbor||match.Column||match.District)&&match.View.events!=null)
                foreach(var evt in match.View.events)lastNotice=Math.Max(lastNotice,evt.id);
            Rig.SetBoard(match.Map,match.Benchmark,match.View,match.Self);
            loading?.Mark("previous-and-lens");
            Fleet.Begin(match.Map,loading,match.Network?link?.MatchId:null);
            loading?.Mark("island-ready");
            chart=new SeaChart(match.Map);
            loading?.Mark("minimap");
            Command=new CommandPost(match,Rig,Fleet);
            input=new BattleInput(Command,ui,Options);
            input.Menu=()=>Open(Page.Pause);input.Snapshot=()=>{if(Resumable)SaveHere();};
            input.Build=ToggleBuild;input.HudToggle=ToggleHud;
            input.Production=key=>{
                if(Game.View.story.NoBuild){Note("本关只有现役小队");return;}
                Command.Cancel();previousPrimary=Command.Primary;
                SelectCategory(key);construction=key==0;
            };
            input.Sell=()=>ConfirmSale(Command.Focus);
            input.ReviewPause=PlayPause;input.ReviewJump=Relative;input.ReviewSpeed=ChangeRate;input.ReviewSeat=NextSeat;
            input.BoxChanged=ShowBox;
            Command.Feedback+=Note;
            selectedSoundId=selectedSoundCount=0;
            Command.Changed+=SelectionChanged;
            Command.GroupUsed+=PreviewGroup;
            Command.Picked+=e=>sound.Radio.Select(match,e);
            match.Sent+=OnOrder;
            Fleet.Accept(match.View,match.Self);
            loading?.Mark("orders-and-poses");
            if(match.Benchmark)
            {
                Rig.Seek(new Vector2(match.Map.width/2,match.Map.height/2),true);
                Rig.SetSize(match.Scenario==0?36:68,true);
            }
            if(loading!=null)link.Trace.Phase("battle-created");
            Open(Page.Board);
            if(loading!=null)link.Trace.Phase("hud-message");
            loading?.Mark("hud");
            if(!match.Spectating&&!match.Benchmark&&match.View.tick==0)sound.Radio.Report("Field_Start");
            if(!match.Spectating&&!match.Network&&!guided&&!match.Benchmark&&!match.Harbor&&!match.Column&&!match.District&&!LiveStory)Note(match.View.victory==TideLine.Mode?"地面部队驻守 6 秒占领    ·    点击分数定位泵站":"采矿车已出发    ·    先建发电站，再建兵营");
            TrackBattle();
        }
        int orderFrame=-1,ordersThisFrame;
        Kind lastJob;
        void OnOrder(Cmd c)
        {
            previewGroup=-1;
            sound.Radio.Order(Game,c);
            bool repeated=c.op==Op.Train&&orderFrame==Time.frameCount&&lastJob==c.kind;
            if(c.op==Op.Train)
            {
                orderFrame=Time.frameCount;lastJob=c.kind;
                ordersThisFrame=repeated?ordersThisFrame+1:1;
            }
            if(!repeated)sound.Play(c.op switch{
                Op.Build=>Cue.Build,
                Op.Attack or Op.ForceFire or Op.AttackMove=>Cue.Acquire,
                Op.Move or Op.Patrol or Op.Scatter or Op.Follow or Op.Hold or Op.Retreat or Op.Harvest=>Cue.Acknowledge,
                _=>Cue.Order
            });
            if(tutorial&&c.op==Op.AttackMove&&lesson>=4)lesson=5;
            if(c.op==Op.Infiltrate)Note("间谍出发    ·    "+Operations.Effect(Game.View.Find(c.target).kind));
            if(c.op==Op.Rally)Note("集结点已设定");
            if(c.op==Op.Research)Note("科技路线已锁定");
            if(c.op==Op.Train||c.op==Op.Cancel||c.op==Op.Promote)
            {hudTick=-2;nextHud=0;}
            if(c.op==Op.Train)Note(CurrentDef(c.kind).name+(repeated?" ×"+ordersThisFrame:"")+(Game.Network?"  已提交生产请求":"  已加入生产队列"));
        }
        int selectedSoundId,selectedSoundCount;
        void SelectionChanged()
        {
            previewGroup=-1;
            dirty=true;
            if(Command.Primary==selectedSoundId&&selectedSoundCount==Command.Selected.Count)return;
            selectedSoundId=Command.Primary;selectedSoundCount=Command.Selected.Count;
            if(selectedSoundId==0)return;
            var e=Command.Focus;
            sound.Play(e.owner!=Game.Self||Catalog.Get(e.kind).building?Cue.Select:e.kind==Kind.Rotor?Cue.Blades:
                FleetRenderer.IsInfantry(e.kind)||e.kind==Kind.Jetpack?Cue.Kit:Catalog.Get(e.kind).air?Cue.Cabin:Cue.Treads);
        }
        public void Port()
        {
            ClearReview();PreserveProgress();activeSave=viewportPath=null;
            chart?.Dispose();chart=null;Fleet.End();input=null;
            Game=null;Command=null;tutorial=false;sound.AtSea=false;sound.Reset();
            Open(Page.Port);
        }
        public void Restart()
        {
            if(Game.Benchmark)StartBenchmark(Game.BenchmarkCount,Game.Scenario,Game.Reveal,Game.Practice);
            else if(Game.Player!=null)Begin(new Battle(Game.Record,Game.Demonstration));
            else if(Game.Column||Game.Harbor||Game.District)
                StartOpening(Game.Column,Game.Me.faction,Game.View.players[1].faction,Game.View.players[1].ai,Game.District,Game.AirRaid);
            else if(!Game.Network){RetireSave();Begin(new Battle(Game.Options),tutorial);}
        }
        public void Open(Page page)
        {
            SaveSliders();
            ClosePicker();
            waiting=null;
            input?.DisableUntilRelease();
            if(page!=Page.Country)previewCountry=null;
            if(gallery!=null&&page!=Page.Country&&(page!=Page.FieldGuide||compendiumPage!=4))ReleaseGallery();
            ScreenPage=page;
            if(page!=Page.Board)ConfineToBattle(false);
            objectiveBar=null;inlineNotice=false;
            ui.Measure(Options.scale,Options.avoidFold,page==Page.Board||page==Page.FieldGuide);
            cleanView=false;Fleet.HideSignals=page!=Page.Board;
            if(input!=null)input.Visible=true;
            if(Session)Game.Paused=(page!=Page.Board&&!Game.Network)||ReviewPaused;
            sound.Damp=page==Page.Pause||page==Page.Confirm||page==Page.Settings;
            preview?.Dispose();preview=null;
            ui.Reset();
            switch(page)
            {
                case Page.Port: PortMenu();break;
                case Page.Story: StoryMenu();break;
                case Page.Skirmish: Skirmish();break;
                case Page.Country: CountryMenu();break;
                case Page.Council: WarCouncil();break;
                case Page.Board:
                    if(link?.Trace?.Activation!=null)link.Trace.Phase("page-reset");
                    Hud();
                    if(link?.Trace?.Activation!=null)link.Trace.Phase("hud-layout");
                    break;
                case Page.Pause: PauseMenu();break;
                case Page.Result: Result();break;
                case Page.Settings: Settings();break;
                case Page.Logbook: Voyages();break;
                case Page.Saves: SaveEntries();break;
                case Page.Resuming: LoadWindow();break;
                case Page.FieldGuide: Guide();break;
                case Page.Confirm: ConfirmScreen();break;
                default:NetworkPage();break;
            }
            float center=page==Page.Board&&tutorial?Mathf.Max(W*.5f,Desktop?685:762):W*.5f;
            // In wide desktop play share the objective strip with short
            // status messages. Keep both map and build buttons uncovered.
            inlineNotice=objectiveBar&&W>=1220;
            float band=inlineNotice?Mathf.Min(462,W-764):ui.Split?502:560;
            if(page==Page.Board&&StoryBoard)
            {
                float left=Desktop?446:492;
                band=Mathf.Min(band,W-left-24);
                center=Mathf.Max(W*.5f,left+band*.5f);
                if(Options.mirror)center=W-center;
            }
            if(ui.Split)center=page==Page.Board&&StoryBoard&&Options.mirror?273:W-273;
            toast=ui.Area("Message",center-band*.5f,inlineNotice?12:page==Page.Board?ui.Split?211:Desktop?63:83:H*.18f,band,43);
            var prev=ui.In(toast);
            if(inlineNotice)Plate(0,0,band,43,Amber,true,false);
            else ui.Fill(0,0,band,43,Fade(Ink,.94f));
            if(!inlineNotice)ui.Fill(0,0,3,43,Amber);
            message=ui.Mid("",10,0,band-20,43,inlineNotice?16:17,Text);
            ui.In(prev);
            toast.gameObject.SetActive(false);
        }
        public void Note(string info,bool danger=false)=>ShowNote(info,danger,danger);
        void ShowNote(string info,bool danger,bool chime)
        {
            if(!message)return;
            if(inlineNotice&&objectiveBar)objectiveBar.gameObject.SetActive(false);
            toast.gameObject.SetActive(true);toast.SetAsLastSibling();
            tideNotice=false;
            message.text=info;message.color=danger?Danger:Text;
            expires=Time.unscaledTime+(danger?3.2f:2.3f);
            if(chime)sound.Play(Cue.Warn);
        }
        void Update()
        {
            if(diagnosticDrain)return;
            link?.Trace?.BeginFrame();
            SamplePhase(0);
            float dt=Time.unscaledDeltaTime;
#if !TIDE_PUBLIC
            if(capturing)dt=1f/MovieHz;
#endif
            if(ui.Changed||ScreenPage==Page.Settings&&settingsFullscreen!=Screen.fullScreen)
            {
                Configure();Open(ScreenPage);
            }
            if(gallery!=null)
            {
                if(ScreenPage==Page.Country)gallery.Step(Mathf.Min(dt,.1f));
                else ShowGallery(Mathf.Min(dt,.1f));
            }
            sound.Step(dt);
            if(toast&&toast.gameObject.activeSelf&&Time.unscaledTime>expires)toast.gameObject.SetActive(false);
            if(inlineNotice&&objectiveBar&&!objectiveBar.gameObject.activeSelf&&toast&&!toast.gameObject.activeSelf)
                objectiveBar.gameObject.SetActive(true);
            NetworkFrame();
            var firstFrame=link?.Trace;
            firstFrame?.Phase("network-remaining");
            if(ScreenPage==Page.Board)
            {
                ConfineToBattle(!scripted&&Application.isFocused&&Screen.fullScreen&&Options.PanAtEdge(true)&&
                    input.Visible&&!Game.Benchmark);
                if(!scripted)input.Poll(Mathf.Min(dt,.1f));
            }
            else if(!scripted)MenuKey();
            if(!returningToPlatform&&Game?.Network==true)link?.FlushInput(false);
            if(Session)
            {
                firstFrame?.Phase("input");
                SamplePhase(1);
                try{if(Game.Player!=null)ReviewFrame();Game.Advance(dt);}
                catch(Exception e) when(Game.Player!=null&&!(e is OutOfMemoryException))
                {
                    Port();Note("回放校验失败，已停止播放，原始记录仍保留",true);
                    return;
                }
                SamplePhase(2);
                var snap=Game.View;
                if(lastTick!=snap.tick)
                {
                    lastTick=snap.tick;
                    Fleet.Accept(snap,Game.Self,Game.Duration);
                    Command.Refresh(); Alerts(snap);
                }
                firstFrame?.Phase("orders-poses-alerts");
                SamplePhase(3);
                Rig.Frame(Mathf.Min(dt,.1f));
                if(Game.Over&&!settled)Finish();
                firstFrame?.Phase("camera");
                if(ScreenPage==Page.Board)RefreshHud();
                firstFrame?.Phase("hud-refresh");
                WatchProgress();
                firstFrame?.Phase("save");
                SamplePhase(4);
                if(ScreenPage!=Page.Port)
                    Fleet.Draw(Game.View,Game.Self,Command.Selected,Command.Blueprint,Command.Site,Command.Problem=="",Mathf.Min(dt,.08f),
                        Command.NarrowLane,Command.CutsLane,showHealth:Options.healthBars||Keyboard.current?.altKey.isPressed==true);
                firstFrame?.Phase("draw-submit");
            }
            SamplePhase(5);
            RunChecks();
        }
        void LateUpdate()
        {
            // Input and the gallery must reach the end of the frame even in
            // a distribution build that omits all regression harnesses.
            if(diagnosticDrain)return;
            if(!returningToPlatform&&Game?.Network==true)link?.FlushInput(true);
            gallery?.Present();
            RenderProof();
        }
        void Alerts(Snapshot snap)
        {
            if(Game.Spectating)return;
            if(snap.tick<deliveryTick||Game.Me.gathered!=lastGathered)deliveryTick=snap.tick;
            if(Game.Me.gathered>lastGathered)sound.Play(Cue.Credit);
            lastGathered=Game.Me.gathered;
            if(snap.events==null)return;
            foreach(var e in snap.events)
            {
                if(e.id<=lastNotice)continue;
                lastNotice=e.id;
                if(snap.tick-e.tick>40&&e.kind!=EventKind.EconomyWarning&&e.kind!=EventKind.EconomyResumed)continue;
                bool ours=e.owner==Game.Self;
                if(e.kind==EventKind.EconomyWarning)
                {
                    economicDeadline=e.tick+30*World.Hz;
                    Note("全场已无可用部队与生产资金，若经济未恢复将判为平局",true);
                    continue;
                }
                if(e.kind==EventKind.EconomyResumed)
                {
                    economicDeadline=0;Note("战况有变，取消平局倒计时");continue;
                }
                if(e.kind==EventKind.LineCut||e.kind==EventKind.LineRestored||e.kind==EventKind.LineCaptured)
                {
                    LineAlert(snap,e);continue;
                }
                if(OperationAlert(snap,e))continue;
                if(!ours&&e.kind!=EventKind.Depleted&&e.kind!=EventKind.Ping&&e.kind!=EventKind.TideWarning&&e.kind!=EventKind.TideChanged)continue;
                float pan=Mathf.Clamp(Rig.Pixel(e.x,e.z).x/Screen.width*2-1,-1,1);
                switch(e.kind)
                {
                    case EventKind.Trained:case EventKind.Built:
                        sound.Play(e.kind==EventKind.Built?Cue.Anchor:Cue.Ready,pan);
                        if(e.kind==EventKind.Built)sound.Radio.Built(e.type);
                        else sound.Radio.Ready(e.type,Game.Me.faction);
                        if(e.kind==EventKind.Built)Note(Catalog.Get(e.type,Game.Me.faction).name+"已建成");break;
                    case EventKind.LowPower:
                        sound.Radio.Report("Alert_Power");
                        sound.Play(Cue.Outage);Note(snap.UsesOperations?"供电不足，基地武器和小地图离线，生产减速":"电力不足，生产减速",true);Haptic();break;
                    case EventKind.PowerRestored:
                        sound.Radio.Report("Restored");
                        sound.Play(Cue.Crystal);Note(snap.UsesOperations?"供电恢复，防御与小地图已上线":"电力恢复，生产正常");break;
                    case EventKind.Blocked:
                        if(e.type is Kind.Spy or Kind.Drone){Note("无法靠近目标，换个方向重新下令",true);break;}
                        sound.Radio.Report(Game.Me.units>=Catalog.UnitLimit?"Control_Limit":"Control_Blocked",12);
                        Note(Game.Me.units>=Catalog.UnitLimit?"人口已满，空出名额后继续生产":"出口堵塞，请在生产面板疏散闲置部队",true);break;
                    case EventKind.Research:
                        sound.Radio.Report("Control_Research");
                        sound.Play(Cue.Ready,pan);Note("研究完成，新单位已解锁");break;
                    case EventKind.Embarked:
                        if(e.type==Kind.House)sound.Radio.Report("Control_Garrison");
                        break;
                    case EventKind.Disembarked:
                        sound.Radio.Report(e.type==Kind.House?"Field_Exit":"Control_Clear");break;
                    case EventKind.Destroyed:
                        if(Catalog.Get(e.type).building)sound.Radio.Damage(e.type,pan,true);
                        break;
                    case EventKind.Damaged:
                        sound.Radio.Damage(e.type,pan,false);
                        if(ours&&input!=null)input.Alert=new Vector2(e.x,e.z);
                        if(Mathf.Abs(pan)>.98f)sound.Play(Cue.Hit,pan);
                        if(Time.unscaledTime>=alertCooldown&&Catalog.Get(e.type).building)
                        {alertCooldown=Time.unscaledTime+6;Haptic(6);ShowNote((pan<-.35f?"左侧":pan>.35f?"右侧":"附近")+"建筑受到攻击",true,false);}
                        break;
                    case EventKind.Ping:sound.Play(Cue.Beacon,pan); Note("队伍已标记位置");break;
                    case EventKind.TideWarning:
                        if(snap.tideOpen&&snap.tideTicks>0&&snap.tideTicks<=10*World.Hz)
                        {
                            sound.Radio.Report("Alert_Tide",15);
                            Haptic();
                            Note($"{(snap.tideTicks+World.Hz-1)/World.Hz} 秒后涨潮，尽快撤出潮道",true);
                            tideNotice=true;
                        }
                        break;
                    case EventKind.TideChanged:Note(snap.tideOpen?"潮位下降，捷径已开放":"涨潮封路，部队已重新寻路");break;
                    case EventKind.Depleted:
                        var bed=snap.Find(e.entity);
                        Note(!snap.UsesManeuvers?(snap.UsesAirOps?"矿场暂时采空，12 至 20 秒后回补":"潮晶床已枯竭"):
                            bed.blocked?"矿脉已采尽，采矿车将寻找新矿":
                            bed.train>0?$"暂时采空，约 {(bed.train+World.Hz-1)/World.Hz} 秒后回补":"本轮矿石采空");
                        break;
                }
            }
            sound.Radio.Dispatch(Game.Me.faction);
        }
        void Finish()
        {
            settled=true;
            if(LiveStory&&Game.View.winner==Game.Me.team)CreditMission();
            RetireSave();Open(Page.Result);
            if(!Game.Spectating)sound.Radio.End(Game.View.winner,Game.Me.team);
            sound.Play(Game.View.winner<0?Cue.Crystal:Game.View.winner==Game.Me.team?Cue.Win:Cue.Loss);
            if(!Game.Network&&!Game.Spectating&&!Game.Benchmark&&!checking&&!isolated)
            {
                try
                {
                    Directory.CreateDirectory(LibraryPath);
                    string suffix=LiveStory?"_C"+Game.View.story.id.ToString("00")+(Game.View.winner==Game.Me.team?"_W":"_L"):"";
                    File.WriteAllText(Path.Combine(LibraryPath,DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+suffix+".tide"),JsonUtility.ToJson(Game.Simulation.Replay()));
                }
                catch(Exception e){Note("未保存回放 · "+e.Message,true);}
            }
        }
    }
}
