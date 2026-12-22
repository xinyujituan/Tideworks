#if TIDE_PUBLIC
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Tide.Client;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using static Tide.Client.Palette;

namespace Starport
{
    public sealed partial class StarportApp
    {
        [Serializable] sealed class ReleaseFile
        {
            public string version="",rules="",wire="",url="",sha256="";
            public int code=0;
            public long bytes=0;
        }
        [Serializable] sealed class ReleaseList
        {
            public int schema=0;
            public ReleaseFile windows=null,android=null;
        }
        enum UpdateStep { Checking, Downloading, Verifying, Installing, Retry, Current }
        Crossing pendingPass;
        SessionTransport versionRequest;
        ReleaseFile updateFile;
        bool versionReady;
        UpdateStep updateStep;
        UnityWebRequest download;
        Task<bool> verifying;
        string packagePath,updateStatus;
        int attempts;
        float lastProgress,refreshAt,retryAt;
        ulong received;
        TextMeshProUGUI updateProgress;
        RectTransform updateBar;
#if TIDE_UPDATE_QA
        const string ReleaseOrigin="http://127.0.0.1:58683";
#else
        static string ReleaseOrigin=>ClientOptions.DefaultLobby;
#endif
        void RequestRelease()
        {
            if(versionRequest!=null||download!=null||verifying!=null)return;
            updateFile=null;
            retryAt=0;
            versionRequest=new SessionTransport(ReleaseOrigin,
                "/client-version.json?t="+DateTime.UtcNow.Ticks,null,"",8192,12);
            SetUpdate(UpdateStep.Checking,"正在获取最新版本信息…");
        }

        static bool ValidFile(ReleaseFile f)
        {
            const string number=@"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z";
            if(f==null||f.bytes<=0||f.bytes>int.MaxValue||
                !Regex.IsMatch(f.version??"",number)||!Regex.IsMatch(f.rules??"",number)||
                !Regex.IsMatch(f.wire??"",number)||!Regex.IsMatch(f.sha256??"",@"\A[a-f0-9]{64}\z"))return false;
#if UNITY_ANDROID
            if(f.code<=0)return false;
            string name="Tideworks-Android-arm64-"+f.version+"-"+f.code+".apk";
#else
            if(f.code!=0)return false;
            string name="Tideworks-Win64-"+f.version+".zip";
#endif
            return f.url=="https://updates.invalid/releases/"+f.version+"/"+f.sha256.Substring(0,20)+"/"+name;
        }

        void SetUpdate(UpdateStep step,string status)
        {
            updateStep=step;
            updateStatus=status;
#if TIDE_UPDATE_QA
            Debug.Log("TideUpdate "+Application.version+" "+step+" "+status);
#endif
            ReleaseScreen();
        }
        void RetryUpdate(string status,bool auto=false)
        {
            retryAt=auto&&attempts++<2?Time.realtimeSinceStartup+3:0;
            SetUpdate(UpdateStep.Retry,status);
        }
        void StopUpdating()
        {
            versionRequest?.Dispose();
            download?.Dispose();
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            updater?.Dispose();
#endif
        }
        void PollRelease()
        {
            if(ui.Changed)ReleaseScreen();
            try
            {
                switch(updateStep)
                {
                    case UpdateStep.Checking:
                        if(versionRequest!=null&&versionRequest.Complete())ReadRelease();
                        break;
                    case UpdateStep.Downloading: PollDownload();break;
                    case UpdateStep.Verifying:
                        if(verifying.IsCompleted)
                        {
                            var check=verifying;
                            verifying=null;
                            if(check.Status!=TaskStatus.RanToCompletion||!check.Result)
                            {
                                if(check.IsFaulted)Debug.LogWarning(check.Exception.GetBaseException().GetType().Name);
                                File.Delete(packagePath);
                                RetryUpdate("文件校验失败，已丢弃不完整的更新包。",true);
                            }
                            else InstallUpdate();
                        }
                        break;
                    case UpdateStep.Installing: PollInstall();break;
                    case UpdateStep.Retry:
                        if(retryAt>0&&Time.realtimeSinceStartup>=retryAt)RequestRelease();
                        break;
                }
            }
            catch(Exception ex)
            {
                Debug.LogWarning("Update "+updateStep+" "+ex.GetType().Name);
                versionRequest?.Dispose();versionRequest=null;
                download?.Dispose();download=null;
                RetryUpdate("更新未完成，请检查存储空间与安装权限。");
            }
        }

        void ReadRelease()
        {
            var list=versionRequest.Status==200?versionRequest.Read<ReleaseList>():null;
            versionRequest.Dispose();
            versionRequest=null;
#if UNITY_ANDROID
            var f=list?.android;
#else
            var f=list?.windows;
#endif
            if(list?.schema!=1||!ValidFile(f)||!Version.TryParse(Application.version,out var local))
            {RetryUpdate("无法验证版本信息，请检查网络。",true);return;}
            int comparison=new Version(f.version).CompareTo(local);
            int localCode=0;
#if UNITY_ANDROID && !UNITY_EDITOR
            using(var installer=new AndroidJavaClass(InstallerClass))
                localCode=installer.CallStatic<int>("versionCode");
#endif
            if(comparison==0&&f.code==localCode&&f.rules==Tide.Sim.World.RulesVersion&&f.wire==Tide.Net.Online.Version)
            {
                updateStep=UpdateStep.Current;
                versionReady=true;
#if TIDE_UPDATE_QA
                Debug.Log("TideUpdate "+Application.version+" Current "+localCode);
#endif
                var pass=pendingPass;
                pendingPass=null;
                ContinueLogin(pass);
                return;
            }
            if(comparison<0 || (localCode==0 ? comparison==0 : f.code<=localCode))
            {RetryUpdate("发布版本尚未同步，请稍后重试。");return;}
            updateFile=f;
#if UNITY_EDITOR
            RetryUpdate("请在独立客户端中验证更新。");
#else
            BeginDownload();
#endif
        }

        void BeginDownload()
        {
            string cache=Application.temporaryCachePath;
#if UNITY_ANDROID && !UNITY_EDITOR
            using(var installer=new AndroidJavaClass(InstallerClass))
                cache=installer.CallStatic<string>("privateCache");
#endif
            packagePath=Path.Combine(cache,"tide-"+updateFile.sha256+".download");
            if(File.Exists(packagePath)&&new FileInfo(packagePath).Length==updateFile.bytes)
            {VerifyPackage();return;}
            var source=updateFile.url;
#if TIDE_UPDATE_QA
            source=ReleaseOrigin+new Uri(source).AbsolutePath;
#endif
            download=new UnityWebRequest(source,"GET"){redirectLimit=0,timeout=1800};
            download.downloadHandler=new DownloadHandlerFile(packagePath){removeFileOnAbort=true};
            received=0;
            lastProgress=Time.realtimeSinceStartup;
            refreshAt=0;
            download.SendWebRequest();
            SetUpdate(UpdateStep.Downloading,"更新完成前请保持游戏打开。");
        }

        void PollDownload()
        {
            float now=Time.realtimeSinceStartup;
            ulong n=download.downloadedBytes;
            if(n!=received){received=n;lastProgress=now;}
            if(n>(ulong)updateFile.bytes||now-lastProgress>45)
                download.Abort();
            else if(!download.isDone)
            {
                if(now<refreshAt)return;
                refreshAt=now+.2f;
                float ratio=(float)n/updateFile.bytes;
                updateBar.sizeDelta=new Vector2(FormWidth*ratio,6);
                updateProgress.text=$"{n/1000000f:0.0} / {updateFile.bytes/1000000f:0.0} MB     {Mathf.FloorToInt(100*ratio)}%";
                return;
            }
            bool ok=download.result==UnityWebRequest.Result.Success&&download.responseCode==200&&n==(ulong)updateFile.bytes;
            download.Dispose();download=null;
            if(!ok)
            {
                File.Delete(packagePath);
                RetryUpdate("下载中断，请检查网络和剩余空间。",true);
                return;
            }
            VerifyPackage();
        }
        void VerifyPackage()
        {
            string path=packagePath,expected=updateFile.sha256;
            long size=updateFile.bytes;
            verifying=Task.Run(()=>{
                using var input=File.OpenRead(path);
                using var sha=SHA256.Create();
                return input.Length==size&&BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant()==expected;
            });
            SetUpdate(UpdateStep.Verifying,"正在核对安装包大小和 SHA-256…");
        }

        void ReleaseScreen()
        {
            ui.Measure(1,options.avoidFold);
            ui.TextSize=1;ui.Reset();loader=blocker=null;Backdrop();
            float x=FormX,w=FormWidth,y=(H-500)*.5f;
            Brand(x,y);y+=154;
            string title=updateStep switch {
                UpdateStep.Downloading=>"正在下载更新",UpdateStep.Verifying=>"正在校验更新",
                UpdateStep.Installing=>"正在安装更新",UpdateStep.Retry=>"更新未完成",_=>"正在检查版本"};
            Heading(updateFile==null?Badge.Dish:Badge.Launch,title,x,y,w);
            Label("当前版本  "+Application.version+(updateFile!=null?"     最新版本  "+updateFile.version:""),x,y+54,w,38,18,Silver);
            Label(updateStatus,x,y+100,w,40,17,White);
            if(updateStep==UpdateStep.Downloading)
            {
                updateProgress=Label("",x,y+155,w,36,18,Amber);
                ui.Fill(x,y+206,w,6,Steel);
                updateBar=ui.Fill(x,y+206,0,6,Amber).rectTransform;
                refreshAt=0;
            }
            if(updateStep==UpdateStep.Retry)
            {
                if(retryAt>0)Label("稍后自动重试…",x,y+143,w,36,16,Quiet);
                ActionButton("Retry","重试",x,y+194,w,64,()=>{attempts=0;RequestRelease();},Amber,Night,20,Sign.Refresh,true,Badge.Retry);
            }
            if(updateStep!=UpdateStep.Installing)
                ActionButton("Quit","退出游戏",x,y+276,w,56,Quit,Steel,White,18,Sign.Close);
        }
    }
}
#endif
