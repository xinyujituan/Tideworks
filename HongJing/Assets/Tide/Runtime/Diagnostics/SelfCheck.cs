#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using Tide.Sim;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;
using TMPro;
namespace Tide.Client
{
    // Opt-in check for a packaged game, using the same UI and command paths as the player.
    // The result goes under the game's local data folder. No network account is used.
    public sealed partial class TideGame
    {
        string report;
        bool checking,failed;
        int assertions;
        float deadline;
        RenderTexture proofSurface,proofScene;
        RawImage underlay;
        Camera instruments;
        // A hidden Windows player may have no swapchain. Use a normal URP camera output and
        // render the real canvas through it instead of treating an empty back buffer as a pass.
        void BindProof()
        {
            if(proofSurface!=null)return;
            proofSurface=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB)
                {name="窗口隐藏验收 / URP 全帧"};
            if(!proofSurface.Create())throw new InvalidOperationException("独立渲染目标创建失败");
            proofScene=new RenderTexture(proofSurface.descriptor){name="窗口隐藏验收 / 战场色彩"};
            if(!proofScene.Create())throw new InvalidOperationException("战场渲染目标创建失败");
            mainCamera.targetTexture=proofScene;
            mainCamera.enabled=false;
            // The normal player draws ScreenSpaceOverlay after grading. A
            // hidden player has no back buffer. Render its UI last as well,
            // without applying the world vignette or tonemap to text.
            int hudLayer=1<<bridge.gameObject.layer;
            mainCamera.cullingMask&=~hudLayer;
            instruments=new GameObject("验收 / 界面合成").AddComponent<Camera>();
            instruments.orthographic=true;
            instruments.orthographicSize=5;
            instruments.nearClipPlane=.1f;instruments.farClipPlane=8;
            instruments.cullingMask=hudLayer;
            instruments.targetTexture=proofSurface;
            instruments.enabled=false;
            instruments.clearFlags=CameraClearFlags.SolidColor;
            instruments.backgroundColor=Color.black;
            instruments.allowHDR=false;
            instruments.allowMSAA=false;
            var overlay=instruments.GetUniversalAdditionalCameraData();
            overlay.renderType=CameraRenderType.Base;
            overlay.renderShadows=false;
            overlay.renderPostProcessing=false;
            overlay.requiresColorOption=CameraOverrideOption.Off;
            overlay.requiresDepthOption=CameraOverrideOption.Off;
            bridge.renderMode=RenderMode.ScreenSpaceCamera;
            bridge.worldCamera=instruments;
            bridge.planeDistance=1;
            bridge.pixelPerfect=false;
            // URP treats a depth-only clear like a solid colour on a base
            // camera. Retain the graded world explicitly as the first layer
            // behind every UI page, including when the HUD itself is hidden.
            var plate=new GameObject("战场底图",typeof(RectTransform),typeof(RawImage));
            plate.layer=bridge.gameObject.layer;
            underlay=plate.GetComponent<RawImage>();
            underlay.raycastTarget=false;
            underlay.texture=proofScene;
            var panel=underlay.rectTransform;
            panel.SetParent(bridge.transform,false);
            panel.SetAsFirstSibling();
            panel.anchorMin=panel.offsetMin=Vector2.zero;
            panel.anchorMax=Vector2.one;
            panel.offsetMin=panel.offsetMax=Vector2.zero;
            panel.localScale=Vector3.one;
            Debug.Log("[TIDE-SURFACE] URP, RT, "+proofSurface.width+"x"+proofSurface.height);
        }
        partial void RenderProof()
        {
            if(proofSurface==null)return;
            link?.Trace?.BeginRender();
            if(meter!=null)SamplePhase(6);
            Canvas.ForceUpdateCanvases();
            link?.Trace?.Phase("canvas");
            mainCamera.Render();
            link?.Trace?.Phase("world");
            // Keep world tonemapping out of the interface.
            instruments.Render();
            if(meter!=null)SamplePhase(7);
            link?.Trace?.Submitted(Game!=null&&Game.Network?Game.View.tick:-1);
        }
        Texture2D CaptureFrame()
        {
            if(!proofSurface)return ScreenCapture.CaptureScreenshotAsTexture();
            var old=RenderTexture.active;
            try
            {
                RenderTexture.active=proofSurface;
                var pixels=new Texture2D(proofSurface.width,proofSurface.height,TextureFormat.RGB24,false,false);
                pixels.ReadPixels(new Rect(0,0,pixels.width,pixels.height),0,0,false);
                pixels.Apply(false,false);return pixels;
            }
            finally{RenderTexture.active=old;}
        }
        partial void LaunchNetworkCheck(ref bool began);
        partial void LaunchMeter(ref bool began);
        partial void MeterUpdate();
        partial void MeterClose();
        partial void CheckStart(ref bool began)
        {
            var args=Starport.Titles.TestArguments();
            if(Array.IndexOf(args,"-tideSurface")>=0)BindProof();
            LaunchNetworkCheck(ref began);if(began)return;
            LaunchMeter(ref began);if(began)return;
            LaunchSuite(args,ref began);if(began)return;
            if(Array.IndexOf(args,"-tideValidate")<0)return;
            began=checking=true;
            report=Path.Combine(Application.persistentDataPath,"Reports","offline-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(report);
            deadline=Time.realtimeSinceStartup+125;
            Debug.Log("[TIDE-REPORT] "+report);
            Application.logMessageReceived+=CatchLog;
            StartCoroutine(ValidateBuild());
        }
        void CatchLog(string text,string trace,LogType type)
        {
            if(type==LogType.Exception||type==LogType.Error||type==LogType.Assert)
            {
                if(scripted)deadline=Mathf.Min(deadline,Time.realtimeSinceStartup+3);
                failed=true;File.AppendAllText(Path.Combine(report,"offline.log"),"ERROR "+text+"\n"+trace+"\n");
            }
        }
        partial void RunChecks()
        {
            MeterUpdate();
            if(checking&&Time.realtimeSinceStartup>deadline){checking=false;Application.Quit(3);}
        }
        bool diagnosticDrain;
        IEnumerator ExitCheck(int result)
        {
            // A hidden Windows player drives both cameras from LateUpdate.
            // Stop submitting frames before releasing their render targets.
            diagnosticDrain=true;
            Debug.Log("[TIDE-EXIT] finish submissions frame="+Time.frameCount);
            yield return null;
            if(bridge)
            {
                bridge.enabled=false;
                bridge.worldCamera=null;
            }
            if(mainCamera)mainCamera.enabled=false;
            if(instruments)instruments.enabled=false;
            if(proofSurface&&(RenderTexture.active==proofScene||RenderTexture.active==proofSurface))
                RenderTexture.active=null;
            yield return null;
            EndChecks();
            Debug.Log("[TIDE-EXIT] targets released frame="+Time.frameCount);
            yield return null;
            yield return null;
            Debug.Log("[TIDE-EXIT] quit result="+result);
            Application.Quit(result);
        }
        void OnApplicationQuit()
        {
            if(diagnosticDrain)Debug.Log("[TIDE-EXIT] OnApplicationQuit");
        }
        partial void EndChecks()
        {
            Application.logMessageReceived-=CatchLog;MeterClose();
            if(proofSurface)
            {
                if(mainCamera)
                {
                    mainCamera.targetTexture=null;
                }
                if(instruments){instruments.targetTexture=null;Destroy(instruments.gameObject);}
                if(underlay){underlay.texture=null;Destroy(underlay.gameObject);}
                if(proofScene){proofScene.Release();Destroy(proofScene);}
                proofSurface.Release();Destroy(proofSurface);
                proofScene=proofSurface=null;instruments=null;underlay=null;
            }
        }
        void Check(bool value,string name)
        {
            assertions++;
            failed|=!value;
            if(!value&&scripted)deadline=Mathf.Min(deadline,Time.realtimeSinceStartup+18);
            File.AppendAllText(Path.Combine(report,"offline.log"),(value?"PASS ":"FAIL ")+name+" frame="+Time.frameCount+" tick="+Game?.View?.tick+"\n");
        }
        IEnumerator Picture(string label,float delay=.45f)
        {
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var image=CaptureFrame();
            if(!image){Check(false,label+" missing render target");yield break;}
            float low=1,high=0;
            int white=0,magenta=0,mid=0,floorLit=0;
            for(int z=1;z<72;z++)for(int x=1;x<128;x++)
            {
                Color c=image.GetPixel(x*image.width/128,z*image.height/72);
                float l=c.grayscale;
                if(x>32&&x<96&&z>25&&z<61)
                {
                    mid++;if(l>.27f)floorLit++;
                }
                low=Mathf.Min(l,low);high=Mathf.Max(l,high);
                if(c.r>.981f&&c.g>.979f&&c.b>.963f)white++;
                if(c.r>.695f&&c.b>.67f&&c.g<.109f&&Mathf.Abs(c.r-c.b)<.18f)magenta++;
            }
            // A bad normal on a tiny plate can bloom to a large white region.
            float clipped=white/(127f*71);
            File.AppendAllText(Path.Combine(report,"frames.csv"),FormattableString.Invariant(
                $"{label},{image.width},{image.height},{low:F4},{high:F4},{clipped:F6}\n"));
            Check(high-low>.16f&&clipped<.024f&&magenta<31,label+" error-color="+magenta+" frame contrast="+(high-low).ToString("0.00")+" white="+clipped.ToString("0.0000"));
            if(label=="6-feature"||label=="line-owned"||label=="line-pump")
                Check(floorLit>.33f*mid,label+" illuminated winter floor "+floorLit+"/"+mid);
            File.WriteAllBytes(Path.Combine(report,label+".png"),image.EncodeToPNG());
            Destroy(image);
            foreach(var t in ui.Base.GetComponentsInChildren<TextMeshProUGUI>())
                if(t.isTextTruncated)File.AppendAllText(Path.Combine(report,"clipping.txt"),label+"  "+t.text+"  "+t.rectTransform.rect.size+"\n");
        }
        // A test-only frame between captures. Exercise the actual order
        // marker and the same uGUI elements used by the desktop tray.
        IEnumerator VerifyOverlays()
        {
            // The preceding screenshot may just have finished rendering. Schedule
            // our one-frame test mesh before the *next* camera render.
            yield return null;
            var parent=ui.In(ui.Base);
            var strip=ui.Area("色彩与前后顺序检查",W*.5f-48,H*.5f-12,96,24);
            ui.In(strip);
            Color32[] reference={Palette.Deck,Palette.Mint,Palette.Text};
            for(int i=0;i<3;i++)ui.Fill(i*32,0,32,24,reference[i]);
            ui.In(parent);
            Vector2 mid=ui.UIToScreen(new Vector2(W*.5f,H*.5f));
            Vector2 centre=Rig.Ground(mid);
            using(var mark=new Signals(mainCamera,true))
            {
                mark.Tile(new Vector3(centre.x,.025f,centre.y),Rig.UnitsPerPixel*ui.Scale*153,Color.red);
                mark.Paint();
                yield return new WaitForEndOfFrame();
                var image=CaptureFrame();
                if(image)
                {
                    var pixels=image.GetPixels32();
                    int max=0;
                    Color32 Sample(float d)=>pixels[Mathf.RoundToInt(mid.y)*image.width+Mathf.RoundToInt(mid.x+d*ui.Scale)];
                    string rgb="";
                    for(int i=0;i<3;i++)
                    {
                        Color32 c=Sample((i-1)*32),q=reference[i];
                        max=Mathf.Max(max,Mathf.Abs(q.r-c.r),Mathf.Abs(q.g-c.g),Mathf.Abs(q.b-c.b));
                        rgb+=" "+c.r+","+c.g+","+c.b;
                    }
                    var border=Sample(65);
                    Check(border.r>135&&border.r>border.g+70&&border.r>border.b+70,
                        "order marker visible beside readout "+border.r+","+border.g+","+border.b);
                    Check(max<=12,"HUD above marker and RGB fidelity"+rgb+" largest error "+max);
                    Destroy(image);
                }
                else Check(false,"overlay capture available");
            }
            BridgeUI.Drop(strip);
            yield return null;
        }
        IEnumerator ValidateBuild()
        {
            File.WriteAllText(Path.Combine(report,"offline.log"),Application.version+"  "+Application.unityVersion+"  "+Screen.width+"x"+Screen.height+
                "  "+SystemInfo.graphicsDeviceName+"\n"+
                "BUILD rules="+World.RulesVersion+" wire="+Tide.Net.Online.Version+" development="+Debug.isDebugBuild+"\n");
            if(LaunchHarbor(Environment.GetCommandLineArgs()))
            {
                // Each shortcut now stops at country selection. Exercise the same button as a player.
                var scenario=briefing;
                var lineupDraft=DraftGame();
                Check(!Session&&ScreenPage==Page.Council&&lineupDraft.seats.Length==2&&
                    lineupDraft.seats[0].team!=lineupDraft.seats[1].team&&lineupDraft.Validate()=="",
                    "country selection before "+scenario);
                yield return Picture("00-deployment",.09f);
                yield return PressUI("开始对局");
                yield return new WaitUntil(()=>!stagingHarbor);
                Check(ScreenPage==Page.Board&&Game!=null&&!Game.Network&&Game.Map.id==lineupDraft.map&&
                    Game.View.players[0].faction==lineupDraft.seats[0].faction&&
                    Game.View.players[1].faction==lineupDraft.seats[1].faction&&Game.View.players[1].ai==lineupDraft.seats[1].ai,
                    "locked lineup and handover for "+scenario);
                var groups=Command?.Groups;
                if(scenario==Brief.Harbor)
                {
                    Check(Game?.Harbor==true&&Game.View.tick>=1296,"salt harbour entry after deployment");
                    string lineup=groups==null?"unavailable":groups[0].Count+"/"+groups[1].Count+"/"+groups[2].Count;
                    // The paid seed-42 handover has four guards and two lancers south of the ramp.
                    // Independently check membership as well as the three totals.
                    Check(groups!=null&&groups[0].Count==13&&groups[0].Distinct().Count()==13&&
                        groups[0].All(id=>Game.View.Find(id).owner==Game.Self&&Game.View.Find(id).hp>0)&&
                        groups[1].Count==6&&groups[1].Distinct().Count()==6&&
                        groups[1].All(id=>groups[0].Contains(id)&&Game.View.Find(id).z<12.72f)&&
                        groups[1].Count(id=>Game.View.Find(id).kind==Kind.Guard)==4&&
                        groups[1].Count(id=>Game.View.Find(id).kind==Kind.Lancer)==2&&
                        groups[2].Count==3&&groups[2].Distinct().Count()==3&&
                        groups[2].All(id=>groups[0].Contains(id)&&Game.View.Find(id).kind==Kind.Scout)&&Command.Selected.Count==0,
                        "harbour control groups expected 13/6/3 got "+lineup);
                    yield return Picture("00-harbor",.84f);
                }
                else if(scenario==Brief.District && lineupDraft.seed==FrontierOpening.AirSeed)
                {
                    Check(Game?.AirRaid==true && Game.Me.faction==1 && Game.View.players[1].faction==0 &&
                        groups!=null && groups[1].Count==3 && groups[2].Count==2 && groups[3].Count==1 &&
                        groups[4].Count==2 && Command.Selected.Count==3 &&
                        Command.Selected.All(id=>Game.View.Find(id).kind==Kind.Jetpack),
                        "air shortcut selected flying rifles");
                    yield return Picture("00-air-raid",.15f);
                }
                else if(scenario==Brief.District)
                {
                    Check(Game?.District==true&&groups!=null&&groups[0].Count>=4&&groups[1].Count==1&&
                        groups[2].Count==1&&groups[3].Count>=2&&groups[4].Count>=4&&Command.Primary==groups[1][0]&&
                        CombinedArms.Count(Command.Focus.manifest)==4,"district hot groups and loaded carrier");
                    yield return Picture("00-street",.15f);
                }
                else
                {
                    Check(Game?.Column==true&&groups!=null&&groups[1].Count>=2&&groups[2].Count>=1&&
                        groups[3].Count>=1&&groups[0].Count==groups[1].Count+groups[2].Count+groups[3].Count,
                        "winter armour infantry and support");
                    yield return Picture("00-snow",.15f);
                }
                Port();
                yield return null;
            }
            Open(Page.Port);
            yield return Picture("01-home");
            Open(Page.Skirmish);
            yield return Picture("02-setup");
            yield return PressUI("选择地图");
            yield return Picture("02-maps");
            yield return PressUI(MapData.Names[7]);
            Check(!picker&&mapIndex==7,"offline direct map");
            LaunchCouncil(true);
            yield return PressUI("地图预览");
            yield return PressUI(MapData.Names[3]);
            Check(!picker&&DraftGame().map==3&&DraftGame().Validate()=="","quick direct map");
            Quick(true);
            yield return Picture("03-battle");
            yield return VerifyOverlays();
            var session=Game;
            var cmd=Command;
            Check(session.View.tick>1&&Fleet.VisibleUnits>=4,"terrain and fleet advancing");
            Check(ui.Base.GetComponentsInChildren<Glyph>().All(g=>g.canvasRenderer&&g.canvasRenderer.GetMesh()?.vertexCount>0),"glyph mesh");
            Check(cmd.Submit(new Cmd{op=Op.Build,kind=Kind.Turbine,x=16,z=10}),"energy");
            Game.Speed=4;
            yield return WaitBuilt(Kind.Turbine);
            Check(Command.Submit(new Cmd{op=Op.Build,kind=Kind.Barracks,x=11,z=16}),"establish barracks");
            yield return WaitBuilt(Kind.Barracks);
            Check(cmd.Submit(new Cmd{op=Op.Build,kind=Kind.Yard,x=11,z=6}),"yard");
            session.Speed=4;
            Rig.Seek(new Vector2(12,10),true);
            yield return WaitBuilt(Kind.Yard);
            Check(session.Me.gathered>0,"harvest");
            var yard=session.View.Renderable().FirstOrDefault(e=>e.kind==Kind.Yard&&e.owner==0);
            cmd.Select(yard.id);
            for(int i=0;i<4;i++)Check(cmd.Facility(Op.Train,Kind.Lancer),"queue "+i);
            Check(cmd.Facility(Op.Promote,Kind.None,2),"promote");
            Check(cmd.Facility(Op.Cancel,Kind.None,3),"refund");
            cmd.Order(Op.Rally,new Vector2(18,11));
            yield return Picture("04-training");
            yield return new WaitUntil(()=>session.Me.produced>1);
            cmd.Troops(false);cmd.Group(0,true);
            cmd.Order(Op.AttackMove,new Vector2(51,51));
            Rig.Seek(new Vector2(16,15),true);
            yield return Picture("05-march");
            Check(cmd.Selected.Count>=5&&cmd.Groups[0].Count==cmd.Selected.Count,"formation");
            Open(Page.Pause);yield return Picture("06-pause");
            Open(Page.Settings);
            Check(ui.Base.GetComponentsInChildren<UnityEngine.UI.Button>().All(b=>
                b.targetGraphic.canvasRenderer.GetColor()==b.colors.normalColor),"no white tint on first menu frame");
            yield return Picture("07-settings");
            if(!Application.isMobilePlatform)
            {
                yield return PressUI("自动适配");
                yield return Picture("07-resolutions");
                yield return PressUI("返回");
                yield return PressUI("视角与操作");
                yield return Picture("07-controls");
                yield return PressUI("键鼠绑定");
                yield return Picture("07-keys");
            }
            yield return PressUI("声音");
            yield return Picture("07-audio");
            Open(Page.FieldGuide);yield return Picture("08-guide");
            Open(Page.Board);
            cmd.Submit(new Cmd{op=Op.Surrender});
            yield return Picture("09-result");
            Check(ScreenPage==Page.Result&&Game.View.winner==1,"surrender result");
            var replay=new ReplayPlayer(JsonUtility.FromJson<ReplayData>(JsonUtility.ToJson(Game.Simulation.Replay())));
            while(replay.Step()){}
            Check(replay.Verified,"replay verified");
            Restart();yield return null;
            Check(Game.Commands==0&&Game.Me.buildings==2,"restart");
            StartBenchmark(1000,0);
            yield return Picture("10-benchmark",.64f);
            Check(Fleet.VisibleUnits>500&&Game.View.players.Length==8,"independent benchmark frame");
            string outcome=(failed?"FAIL":"PASS")+" total="+assertions;
            File.AppendAllText(Path.Combine(report,"offline.log"),outcome+"\n");
            Debug.Log("[TIDE-RESULT] "+outcome);
            checking=false;yield return ExitCheck(failed?2:0);
        }
    }
}
#endif
