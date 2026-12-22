using System;
using System.IO;
using System.Text;
using Tide.Client;
using Tide.Net;
using UnityEngine;

namespace Tide.Client
{
    internal static partial class SessionVault
    {
        // Offline practice is bound to a remembered device session that previously
        // launched this game online. It grants no API or multiplayer access.
        [Serializable] sealed class Permit
        {
            public long issued;
            public string player,title;
        }
        const long PracticeSeconds=7*86400L;
        static string PracticePath=>Path.Combine(SessionFolder,"starport-practice.v1");
        static void ClearPractice()
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            EraseDevice(PracticeSlot);
#else
            try{if(File.Exists(PracticePath))File.Delete(PracticePath);}catch(Exception){}
#endif
        }
        internal static void ClearPractice(string origin,string token)
        {
            if(SessionLink.ValidToken(token)&&Read(origin)==token)ClearPractice();
        }
        internal static bool Practice(string origin,string token,ref string player,bool write,out long expires)
        {
            expires=0;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || ((UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR)
            if(!SessionLink.ValidToken(token)||Read(origin)!=token)return false;
            string key="Starport.Offline.1\n"+origin+"\n"+token;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            string file=PracticePath,temp=null;
#endif
            try
            {
                var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if(write)
                {
                    if(string.IsNullOrWhiteSpace(player))return false;
                    var p=new Permit{issued=now,player=player,title=Starport.Titles.Tide};
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
                    return WriteDevice(PracticeSlot,key,Encoding.UTF8.GetBytes(JsonUtility.ToJson(p)));
#else
                    var bytes=Seal(Encoding.UTF8.GetBytes(JsonUtility.ToJson(p)),key,true);
                    if(bytes==null)return false;
                    temp=file+"."+Guid.NewGuid().ToString("N");
                    File.WriteAllBytes(temp,bytes);
                    if(File.Exists(file))File.Replace(temp,file,null);
                    else File.Move(temp,file);
                    return true;
#endif
                }
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
                byte[] data=ReadDevice(PracticeSlot,key);
#else
                if(!File.Exists(file)||new FileInfo(file).Length>8192)return false;
                byte[] data=Seal(File.ReadAllBytes(file),key,false);
#endif
                if(data==null)return false;
                Permit saved;
                try { saved=JsonUtility.FromJson<Permit>(Encoding.UTF8.GetString(data)); }
                finally { Array.Clear(data,0,data.Length); }
                if(saved==null||saved.title!=Starport.Titles.Tide||string.IsNullOrWhiteSpace(saved.player)||
                    saved.issued<=0||saved.issued>now)return false;
                expires=saved.issued+PracticeSeconds;
                // Only the isolated expiry check moves time forwards, on read.
                // The system clock, creation time and normal profile are unchanged.
                if(ProfileExpiryCheck)now+=PracticeSeconds+1;
                if(now>=expires)return false;
                player=saved.player;
                return true;
            }
            catch(Exception){return false;}
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            finally { try{if(temp!=null&&File.Exists(temp))File.Delete(temp);}catch(Exception){} }
#endif
#else
            return false;
#endif
        }
    }
    internal sealed partial class SessionLink
    {
        internal bool Practice(ref string player,bool save,out long expires)
        {
            expires=0;
            return CanPersist&&Stored&&SessionVault.Practice(Origin,token,ref player,save,out expires);
        }
        internal void RemovePractice()
        {
            if(CanPersist&&Stored)SessionVault.ClearPractice(Origin,token);
        }
        internal void UnbindTitle()
        {
            lobby?.Dispose();lobby=null;
            waiting=current=null;
            recheck=Browse=false;
            nextIdentity=nextLookup=nextRoom=0;
            Room=null;ResetMatch();
            Reply=null;Received=null;Displayed=null;LocalProgress=null;Message=null;OrderRefused=null;
        }
        internal void SuspendTitle()
        {
            lobby?.Dispose();lobby=null;
            waiting=current=null;
            recheck=Browse=false;
            Room=null;ResetMatch();
            nextIdentity=nextRoom=nextLookup=0;
        }
    }
}

namespace Starport
{
    public sealed partial class StarportApp
    {
        string permitLabel="",permitProblem="";
        void RememberLocal()
        {
            if(!link.Stored)return;
            string player=link.Player.id;link.Practice(ref player,true,out _);
        }
        bool LocalValid()
        {
            string player="";
            if(!link.Practice(ref player,false,out long expires))
            {
                permitProblem=expires>0?"离线许可已过期，请联网进入游戏":"暂无离线许可，请先联网进入游戏";
                return false;
            }
            if(localOnly&&localProfile?.id!=player)
            {
                permitProblem="本机账号已变化，请重新登录";
                return false;
            }
            permitLabel="有效至 "+DateTimeOffset.FromUnixTimeSeconds(expires).LocalDateTime.ToString("MM.dd HH:mm");
            localProfile=new Profile{id=player,name="本机玩家"};
            return true;
        }
        bool OpenLocal()
        {
            if(!LocalValid())return false;
            if(localOnly)
            {
                Status("服务器暂时无法连接，可继续离线练习",true);
                return true;
            }
            localOnly=true;
            Transfer();
            return true;
        }
    }
}
