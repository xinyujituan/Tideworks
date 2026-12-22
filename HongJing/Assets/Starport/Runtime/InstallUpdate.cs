#if TIDE_PUBLIC
using System;
using System.IO;
using UnityEngine;

namespace Starport
{
    public sealed partial class StarportApp
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        const string InstallerClass="org.tideworks.community.GameUpdate";
        int installState;
        void InstallUpdate()
        {
            using var installer=new AndroidJavaClass(InstallerClass);
            installer.CallStatic("install",packagePath,updateFile.version,updateFile.code);
            installState=0;
            SetUpdate(UpdateStep.Installing,"正在准备应用更新，请保持游戏打开。");
        }

        void PollInstall()
        {
            using var installer=new AndroidJavaClass(InstallerClass);
            int next=installer.CallStatic<int>("poll",Application.isFocused);
            if(next==installState)return;
            installState=next;
            switch(next)
            {
                case 1:SetUpdate(UpdateStep.Installing,"请允许此应用安装更新，返回后自动继续。");break;
                case 2:SetUpdate(UpdateStep.Installing,"正在安装，请按系统提示确认。");break;
                case 3:SetUpdate(UpdateStep.Installing,"更新成功，请重新打开游戏。");break;
                case -2:File.Delete(packagePath);RetryUpdate("安装包与当前应用不匹配，已停止安装。");break;
                case -3:RetryUpdate("需要允许此应用安装更新，请重试。");break;
                case -4:RetryUpdate("剩余空间不足，请清理空间后重试。");break;
                default:RetryUpdate("系统未完成安装。重试时会复用已下载的包。");break;
            }
        }
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
        System.Diagnostics.Process updater;
        string staging;
        void InstallUpdate()
        {
            string root=Path.GetDirectoryName(Application.dataPath);
            staging=Path.Combine(root,".tide-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            // The running helper must not lock a file being upgraded.
            string exe=Path.Combine(staging,"TideUpdate.exe");
            File.Copy(Path.Combine(root,"TideUpdate.exe"),exe);
            string args=System.Diagnostics.Process.GetCurrentProcess().Id+" "+updateFile.version+" "+
                updateFile.sha256+" "+updateFile.rules+" "+updateFile.wire+" \""+packagePath+"\"";
            updater=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,args){
                WorkingDirectory=staging,UseShellExecute=false,CreateNoWindow=true
            });
            SetUpdate(UpdateStep.Installing,"正在准备新版本，完成后游戏会自动重启。");
        }
        void PollInstall()
        {
            if(updater.HasExited)
            {
                updater.Dispose();updater=null;
                RetryUpdate("安装失败，请检查目录写入权限和可用空间。");
                return;
            }
            if(!File.Exists(Path.Combine(staging,"ready")))return;
            File.WriteAllText(Path.Combine(staging,"apply"),"");
            leaving=true;
            Application.Quit();
        }
#else
        void InstallUpdate()=>RetryUpdate("当前平台不支持自动安装。");
        void PollInstall(){}
#endif
    }
}
#endif
