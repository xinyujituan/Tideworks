using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEngine;
using TMPro;
using Tide.Sim;
using static Tide.Client.Palette;
namespace Tide.Client
{
    public sealed partial class TideGame
    {
        string progressRoot,activeSave,viewportPath;
        bool isolated,viewReturned,saveWarning;
        int lastSaveCommands,savePage,previousSaveTick;
        double nextAutosave,earliestSave,viewportDue;
        Task writing;
        Task<WatchFiles.Loaded> restoring;
        TextMeshProUGUI loadCaption;
        string localName;
        string SaveDirectory=>Path.Combine(progressRoot,"Anchorages");
        string LibraryPath=>Path.Combine(progressRoot,"Voyages");
        bool LocalMatch=>Game!=null&&!Game.Network&&!Game.Benchmark&&!Game.Spectating;
        bool Resumable=>LocalMatch&&!Game.Over&&activeSave!=null;
        static string LocalKey(string origin,string player,string match,int seat)
        {
            using(var digest=SHA256.Create())
            {
                var key=Encoding.UTF8.GetBytes(origin+"\n"+player+"\n"+match+"\n"+seat);
                return BitConverter.ToString(digest.ComputeHash(key)).Replace("-","");
            }
        }

        void InitProgress(bool testing)
        {
            isolated=testing;
            progressRoot=Application.persistentDataPath;
            if(testing)progressRoot=Path.Combine(progressRoot,"Reports","sandbox-"+Guid.NewGuid().ToString("N"));
            else if(Application.isEditor)progressRoot=Path.Combine(progressRoot,"Editor");
        }
        void TrackBattle()
        {
            activeSave=null;viewportPath=null;viewReturned=false;saveWarning=false;
            lastSaveCommands=previousSaveTick=0;
            double now=Time.realtimeSinceStartupAsDouble;
            earliestSave=now+4;nextAutosave=now+14;viewportDue=now+1;
            if(LocalMatch)
            {
                activeSave=Path.Combine(SaveDirectory,Guid.NewGuid().ToString("N")+".twv");
                return;
            }
            if(!Game.Network||Game.Over||link?.Player==null||string.IsNullOrEmpty(netMatch))return;
            string folder=progressRoot;
#if !TIDE_PUBLIC
            if(pair!=null)folder=report;
#endif
            viewportPath=Path.Combine(folder,"SeatViews",LocalKey(link.Origin,link.Player.id,netMatch,Game.Self)+".view");
            var memo=WatchFiles.ReadViewport(viewportPath);
            viewReturned=memo!=null&&memo.Restore(Command);
            if(viewReturned)Note(Game.WatchingTeam?"已恢复上次的观战镜头":"已恢复上次的镜头与编队");
        }
        void WatchProgress()
        {
            if(Game==null||Game.Over||Game.Benchmark||Game.Player!=null)return;
            if(!FinishWrite(false))return;
            double now=Time.realtimeSinceStartupAsDouble;
            if(Game.Network)
            {
                if(now>=viewportDue&&viewportPath!=null&&Game.View.tick>0)StoreViewport(false);
            }
            else if(Resumable&&!Game.Paused&&
                (now>=nextAutosave||Game.Commands!=lastSaveCommands&&now>=earliestSave))
                StoreLocal(false);
        }
        void WarnSave(Exception error)
        {
            if(saveWarning)return;
            saveWarning=true;
            bool online=Game!=null && Game.Network;
            // No account identifiers, paths, file contents or exception messages.
            Debug.LogWarning("Save "+(online?"viewport":"offline")+" "+error.GetType().Name+" "+error.HResult);
            Note(online?"镜头和编队未保存，联机对局仍在继续":"存档写入失败，请检查可用空间和存档目录权限",true);
        }
        bool FinishWrite(bool wait)
        {
            if(writing==null)return true;
            if(!wait&&!writing.IsCompleted)return false;
            try{writing.GetAwaiter().GetResult();saveWarning=false;return true;}
            catch(Exception e){WarnSave(e);return false;}
            finally{writing=null;}
        }
        bool StoreLocal(bool sync)
        {
            if(!Resumable)return false;
            if(!FinishWrite(sync)&&!sync)return false;
            double now=Time.realtimeSinceStartupAsDouble;
            earliestSave=now+5;nextAutosave=now+15;
            try
            {
                var data=Game.Simulation.Replay();
                string path=activeSave;
                var status=new ChartMemory(Command)
                {
                    slot=Path.GetFileNameWithoutExtension(path),tutorial=tutorial,lesson=lesson,
                    rules=data.simulation
                };
                writing=Task.Run(()=>WatchFiles.Save(path,status,data));
                lastSaveCommands=Game.Commands;previousSaveTick=data.tick;
                return !sync||FinishWrite(true);
            }
            catch(Exception e){WarnSave(e);return false;}
        }
        bool StoreViewport(bool sync)
        {
            if(viewportPath==null||Game==null||!Game.Network||Game.Over)return false;
            if(!FinishWrite(sync)&&!sync)return false;
            viewportDue=Time.realtimeSinceStartupAsDouble+2;
            var data=new ChartMemory(Command);
            string path=viewportPath;
            writing=Task.Run(()=>WatchFiles.WriteViewport(path,data));
            return !sync||FinishWrite(true);
        }
        void PreserveProgress()
        {
            if(campaignDirty)WriteCampaign();
            FinishWrite(true);
            if(Game==null||Game.Over)return;
            if(Game.Network)StoreViewport(true);
            else if(Resumable)StoreLocal(true);
        }
        void RetireSave()
        {
            FinishWrite(true);
            if(activeSave==null)return;
            if(File.Exists(activeSave)||File.Exists(activeSave+".prev"))
            {
                try{ File.WriteAllText(activeSave+".closed",DateTime.UtcNow.Ticks.ToString()); }
                catch(IOException e){WarnSave(e);}
                catch(UnauthorizedAccessException e){WarnSave(e);}
            }
            activeSave=null;
        }
        void SaveAndLeave()
        {
            if(StoreLocal(true))
            {
                activeSave=null;
                Port();Note("已保存进度，可从「继续作战」返回");
            }
            else
                Ask("保存失败，仍要返回吗？本次未保存的进度将丢失。",()=>{activeSave=null;Port();});
        }
        void SaveHere()
        {
            if(StoreLocal(true))Note("已保存   ·   "+Game.Map.name+"   "+TimeLabel(previousSaveTick));
            else Note("未能保存，已保留上一次的进度",true);
        }
        void BeginLoad(WatchFiles.Entry entry)
        {
            if(restoring!=null)return;
            localName=entry.header.mission==0?MapData.Names[entry.header.map]:StoryCaption(entry.header.mission);
            restoring=Task.Run(()=>WatchFiles.Load(entry.file));
            Open(Page.Resuming);
            StartCoroutine(ResumeWhenReady());
        }
        void RetryObjective()
        {
            if(!LiveStory||restoring!=null||!Game.Over)return;
            var data=Game.Simulation.ObjectiveStart();
            localName=StoryCaption(data.config.mission);
            var memory=new ChartMemory { tick=data.tick, speed=1, commands=data.actions.Length, mission=data.config.mission };
            restoring=Task.Run(()=>new WatchFiles.Loaded { config=data.config, world=World.Restore(data), header=memory });
            Open(Page.Resuming);
            StartCoroutine(ResumeWhenReady(true));
        }
        IEnumerator ResumeWhenReady(bool retry=false)
        {
            double start=Time.realtimeSinceStartupAsDouble;
            var pending=restoring;
            yield return null;
            while(!pending.IsCompleted)
            {
                if(loadCaption)loadCaption.text="正在校验指令与关键帧   ·   "+(Time.realtimeSinceStartupAsDouble-start).ToString("0.0")+" 秒";
                yield return null;
            }
            restoring=null;
            try
            {
                var loaded=pending.GetAwaiter().GetResult();
                var h=loaded.header;
                Begin(new Battle(loaded),h.tutorial);
                // Preserve both originals if corruption caused a fallback to the previous file.
                if(!retry&&!loaded.backup)activeSave=Path.Combine(SaveDirectory,h.slot+".twv");
                lesson=Mathf.Clamp(h.lesson,0,5);
                if(retry)FocusMission();
                else h.Restore(Command);
#if !TIDE_PUBLIC
                if(scripted&&checkStage=="resume")Game.Paused=true;
#endif
                lastSaveCommands=Game.Commands;
                previousSaveTick=h.tick;
                if(Game.View.events!=null)
                    foreach(var evt in Game.View.events)lastNotice=Math.Max(lastNotice,evt.id);
                Note((retry?"已返回本项目标开始时   ·   ":loaded.backup?"主存档损坏，已从上次备份恢复   ·   ":"战局已恢复   ·   ")+TimeLabel(h.tick),loaded.backup);
            }
            catch(Exception)
            {
                if(retry&&LiveStory&&Game.Over)
                {
                    Open(Page.Result);
                    Note("本次检查点校验未通过，可重新部署整关",true);
                }
                else
                {
                    if(Game!=null){activeSave=null;Port();}
                    Open(Page.Saves);
                    Note("无法读取或校验这份存档，文件已保留",true);
                }
            }
        }
        void LoadWindow()
        {
            var origin=Sheet(stagingHarbor?"接手前线":"继续作战","本地战局",628,266,null);
            CommandArt.Icon(ui.Pane,19,origin.x+35,origin.y+115,80);
            ui.Label(localName,origin.x+133,origin.y+108,385,43,23,Text,TextAlignmentOptions.MidlineLeft,true);
            loadCaption=ui.Label(stagingRaid?"掩护飞行兵突袭，轰炸机发射导弹后自动返场":stagingDistrict?"运兵车已抵达，点全部下车并驻守街角空楼":stagingColumn?"守住路口，掩护攻城车推进，清除敌方建筑":stagingHarbor?"守住盐港，摧毁敌方全部建筑":"正在准备战场…",origin.x+133,origin.y+155,445,48,17,Muted);
        }
        void SaveEntries()
        {
            var o=Sheet("继续作战","本机离线进度    /    按保存时间排列",996,636,Port);
            float x=o.x+32,y=o.y+101;
            try
            {
                var list=WatchFiles.List(SaveDirectory,out int damaged);
                int pages=Math.Max(1,(list.Count+4)/5);
                savePage=Mathf.Clamp(savePage,0,pages-1);
                if(list.Count==0)
                {
                    CommandArt.Icon(ui.Pane,23,o.x+446,o.y+149,104);
                    ui.Mid(damaged==0?"还没有未完成的战局":"未能读取本地进度，原文件已保留",x,o.y+266,932,50,24,Text,true);
                    ui.Mid("战斗中每 15 秒自动保存，也可以在暂停菜单手动保存。",x,o.y+321,932,48,17,Muted);
                    ui.Primary("快速开战",o.x+369,o.y+411,258,56,()=>LaunchCouncil(true),Mark.Play);
                    return;
                }
                for(int i=0;i<5&&i+savePage*5<list.Count;i++)
                {
                    var entry=list[i+savePage*5];
                    ChartMemory h=entry.header;
                    float top=y+i*88;
                    string when=new DateTime(h.written,DateTimeKind.Utc).ToLocalTime().ToString("yyyy.MM.dd   HH:mm:ss");
                    ui.Fill(x,top,932,79,Fade(Deck,.72f));
                    ui.Fill(x,top,3,79,entry.backup?Amber:Mint);
                    if(h.tutorial)CommandArt.Icon(ui.Pane,36,x+10,top+9,61);
                    else MapThumb(h.map,x+10,top+9,61);
                    ui.Label(MapData.Names[h.map]+"    "+TimeLabel(h.tick),x+81,top+3,335,37,21,Text,TextAlignmentOptions.MidlineLeft,true);
                    ui.Label((h.mission!=0?StoryCaption(h.mission):h.raid?"空中突袭":h.district?"街区突围":h.column?"雪镇突击":h.harbor?"盐港反击":h.tutorial?"新手引航":h.teamCount+" 席遭遇战")+"    /    "+CountryName(h.faction,h.UsesNations),x+81,top+39,331,32,16,Muted);
                    ui.Label(when,x+435,top+5,265,36,16,Text);
                    ui.Label((entry.backup?"上次备份":"规则")+"    "+h.rules,x+435,top+39,264,32,15,entry.backup?Amber:Muted);
                    ui.Primary("继续作战",x+721,top+12,193,54,()=>BeginLoad(entry),Mark.Play);
                }
                if(pages>1)
                {
                    ui.Button("上一页",x,o.y+553,161,50,savePage>0?()=>{savePage--;Open(Page.Saves);}:null,Deck,Text,Mark.Previous);
                    ui.Button("下一页",x+771,o.y+553,161,50,savePage<pages-1?()=>{savePage++;Open(Page.Saves);}:null,Deck,Text,Mark.Next);
                }
                ui.Mid((savePage+1)+" / "+pages+(damaged==0?"":"      "+damaged+" 份损坏文件已保留"),o.x+232,o.y+552,532,50,16,Muted);
            }
            catch(Exception){ ui.Mid("读取本地目录失败，请检查存档权限。",x,o.y+260,932,60,21,Danger); }
        }
    }
}
