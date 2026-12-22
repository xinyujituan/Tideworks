#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEngine;
using Tide.Sim;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Record only this game's URP output and main mixer. No desktop, microphone,
        // real account, live network room, or operating-system input is accessed.
        const int MovieHz=30;
        bool capturing;
        [Serializable] sealed class ReelInfo
        {
            public string version,rule,map,player,quality;
            public int width,height,fps,frames,fromTick,toTick,firstKill=-1,audioHz,channels,orders;
            public long samples;
            public float peak;
            public bool clean;
        }
        IEnumerator PlayHarbor()
        {
            yield return PressUI("盐港反击");
            yield return PressUI("开始对局");
            yield return new WaitUntil(()=>!stagingHarbor);
            Check(Game!=null&&Game.Harbor&&Game.View.tick>1200&&Game.View.players[1].ai==2,"harbor scenario launches with AI");
            if(Game==null||!Game.Harbor)yield break;
            Check(Command.Groups[0].Count>6&&Game.Me.spent>800&&Game.Me.produced>4&&Owned(Kind.Yard).id>0,"paid opening and live formation");
            Check(Command.Groups[1].Count>=2&&Command.Groups[2].Count>=1&&
                Command.Groups[1].All(id=>Command.Groups[0].Contains(id)&&Game.View.Find(id).kind!=Kind.Scout)&&
                Command.Groups[2].All(id=>Command.Groups[0].Contains(id)&&Game.View.Find(id).kind==Kind.Scout),
                "reserve and scout groups are subsets of the army");
            int tick=Game.View.tick;
            yield return new WaitUntil(()=>Game.View.tick>=tick+27);
            yield return Picture("07-harbor",.034f);
            Command.Group(0,false);
            Command.Order(Op.AttackMove,new Vector2(23,27));
            Check(Game.Commands==1&&Game.Me.lastSeq==1&&Command.IsArmy,"player takes control at fresh sequence");
            yield return new WaitUntil(()=>Game.View.tick>=tick+66);
            yield return Picture("08-harbor-orders",.037f);
            Check(Game.Me.kills+Game.Me.losses>0&&Game.Me.gathered>0,"visible battle and working economy");
            Check(StoreLocal(true),"save hot start");
            string path=activeSave;
            var loaded=WatchFiles.Load(path);
            Check(loaded.header.harbor&&loaded.world.StateHash()==Game.Simulation.StateHash()&&
                loaded.world.View(0).players[1].ai==2,"harbor checkpoint restores AI and player");
            Command.Submit(new Cmd{op=Op.Surrender});
            yield return null;
            var replay=new ReplayPlayer(Game.Simulation.Replay());
            while(replay.Step()){}
            Check(replay.Verified&&replay.World.Winner==1,"opening and player orders verify");
            yield return PressUI("再来一局");
            yield return new WaitUntil(()=>!stagingHarbor);
            Check(Game!=null&&Game.Harbor&&Game.Commands==0&&Game.Me.lastSeq==0&&Game.View.tick>=1290&&
                Game.View.tick<tick+25,"replay scenario from handover");
            RetireSave();Port();
        }
        IEnumerator CaptureReel()
        {
            var args=Environment.GetCommandLineArgs();
            int story=ReadInt(args,"-tideFilmStory",0,0,Campaign.Count);
            int offset=ReadInt(args,"-tideFilmTick",0,0,24000);
            bool deck=Array.IndexOf(args,"-tideDeck")>=0;
            int seconds=ReadInt(args,"-tideReel",12,4,deck?28:22);
            int frames=seconds*MovieHz;
            bool clean=Array.IndexOf(args,"-tideClear")>=0;
            bool column=Array.IndexOf(args,"-tideColumn")>=0;
            bool district=deck||Array.IndexOf(args,"-tideDistrict")>=0;
            bool convoy=Array.IndexOf(args,"-tideConvoy")>=0;
            bool raid=deck||Array.IndexOf(args,"-tideRaid")>=0;
            FlightStage observed=FlightStage.None;
            int apronFrame=-1,readyFrame=-1;
            var follow=new Vector2(65,69);
            if(!proofSurface||Screen.width>1920||Screen.height>1080)
            {Check(false,"capture target unavailable");yield break;}
            var stamp=new ReelInfo{version=Application.version,rule=World.RulesVersion,player=SystemInfo.graphicsDeviceName,
                width=Screen.width,height=Screen.height,quality=Options.quality==1?"detail":"low",fps=MovieHz,clean=clean,
                audioHz=AudioSettings.outputSampleRate,channels=AudioSettings.speakerMode==AudioSpeakerMode.Mono?1:2};
            var old=Time.captureFramerate;
            Time.captureFramerate=MovieHz;
            capturing=true;
            bool audio=AudioRenderer.Start();
            var tex=new Texture2D(stamp.width,stamp.height,TextureFormat.RGB24,false,false);
            var rgb=new byte[stamp.width*stamp.height*3];
            float[] buffer=null;byte[] bytes=null;
            int Drain(Stream output)
            {
                if(!audio)return 0;
                int n=AudioRenderer.GetSampleCountForCaptureFrame()*stamp.channels;
                if(n<=0||n>stamp.audioHz*4)return 0;
                using(var mix=new NativeArray<float>(n,Allocator.Temp,NativeArrayOptions.UninitializedMemory))
                {
                    if(!AudioRenderer.Render(mix))return 0;
                    if(output==null)return n;
                    if(buffer==null||buffer.Length!=n){buffer=new float[n];bytes=new byte[n*4];}
                    mix.CopyTo(buffer);
                    for(int j=0;j<n;j++)stamp.peak=Mathf.Max(Mathf.Abs(buffer[j]),stamp.peak);
                    Buffer.BlockCopy(buffer,0,bytes,0,bytes.Length);
                    output.Write(bytes,0,bytes.Length);stamp.samples+=n;
                    return n;
                }
            }
            try
            {
                if(story>0)
                {
                    var line=Resources.Load<TextAsset>("Tide/CoastLessons").text.Split('\n')[story-1];
                    var tape=JsonUtility.FromJson<ReplayData>(line);
                    if(tape.config.mission!=story||tape.tick<=offset+seconds*World.Hz)
                        throw new InvalidDataException("Recording outside lesson");
                    var battle=new Battle(tape,!clean);
                    while(battle.Simulation.Tick<offset && battle.Player.Step()){}
                    battle.RestoreReplay(battle.Player,clean?-1:0);
                    Begin(battle);
                    followLesson=false;
                    still=false;
                }
                else if(convoy)
                {
                    Begin(new Battle(FrontierOpening.Config()));
                    Rig.SetSize(4.5f,true);
                    Rig.Seek(new Vector2(33.5f,42.7f),true);
                }
                else
                {
                    yield return PressUI(district?"街区突围":column?"雪镇突击":"盐港反击");
                    if(raid)
                    {
                        yield return PressUI(Catalog.Factions[side]);
                        yield return PressUI("美国");
                        yield return PressUI("确认选择");
                        yield return PressUI("空中突袭");
                    }
                    yield return PressUI("开始对局");
                    while(stagingHarbor){yield return null;Drain(null);}
                    if(Game==null||!(district?Game.District:column?Game.Column:Game.Harbor)){Check(false,"opening ready");yield break;}
                }
                if(raid)
                {
                    Check(Game.AirRaid && Game.Me.faction==1 && Command.Groups[1].Count==3 &&
                          Command.Groups[3].Count==1 && Command.Groups[4].Count==2,"air assault handover");
                    if(deck)Command.Group(3,false);
                    follow=deck?new Vector2(65,69):Rig.Above(77.25f,78.6f,2.78f);
                }
                if(clean)ToggleHud();
                Game.Paused=true;
                for(int i=0;i<14;i++){yield return new WaitForEndOfFrame();Drain(null);}
                Game.Paused=false;
                stamp.fromTick=Game.View.tick;stamp.map=Game.Map.name;
                int casualties=Game.Me.kills+Game.Me.losses;
                using(var file=new FileStream(Path.Combine(report,"tide.rgb"),FileMode.CreateNew,FileAccess.Write,FileShare.Read,1048576))
                using(var soundtrack=File.Create(Path.Combine(report,"tide.f32")))
                using(var csv=File.CreateText(Path.Combine(report,"reel.csv")))
                {
                    csv.WriteLine("frame,tick,units,buildings,kills,losses,orders,x,z,lens,samples");
                    var finish=new WaitForEndOfFrame();
                    for(int i=0;i<frames;i++)
                    {
                        bool deckStill=false;
                        float secs=i/(float)MovieHz;
                        float approach=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.54f,5.4f,secs));
                        float returnToPort=Mathf.SmoothStep(0,1,Mathf.InverseLerp(7.8f,11.2f,secs));
                        float progress=approach-returnToPort;
                        if(story>0)
                        {
                            // Follow a unit in an unaltered winning replay at native speed.
                            int tracked=story switch { 1=>3, 2=>1, 9=>5, 10=>17, 18=>25, _=>0 };
                            var hero=Game.View.Find(tracked);
                            float t=Mathf.SmoothStep(0f,1f,i/(float)frames);
                            bool flying=story is 10 or 18;
                            var objective=story switch {
                                10=>new Vector2(33,32), 18=>new Vector2(54,40), 9=>new Vector2(27,22),
                                5=>new Vector2(12,8), _=>new Vector2(Game.View.story.x,Game.View.story.z) };
                            var point=objective;
                            if(tracked!=0 && hero.id==tracked)
                            {
                                var here=flying?Rig.Above(hero.x,hero.z,FleetRenderer.Altitude(hero)*.86f):new Vector2(hero.x,hero.z);
                                point=Vector2.MoveTowards(here,objective,flying?1.15f:story==9?1.7f:.95f);
                            }
                            if(i==0)follow=point;
                            if(tracked==0||flying||hero.id==tracked)
                                follow=Vector2.Lerp(follow,point,flying?.48f:.18f);
                            Rig.SetSize(!clean?6.7f:story==9?3.25f+t*.45f:flying?3.08f+t*.85f:3.65f-.72f*t,true);
                            Rig.Seek(follow,true);
                        }
                        else if(convoy)
                        {
                            float push=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.6f,4.4f,secs));
                            float pull=Mathf.SmoothStep(0,1,Mathf.InverseLerp(seconds-5f,seconds-.3f,secs));
                            float zoom=push-pull;
                            Rig.SetSize((clean?4.48f:5.7f)-zoom*(clean?1.62f:1.53f),true);
                            Rig.Seek(new Vector2(33.65f-.38f*zoom+(clean?0:.82f),42.68f+.18f*zoom-(clean?0:.72f)),true);
                        }
                        else if(raid)
                        {
                            var bomber=Owned(Kind.Tempest);
                            var pos=Rig.Above(bomber.x,bomber.z,FleetRenderer.Altitude(bomber)*.84f);
                            if(deck)
                            {
                                deckStill=observed!=bomber.flight;
                                observed=bomber.flight;
                                float cruise=Mathf.SmoothStep(0,1,bomber.altitude*.001f);
                                follow=Vector2.Lerp(follow,pos,.34f);
                                Rig.SetSize((clean?3.04f:4.78f)+cruise*(clean?.73f:.98f),true);
                                Rig.Seek(follow+(clean?Vector2.zero:new Vector2(1.1f,-.7f)),true);
                                if(apronFrame<0 && bomber.flight==FlightStage.Rearming)
                                {
                                    apronFrame=i;
                                    Command.Select(bomber.airfield);
                                }
                                if(apronFrame>=0 && readyFrame<0 && bomber.flight==FlightStage.Ready)
                                {
                                    readyFrame=i;
                                    Command.Group(3,false);
                                }
                                if(readyFrame>=0 && i==readyFrame+MovieHz/2)Command.Order(Op.AttackMove,new Vector2(90,83));
                            }
                            else
                            {
                                float turn=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.91f,4.2f,secs));
                                float widen=Mathf.SmoothStep(0,1,Mathf.InverseLerp(4.8f,8.2f,secs));
                                var lead=Vector2.Lerp(Rig.Above(77.25f,78.6f,2.78f),Rig.Above(76.8f,78.7f,1.52f),turn);
                                lead=Vector2.Lerp(lead,Rig.Above(79.2f,78.4f,1.32f),widen);
                                Rig.SetSize((clean?3.47f:5.9f)+turn*1.91f+widen*1.08f,true);
                                Rig.Seek(lead+(clean?Vector2.zero:new Vector2(1.63f,-1.19f)),true);
                                if(i==MovieHz*3)Command.Group(2,false);
                                if(i==MovieHz*3+10)Command.Order(Op.AttackMove,new Vector2(86,80));
                                if(i==MovieHz*6)Command.Group(0,false);
                                if(i==MovieHz*6+10)Command.Order(Op.AttackMove,new Vector2(84,78));
                                if(i==MovieHz*9)Command.Group(1,false);
                                if(i==MovieHz*10 && Command.IsArmy)Command.Order(Op.AttackMove,new Vector2(85,83));
                            }
                        }
                        else if(district)
                        {
                            float push=Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.23f,7.35f,secs));
                            float pull=Mathf.SmoothStep(0,1,Mathf.InverseLerp(8.57f,14.61f,secs));
                            float zoom=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.31f,2.92f,secs));
                            Rig.DistrictLens(push,zoom-.834f*pull,clean,Options.mirror);
                            if(i==21)
                            {
                                var bus=Owned(Kind.Carrier);
                                Command.Disembark(bus.id,bus.manifest);
                            }
                            if(i==57)
                            {
                                var block=Game.View.Renderable().FirstOrDefault(e=>e.kind==Kind.House&&e.x==76&&e.z==82);
                                if(Command.HasInfantry&&block.id!=0)Command.Dispatch(new Vector2(block.x,block.z),block.id);
                            }
                            if(i==MovieHz*4+9)Command.Group(0,false);
                            if(i==MovieHz*5&&Command.IsArmy)Command.Order(Op.AttackMove,new Vector2(82,82));
                            if(i==MovieHz*6+18)Command.Group(3,false);
                            if(i==MovieHz*7+10&&Command.IsArmy)Command.Order(Op.AttackMove,new Vector2(84,81));
                            if(i==MovieHz*9)Command.Cancel(true);
                            if(i==MovieHz*11+20)Command.Group(0,false);
                            if(i==MovieHz*12+16&&Command.IsArmy)Command.Order(Op.AttackMove,new Vector2(86,84));
                        }
                        else if(column)
                        {
                            float push=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.23f,3.482f,secs));
                            float pull=Mathf.SmoothStep(0,1,Mathf.InverseLerp(8.873f,12.11f,secs));
                            float focus=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.1f,5.902f,secs));
                            Rig.ColumnLens(push-.843f*pull,clean,Options.mirror,focus);
                            if(!clean)
                            {
                                if(i==18)Command.Group(1,false);
                                if(i==MovieHz+17&&Command.IsArmy)Command.Order(Op.AttackMove,new Vector2(35,35));
                                if(i==MovieHz*3+5)Command.Cancel(true);
                                if(i==MovieHz*6+23)Command.Group(2,false);
                                if(i==MovieHz*7+17&&Command.IsArmy)Command.Order(Op.AttackMove,new Vector2(33,36));
                                if(i==MovieHz*9+18)Command.Cancel(true);
                                if(i==MovieHz*10+21)Command.Group(0,false);
                            }
                        }
                        else Rig.HarborLens(progress,clean,Options.mirror);
                        if(!clean&&!column&&!district&&!convoy)
                        {
                            if(i==MovieHz*4)Command.Group(0,false);
                            if(i==MovieHz*5&&Command.IsArmy)Command.Order(Op.AttackMove,new Vector2(22,27));
                            if(i==MovieHz*6&&Command.IsArmy)Command.Order(Op.AttackMove,new Vector2(28,31),0,true);
                            if(i==MovieHz*8)Command.Cancel(true);
                            if(i==MovieHz*9&&Owned(Kind.Yard).id>0)Command.Select(Owned(Kind.Yard).id);
                            if(i==MovieHz*10&&Command.Focus.kind==Kind.Yard)Command.Facility(Op.Train,Kind.Lancer);
                        }
                        yield return finish;
                        if(stamp.firstKill<0&&casualties<Game.Me.kills+Game.Me.losses)stamp.firstKill=i;
                        var prior=RenderTexture.active;
                        try
                        {
                            RenderTexture.active=proofSurface;
                            tex.ReadPixels(new Rect(0,0,stamp.width,stamp.height),0,0,false);
                            tex.GetRawTextureData<byte>().CopyTo(rgb);
                        }
                        finally{RenderTexture.active=prior;}
                        file.Write(rgb,0,rgb.Length);
                        if(deckStill||i==0||i==stamp.firstKill||i==MovieHz*5+13||i==frames-1||raid && i%(MovieHz*2)==17)
                            File.WriteAllBytes(Path.Combine(report,"still-"+i+".png"),tex.EncodeToPNG());
                        int samples=Drain(soundtrack);
                        csv.WriteLine(FormattableString.Invariant(
                            $"{i},{Game.View.tick},{Fleet.VisibleUnits},{Fleet.VisibleBuildings},{Game.Me.kills},{Game.Me.losses},{Game.Commands},{Rig.Center.x:F2},{Rig.Center.y:F2},{Rig.Size:F3},{samples}"));
                        stamp.frames++;
                    }
                }
                stamp.toTick=Game.View.tick;stamp.orders=Game.Commands;
                File.WriteAllText(Path.Combine(report,"reel.json"),JsonUtility.ToJson(stamp,true));
                File.WriteAllText(Path.Combine(report,"opening.tide"),JsonUtility.ToJson(Game.Record??Game.Simulation.Replay()));
                Check(stamp.frames==frames&&Math.Abs(stamp.toTick-stamp.fromTick-seconds*World.Hz)<=2,"frame and tick duration");
                if(story>0)
                {
                    var check=new ReplayPlayer(Game.Record);
                    while(check.Step()){}
                    Check(check.Verified&&check.World.Winner==0,"winning campaign replay");
                }
                else if(convoy)
                {
                    Check(Game.Me.gathered>0 && Game.Me.units==6,"two original trucks delivered ore");
                    var verify=new ReplayPlayer(Game.Simulation.Replay());
                    while(verify.Step()){}
                    Check(verify.Verified,"ore and motion replay");
                }
                else Check(stamp.firstKill>=0,"engagement captured");
                if(raid)
                {
                    var verify=new ReplayPlayer(Game.Simulation.Replay());
                    while(verify.Step()){}
                    Check(verify.Verified,"air raid replay and final digest");
                }
                Check(stamp.peak<1&&stamp.peak>.001f&&Math.Abs(stamp.samples/(double)(stamp.channels*stamp.audioHz)-seconds)<.075f,
                    "synchronised game audio");
            }
            finally
            {
                if(audio)AudioRenderer.Stop();
                capturing=false;Time.captureFramerate=old;
                Destroy(tex);
            }
        }
    }
}
#endif
