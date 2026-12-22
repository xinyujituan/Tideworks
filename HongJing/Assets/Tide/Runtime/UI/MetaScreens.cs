using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Tide.Sim;
using TMPro;
using static Tide.Client.Palette;
namespace Tide.Client
{
    public sealed partial class TideGame
    {
        Action<Key> waiting;
        int preferences;
        bool WaitingForKey(Keyboard keyboard)
        {
            if(waiting==null)return false;
            foreach(var key in keyboard.allKeys)
            {
                if(!key.wasPressedThisFrame)continue;
                Key k=key.keyCode;
                if(k==Key.Escape){waiting=null;Open(Page.Settings);return true;}
                if(k==Key.W||k==Key.A||k==Key.S||k==Key.D||k==Key.P||k==Key.G||k==Key.Home||k==Key.Enter||k==Key.F10||k==Key.F5||
                    (int)k>=(int)Key.Digit1&&(int)k<=(int)Key.Digit0||k==Key.LeftCtrl||k==Key.LeftAlt||k==Key.LeftShift||
                    k==Key.RightCtrl||k==Key.RightAlt||k==Key.RightShift||k==Key.UpArrow||k==Key.DownArrow||k==Key.LeftArrow||k==Key.RightArrow)
                {Note("该键已用于移动、编队或其他固定功能",true);return true;}
                foreach(Key current in new[]{Options.march,Options.stop,Options.hold,Options.recall,Options.baseKey,Options.build,Options.idle,Options.army})
                    if(k==current){Note("该键已绑定，请改用其他按键",true);return true;}
                waiting(k);waiting=null;SaveOptions();return true;
            }
            return true;
        }
        bool slidersChanged,settingsFullscreen;
        void SaveSliders()
        {
            if(!slidersChanged)return;
            slidersChanged=false;
            Options.Save();
        }
        void SaveOptions()
        {
            Options.Save();Configure();Open(Page.Settings);
        }
        void Settings()
        {
            waiting=null;
            bool mobile=Application.isMobilePlatform;
            var v=Sheet("设置","更改自动保存在本机",984,640,()=>Open(Session?Page.Pause:Page.Port));
            float x=v.x+32,y=v.y+98;
            string[] pages={"画面","视角与操作","触控手势","键鼠绑定","声音"};
            int[] tabs=mobile&&Keyboard.current==null?new[]{0,4,1,2}:new[]{0,4,1,3,2};
            if(Array.IndexOf(tabs,preferences)<0)preferences=0;
            float step=928f/tabs.Length;
            for(int i=0;i<tabs.Length;i++)
            {
                int j=tabs[i];
                bool active=j==preferences;
                ui.Button(pages[j],x+i*step,y,step-8,48,()=>{
                    if(preferences!=j){preferences=j;Open(Page.Settings);}
                },active?Deck:Navy,active?Mint:Muted,null,18,active);
                if(active)ui.Fill(x+i*step+12,y+46,step-32,2,Mint);
            }
            y+=75;
            int row=0;
            void Item(string caption,Func<string> value,Action action,bool relayout=false)
            {
                int i=row++;
                float left=x+(i%2)*480,top=y+i/2*75;
                ui.Label(caption,left,top,150,52,18,Muted);
                ValueButton(value,left+152,top,288,52,()=>{
                    action();
                    if(relayout)SaveOptions();
                    else {Options.Save();Configure();}
                });
            }
            void Range(string title,float current,Action<float> set,bool volume=false,bool off=false)
            {
                int max=volume?100:50,units=volume?100:10;
                float top=y+row++*76;
                string Caption(int n)=>volume?n+" %":n==0?"关闭":(n*.1f).ToString("0.0")+" ×";
                int start=Mathf.RoundToInt(current*units);
                ui.Label(title,x+4,top,188,48,18,Text);
                var number=ui.Label(Caption(start),x+803,top,110,48,20,Mint,TextAlignmentOptions.MidlineRight,true);
                ui.Slider(title,x+198,top,592,volume||off?0:1,max,start,n=>{
                    number.text=Caption(n);
                    set((float)n/units);
                    slidersChanged=true;
                });
            }
            string State(bool on)=>on?"开启":"关闭";
            string footer="点击选项切换。";
            settingsFullscreen=Screen.fullScreen;
            if(preferences==0)
            {
                if(!mobile)
                {
                    Item("显示模式",()=>Screen.fullScreen?"全屏":"窗口",()=>{
                        Options.windowed=Screen.fullScreen;
                        if(Options.windowed&&Options.displayHeight>=ClientOptions.NativeSize.y)
                            Options.displayWidth=Options.displayHeight=0;
                        Options.ApplyDisplay();
                    },true);
                    string size=Options.displayWidth==0?"自动适配":Options.displayWidth+" × "+Options.displayHeight;
                    ui.Label("分辨率",x+480,y,150,52,18,Muted);
                    ui.Button(size,x+632,y,288,52,()=>ChooseResolution(),Deck,Mint);
                    ui.Icon(Mark.Arrow,x+890,y+16,19,Muted);
                    row++;
                    footer="当前画面    "+Screen.width+" × "+Screen.height+"    /    "+(Screen.fullScreen?"全屏":"窗口");
                }
                Item("画面细节",()=>Options.quality==0?"轻量":"精细",()=>Options.quality=1-Options.quality);
                Item("帧率上限",()=>Options.fps+" FPS",()=>Options.fps=Options.fps==30?60:Options.fps==60?120:30);
                Item("界面比例",()=>Mathf.RoundToInt(Options.scale*100)+" %",()=>Options.scale=Options.scale>1?.9f:Options.scale<1?1:1.08f,true);
                Item("文字大小",()=>Mathf.RoundToInt(Options.font*100)+" %",()=>Options.font=Options.font>=1.1f?.95f:Options.font<1?1:1.12f,true);
                Item("减少闪烁",()=>State(Options.reduce),()=>Options.reduce=!Options.reduce);
                Item("高对比标记",()=>State(Options.accessible),()=>Options.accessible=!Options.accessible);
                if(mobile)
                {
                    Item("战场分辨率",()=>Options.renderBudget==1?"原生":Options.renderBudget==2?"省电":"按屏幕适配",()=>Options.renderBudget=(Options.renderBudget+1)%3);
                    Item("中缝避让",()=>State(Options.avoidFold),()=>Options.avoidFold=!Options.avoidFold,true);
                }
                Item("常显血条",()=>State(Options.healthBars),()=>Options.healthBars=!Options.healthBars);
                ui.Label(mobile?"显示视野内单位和建筑的血量":"按住 Alt 可临时查看单位和建筑的血量",x+480,y+300,440,52,17,Muted);
            }
            else if(preferences==4)
            {
                Range("背景音乐",Options.music,n=>Options.music=n,true);
                Range("总音效",Options.sfx,n=>Options.sfx=n,true);
                Range("英文语音",Options.radio,n=>Options.radio=n,true);
                Range("遇袭警报",Options.alarms,n=>Options.alarms=n,true);
                footer="拖动滑块调节音量，拖到最左侧静音。";
            }
            else if(preferences==1)
            {
                Range(mobile?"拖动速度":"键盘与拖动速度",Options.pan,n=>Options.pan=n);
                if(!mobile)
                {
                    Range("边缘滚屏速度",Options.suppressEdge?0:Options.edgePan,n=>{
                        Options.suppressEdge=n==0;if(n>0)Options.edgePan=n;
                    },off:true);
                    y+=160;row=0;
                    Item("边缘滚屏范围",()=>Options.edge?"窗口及全屏":"仅全屏",()=>Options.edge=!Options.edge);
                    Item("建造菜单",()=>Options.pinConstruction?"固定建造":"跟随选择",()=>{
                        Options.pinConstruction=!Options.pinConstruction;
                        if(Session)previousPrimary=-1;
                    });
                    Item("鼠标下令",()=>Options.leftOrders?"左键下令":"右键下令",()=>Options.leftOrders=!Options.leftOrders);
                    Item("操作面板",()=>Options.touchDeck?"大号触控":"精简键鼠",()=>{
                        Options.touchDeck=!Options.touchDeck;previousPrimary=-1;
                    });
                    footer="边缘滚屏拖到最左侧可关闭，最高 5 倍。固定建造适用于精简键鼠面板。";
                }
                else
                {
                    y+=81;row=0;
                    Item("设备震动",()=>State(Options.vibrate),()=>Options.vibrate=!Options.vibrate);
                    footer="选中部队后，单指拖动可移动视角。";
                }
                Item("惯用手",()=>Options.mirror?"左手":"右手",()=>Options.mirror=!Options.mirror);
                if(!mobile)ui.Label((Options.customKeys?"WASD / 方向键":"方向键")+" 移动视角    ·    Home 回基地",x+480,y+150,440,52,17,Mint);
            }
            else if(preferences==2)
            {
                string Step(int v,string a,string b,string c)=>v==1?b:v==2?c:a;
                Item("防误触距离",()=>Step(Options.slip,"标准","宽松","灵敏"),()=>Options.slip=(Options.slip+1)%3);
                Item("捏合缩放",()=>Step(Options.pinchRate,"标准速度","快速","精细"),()=>Options.pinchRate=(Options.pinchRate+1)%3);
                Item("建造预览",()=>Step(Options.buildLift,"标准上移","远离手指","贴近手指"),()=>Options.buildLift=(Options.buildLift+1)%3);
                Item("选兵范围",()=>Step(Options.reach,"标准范围","扩大","精确"),()=>Options.reach=(Options.reach+1)%3);
                Item("编队长按",()=>Options.SaveHold.ToString("0.00")+" 秒",()=>Options.pressLength=(Options.pressLength+1)%3);
                Item("双击间隔",()=>Options.DoubleTap.ToString("0.00")+" 秒",()=>Options.tapWindow=(Options.tapWindow+1)%3);
                ui.Button("恢复手势默认",x,y+245,236,55,()=>{Options.ResetTouch();SaveOptions();},Deck,Mint);
                ui.Wrap("拖动后松手不会下令。双指轻点取消选择，单指拖框选兵。点空队号保存，轻点调用，长按已用队号清空。",x+265,y+240,647,82,16,Muted);
            }
            else
            {
                footer="按住 Alt 查看血量，可在「画面」里开启常显血条。";
                ui.Button(Options.customKeys?"键位  ·  自定义 / WASD":"键位  ·  经典 / 方向键",x,y-10,440,46,
                    ()=>{Options.customKeys=!Options.customKeys;SaveOptions();},Steel,Mint,Mark.Gear,17,true);
                ui.Label("点击左侧切换方案。两种方案均可用 Home 回基地。",x+480,y-10,440,46,16,Muted);
                y+=46;
                if(!Options.customKeys)
                {
                    string[] guide={
                        "Ctrl + 点击    强制开火","Alt + 右键    强行移动 / 碾压",
                        "A / F  进攻移动    Z  巡逻    B  标记","S  停止    G  驻守    X  分散    V  撤回",
                        "T  同类    P  战斗部队    双击选全图","Y  伤员    I  闲置    N / M  切换    D  卸载",
                        "Q  建造    W  支援    E  步兵    R  战车    U  空军","K  维修    L  出售    H  基地    空格  警报",
                        "Ctrl + 数字  编队    Shift + 数字  加选","数字双击  定位    Shift + 下令  追加",
                        "Ctrl + F1－F4  记录位置    F1－F4  跳转","F5  存档    F10  隐藏界面    Esc  取消"
                    };
                    for(int i=0;i<guide.Length;i++)ui.Label(guide[i],x+i%2*480,y+i/2*44,432,44,16,i%4<2?Text:Mint);
                }
                else
                {
                    void BindKey(string caption,Key key,Action<Key> change)
                    {
                        int i=row++;float left=x+i%2*480,top=y+i/2*68;
                        ui.Label(caption,left,top,146,52,17,Muted);
                        ui.Button(key==Key.Space?"空格":key.ToString(),left+151,top,289,52,()=>{waiting=change;Note("按新键绑定“"+caption+"”，Esc 取消");});
                    }
                    BindKey("进攻移动",Options.march,k=>Options.march=k);BindKey("停止",Options.stop,k=>Options.stop=k);
                    BindKey("驻守",Options.hold,k=>Options.hold=k);BindKey("撤回",Options.recall,k=>Options.recall=k);
                    BindKey("回基地",Options.baseKey,k=>Options.baseKey=k);BindKey("全部战斗单位",Options.army,k=>Options.army=k);
                    BindKey("闲置单位",Options.idle,k=>Options.idle=k);BindKey("建造",Options.build,k=>Options.build=k);
                }
            }
            ui.Fill(x,v.y+541,920,1,Steel);
            ui.Label(footer,x,v.y+562,675,53,16,Muted);
            ui.Primary("完成",v.x+726,v.y+560,226,56,()=>Open(Session?Page.Pause:Page.Port),Mark.Check);
        }
        void Guide()
        {
            string note="战场规则   /   "+(compendiumPage+1)+" － 6";
            void Back()=>Open(Session?Page.Pause:Page.Port);
            float x,y,right;
            if(ui.Split)
            {
                // The two pages have independent margins. No button, image or
                // text crosses the physical fold, even in the largest type size.
                if(Session)ui.Shade(.59f);else ui.Harbor(.68f);
                float top=(H-686)/2;
                x=ui.GapStart-533;right=ui.GapEnd+32;y=top+106;
                ui.Panel(x-25,top,550,686,Fade(Navy,.977f));
                ui.Panel(right-24,top,532,686,Fade(Navy,.977f));
                ui.Fill(x-25,top,67,4,Amber);
                ui.Label("作战手册",x,top+18,480,53,31,Text,TextAlignmentOptions.MidlineLeft,true);
                ui.Label(note,right,top+23,406,46,17,Muted,TextAlignmentOptions.MidlineRight);
                ui.Button("",right+425,top+18,53,53,Back,Deck,Muted,Mark.Cross);
                ui.Fill(x,top+83,478,1,Steel);
                ui.Fill(right,top+83,478,1,Steel);
            }
            else
            {
                var v=Sheet("作战手册",note,1030,686,Back);
                x=v.x+32;right=x+486;y=v.y+106;
            }
            string[] tabs={"基础指挥","国家与供能","生产与克制","空中与支援","装备检阅","步战协同"};
            for(int i=0;i<tabs.Length;i++)
            {
                int j=i;
                bool active=i==compendiumPage;
                ui.Button(tabs[i],(i<3?x:right)+i%3*162,y,154,46,()=>{compendiumPage=j;Open(Page.FieldGuide);},
                    active?Mint:Deck,active?Ink:Text,fieldTabs[i],17,true,active?Ink:Mint);
            }
            y+=68;
            if(compendiumPage==4){Armoury(x,y,ui.Split?right+20:x+528);return;}
            if(compendiumPage<2||compendiumPage==5)
            {
                string[] headings=compendiumPage==0?new[]{"采集与建造","视角与选择","生产与集结","行军与交战","编队与标记","胜负与潮线"}:
                    new[]{"选国与升星","组队与结盟","电力优先","扩建前线","固守路线","机动路线"};
                string[] content=compendiumPage==0?new[]{
                    "点左上潮晶轮选矿车。矿床初始 3000，依次补 576、432、288。"+(Desktop?"":"原地点两次建造。")+"施工遇袭会倒退，停火 2 秒复工。选中建筑可在旁边维修或出售。",
                    Desktop?(Options.customKeys?"WASD":"方向键")+" 或中键拖动，滚轮缩放。Home 回基地。左键点选或拖框，双击同类。Shift 加选，Alt 减选。按住 Alt 看血量。":"双指轻点取消选择，空选时单指拖框选兵。选中后单指拖动移镜头。双指平移和缩放，双击选同类。可在画面设置中常显血条。",
                    "电站 → 兵营 → 战车工厂。可用 ×5 连造，每座排 32 项。开工扣款，缺钱自动等款。"+(Desktop?"通电同类 2 / 3 / 4 座分别提速 15% / 25% / 30%。":"点厂再点空地设集结点。点卡片左侧生产，右侧撤销。"),
                    Desktop?"右键空地移动、点敌人集火。Ctrl 点击山岩开火清障。Alt 右键强移，坦克可碾压。Shift 追加路径或巡逻点。":"点地移动，点敌军集火。「强攻」后点山岩、树木路障或雪汀镇废墟，清障后可建造。「强移」可让坦克碾压。",
                    Desktop?"Ctrl 加数字保存，数字调用，双击跳转。小地图左键移镜头，右键下令，"+(Options.customKeys?"G":"B")+" 后点战场标记。":"选兵后点空队号保存，轻点调用，双击定位，长按清空。小地图点按定位，先点「进攻」再点小地图可远程下令。",
                    "经典战摧毁核心或清空建筑。潮线战派地面作战单位驻守 6 秒，连通己岸泵站与信标，先得 300 分或摧毁敌方核心。点积分看泵站。"
                }:new[]{"装备检阅可查各国特色。有效伤害、治疗和维修累计 120 / 360 / 720 点升星。每星增强 10%，三星连续 5 秒未受伤后自动恢复。常规战禁用核武器。",
                    "开战前决定盟友。预设房看盟号，自由结盟房需双方同意。即使选同一国家也可以是对手。",
                    "缺电时小地图、基地武器和雷达反间谍功能离线，生产与施工减速。建发电站复电。间谍破坏持续 24 秒，先用机动部队防守。",
                    "矿车回精炼厂停车卸矿后才入账。靠矿建厂，留出卸矿车位。雷达站扩大共享视野，前哨站能把建造范围延伸到新矿区。",
                    Catalog.TechDescription(1)+"。建好战车工厂后建科技中心，选择路线后本局不可改选。",Catalog.TechDescription(2)+"。优先生产侦察和机动单位，避免与重装正面消耗。"};
                if(compendiumPage==5)
                {
                    headings=new[]{"装甲运兵车","楼内驻防","多用途战车","防空与侦察","空地协同","街区突围"};
                    content=new[]{
                        "运兵车有四个座位。选步兵，点「登车 / 驻楼」再点车。点乘员可单独下车，全部下车会自动选中小队。",
                        "北境走廊有 48 栋黄标楼房。先到的步兵占据楼房，最多四人，可从窗口开火。撤空后别人能接管。",
                        "多用途车可搭一人。装甲步兵换双联炮，工程兵抢修车辆和武器，医疗兵救治附近受伤步兵。下车后可换装。",
                        "各国均可造防空车。部分国家可用导弹兵驻楼、登车，其余国家可建高射炮。缺电时高炮停火。",
                        "美、法、韩可在兵营训练喷气突击兵，边飞边射。直升机能悬停。固定翼发射导弹，弹尽返航补给，巡逻可自动再出击。",
                        Desktop?"点「全部下车」，再右键点黄标空楼。1 装甲、2 运兵车、3 多用途、4 飞机、5 步兵。Home 回基地。":
                            "在主菜单选「街区突围」。点「全部下车」再点黄标空楼。下车小队会进楼，接着点编队格选战车。"
                    };
                }
                for(int i=0;i<6;i++)
                {
                    float ox=i%2==0?x:right+6,oy=y+i/2*157;
                    ui.Label("0"+(i+1)+"    "+headings[i],ox,oy,460,39,21,Amber,TextAlignmentOptions.MidlineLeft,true);
                    ui.Wrap(content[i],ox,oy+46,450,98,17,Muted);
                }
            }
            else FieldRoster(x,y,right+7,compendiumPage==2);
        }
        void Voyages()
        {
            var v=Sheet("本地回放","离线对局  /  指令与关键帧",890,601,Port);
            var files=Directory.Exists(LibraryPath)?Directory.GetFiles(LibraryPath,"*.tide"):Array.Empty<string>();
            Array.Sort(files,StringComparer.Ordinal);Array.Reverse(files);
            int pages=Math.Max(1,(files.Length+5)/6);
            replayPage=Mathf.Clamp(replayPage,0,pages-1);
            if(files.Length==0)
            {
                CommandArt.Icon(ui.Pane,37,v.x+387,v.y+182,116);
                ui.Mid("完成一场离线对局后，回放会出现在这里。",v.x+42,v.y+310,805,79,20,Muted);
            }
            for(int i=0;i<6&&i+replayPage*6<files.Length;i++)
            {
                string path=files[i+replayPage*6];
                float y=v.y+109+i*65;
                ui.Fill(v.x+44,y,611,52,i%2==0?Deck:Fade(Steel,.43f));
                CommandArt.Icon(ui.Pane,37,v.x+50,y+4,44);
                // The filename is only a label. Opening a replay still validates its full rules and keyframes.
                string stem=Path.GetFileNameWithoutExtension(path);
                int mark=stem.LastIndexOf("_C",StringComparison.Ordinal);
                string date=File.GetLastWriteTime(path).ToString("yyyy.MM.dd    HH:mm:ss");
                if(mark>=0&&mark+6==stem.Length&&stem[mark+4]=='_'&&(stem[mark+5]=='W'||stem[mark+5]=='L')&&
                    int.TryParse(stem.Substring(mark+2,2),out int id)&&id>=1&&id<=Campaign.Count)
                {
                    bool clear=stem[mark+5]=='W';
                    ui.Label(StoryCaption(id),v.x+107,y+1,276,28,18,Text,TextAlignmentOptions.MidlineLeft,true);
                    ui.Label(date,v.x+107,y+28,276,22,14,Muted);
                    ui.Mid(clear?"通关":"失利",v.x+390,y,74,52,16,clear?Mint:Amber,true);
                }
                else ui.Label(date,v.x+107,y,365,52,19,Text);
                ui.Label((new FileInfo(path).Length/1024+1)+" KB",v.x+477,y,168,52,16,Muted);
                ui.Button("回放",v.x+663,y,187,52,()=>{
                    try{Begin(new Battle(JsonUtility.FromJson<ReplayData>(File.ReadAllText(path))));}
                    catch(Exception e){Note(e.Message,true);}
                },Deck,Mint,Mark.Replay);
            }
            if(pages>1)
            {
                ui.Button("上一页",v.x+44,v.y+525,164,48,replayPage>0?()=>{replayPage--;Open(Page.Logbook);}:null,Deck,Text,Mark.Previous);
                ui.Mid((replayPage+1)+" / "+pages,v.x+245,v.y+525,400,48);
                ui.Button("下一页",v.x+675,v.y+525,164,48,replayPage<pages-1?()=>{replayPage++;Open(Page.Logbook);}:null,Deck,Text,Mark.Next);
            }
        }
        void Result()
        {
            if(Demonstrating){LessonResult();return;}
            if(LiveStory){MissionResult();return;}
            var s=Game.View;
            string result=s.winner<0?"平局":s.winner==Game.Me.team?"胜利":"失守";
            if(s.winner<0&&s.events!=null)foreach(var e in s.events)
                if(e.kind==EventKind.EconomyDraw)result="平局   ·   双方资源耗尽";
            if(Game.Player!=null)result=Game.Player.Verified?"回放校验通过":"回放校验失败";
            var o=Sheet(result,Game.Map.name+"   /   "+TimeLabel(s.tick)+FinalLine(s),1000,622,null);
            float x=o.x+38,y=o.y+104;
            string[] col={"同盟   /   国家   /   指挥官","采集","消耗","生产","击破","损失","存活"};
            for(int j=0;j<7;j++)ui.Label(col[j],j==0?x:x+289+104*(j-1),y,173,34,16,Muted);
            for(int i=0;i<s.players.Length;i++)
            {
                var p=s.players[i];float top=y+40+i*44;
                if(i==Game.Self)ui.Fill(x-9,top,935,41,Deck);
                ui.Label((p.team+1)+" 盟",x,top,48,41,16,NetTeam(p.team),TextAlignmentOptions.MidlineLeft,true);
                if(s.UsesNations)Flag(p.faction,x+50,top+5,33,31);
                ui.Label(CountryName(p.faction,s.UsesNations),x+(s.UsesNations?91:50),top,s.UsesNations?68:109,41,15,Muted);
                NetName(p.name,x+161,top,91,41,16,i==Game.Self?Mint:Text);
                if(p.team==s.winner)ui.Icon(Mark.Check,x+254,top+10,20,Mint);
                int[] row={p.gathered,p.spent,p.produced,p.kills,p.losses,p.units};
                for(int j=0;j<row.Length;j++)ui.Label(row[j].ToString(),x+289+104*j,top,102,41,18,Text);
            }
            ui.Fill(x,o.y+510,925,1,Steel);
            if(Game.Network){NetworkResult();return;}
            ui.Button(fromHub?"返回战绩":"返回主菜单",x,o.y+533,261,58,fromHub?LeaveReview:Port,Deck,Text,Mark.Home);
            if(!Game.Spectating)ui.Button("观看回放",x+281,o.y+533,272,58,()=>Begin(new Battle(Game.Simulation.Replay())),Deck,Text,Mark.Replay);
            ui.Primary(Game.Player!=null?"再次播放":"再来一局",x+659,o.y+533,266,58,Restart,Mark.Play);
        }
    }
}
