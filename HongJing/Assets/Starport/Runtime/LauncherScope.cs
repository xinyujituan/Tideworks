using System;
using System.IO;
using UnityEngine;

#if !TIDE_PUBLIC
namespace Starport
{
    // No file path is accepted from the command line. An isolated, disposable
    // Windows suite owns this fixed subdirectory under the OS temporary root.
    // A disposable profile belongs to the current player process. It must
    // survive the scene round-trip without changing normal editor sessions.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class LauncherScope
    {
        internal static string Home {get;private set;}
        internal static string Phase {get;private set;}
        internal static string Group {get;private set;}
        internal static string Origin {get;private set;}
        internal static bool Active=>Home!=null;
        internal static bool Offline=>Phase=="no-license"||Phase=="expired"||Phase=="offline"||
            Phase=="reconnect"||Phase=="offline-exit"||Phase=="no-identity";
        internal static bool Begin(string[] flags,string origin,Guid id,int option)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if(option<0||option+1>=flags.Length)return false;
            string phase=flags[option+1];
            switch(phase)
            {
                case "temporary":case "keep":case "no-license":case "activate":case "expired":
                case "offline":case "reconnect":case "after-exit":case "displace":case "revoked":
                case "reissue":case "offline-exit":case "no-identity":case "before-ban":case "banned":break;
                default:return false;
            }
            if(!Guid.TryParseExact(Environment.GetEnvironmentVariable("TIDE_QA_STARPORT"),"N",out Guid group)||
                group==Guid.Empty||id==Guid.Empty||id==group)return false;
            string key=group.ToString("N");
            if(Active)return key==Group&&Phase==phase&&Origin==origin;
            try
            {
                string temp=Path.GetFullPath(Path.GetTempPath());
                string folder=Path.Combine(temp,"TideStarport-QA-"+key);
                var directory=new DirectoryInfo(folder);
                if(!directory.Exists||(directory.Attributes&FileAttributes.ReparsePoint)!=0)return false;
                var lease=new FileInfo(Path.Combine(folder,"run.check"));
                if(!lease.Exists||lease.Length>256||(lease.Attributes&FileAttributes.ReparsePoint)!=0)return false;
                if(File.ReadAllText(lease.FullName)!=key+"|"+id.ToString("N")+"|"+phase+"|"+origin)return false;
                foreach(var file in directory.GetFiles())
                    if((file.Attributes&FileAttributes.ReparsePoint)!=0)return false;
                Home=folder;Phase=phase;Group=key;Origin=origin;
                return true;
            }
            catch(Exception){return false;}
#else
            return false;
#endif
        }
    }
}

#endif
namespace Tide.Client
{
    internal static partial class SessionVault
    {
#if TIDE_PUBLIC
        static string SessionFolder=>Application.persistentDataPath;
        internal static bool CanPersist(bool check,string origin)=>Supported&&!check;
        static bool ProfileExpiryCheck=>false;
#else
        static string SessionFolder=>Starport.LauncherScope.Active ? Starport.LauncherScope.Home : Application.persistentDataPath;
        internal static bool CanPersist(bool check,string origin) => Supported &&
            (check?Starport.LauncherScope.Active && Starport.LauncherScope.Origin==origin:!Starport.LauncherScope.Active);
        static bool ProfileExpiryCheck=>Starport.LauncherScope.Active && Starport.LauncherScope.Phase=="expired";
#endif
    }
}
