#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace Tide.Client
{
    // Only platform session and offline practice permit, never the login password.
    // Slots are bound separately to the canonical endpoint and to the permit token.
    internal static partial class SessionVault
    {
        public const bool Supported=true;
        const int SessionSlot=0,PracticeSlot=1,MaxBytes=8192;

        public static string Read(string origin)
        {
            byte[] data=ReadDevice(SessionSlot,origin);
            if(data==null)return "";
            try
            {
                string token=Encoding.ASCII.GetString(data);
                return SessionLink.ValidToken(token)?token:"";
            }
            finally { Array.Clear(data,0,data.Length); }
        }

        public static bool Write(string origin,string token)
        {
            if(!SessionLink.ValidToken(token)||!WriteDevice(SessionSlot,origin,Encoding.ASCII.GetBytes(token)))return false;
            ClearPractice();
            return true;
        }
        public static void Clear(string origin,string token)
        {
            if(SessionLink.ValidToken(token)&&Read(origin)==token)
            {
                EraseDevice(SessionSlot);
                ClearPractice();
            }
        }
#if UNITY_ANDROID
        const string Bridge="org.tideworks.community.SessionBox";
        // JNI's byte[] maps to a signed managed array. Always release the
        // local Java references, including the current activity on rotation.
        static T WithActivity<T>(Func<AndroidJavaClass,AndroidJavaObject,T> run)
        {
            using var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity=player.GetStatic<AndroidJavaObject>("currentActivity");
            if(activity==null)return default;
            using var box=new AndroidJavaClass(Bridge);
            return run(box,activity);
        }
        static sbyte[] Signed(byte[] data)
        {
            var value=new sbyte[data.Length];
            Buffer.BlockCopy(data,0,value,0,data.Length);
            return value;
        }
#else
        [DllImport("__Internal",EntryPoint="StarportSessionLoad")]
        static extern int KeyLoad(int slot,byte[] scope,int scopeSize,[Out] byte[] output,int capacity);
        [DllImport("__Internal",EntryPoint="StarportSessionSave")]
        static extern int KeySave(int slot,byte[] scope,int scopeSize,byte[] input,int length);
        [DllImport("__Internal",EntryPoint="StarportSessionErase")]
        static extern int KeyErase(int slot);
#endif

        static void EraseDevice(int slot)
        {
            try
            {
#if UNITY_ANDROID
                WithActivity((box,host)=>box.CallStatic<bool>("remove",host,slot));
#else
                KeyErase(slot);
#endif
            }
            catch(Exception){ }
        }

        static byte[] ReadDevice(int slot,string binding)
        {
            if(string.IsNullOrWhiteSpace(binding))return null;
            var scope=Encoding.UTF8.GetBytes(binding);
            try
            {
#if UNITY_ANDROID
                var aad=Signed(scope);
                sbyte[] value=null;
                try
                {
                    value=WithActivity((box,host)=>box.CallStatic<sbyte[]>("read",host,slot,aad));
                    if(value==null||value.Length<1||value.Length>MaxBytes)return null;
                    var data=new byte[value.Length];
                    Buffer.BlockCopy(value,0,data,0,value.Length);
                    return data;
                }
                finally
                {
                    Array.Clear(aad,0,aad.Length);
                    if(value!=null)Array.Clear(value,0,value.Length);
                }
#else
                var scratch=new byte[MaxBytes];
                try
                {
                    int n=KeyLoad(slot,scope,scope.Length,scratch,MaxBytes);
                    if(n<=0||n>MaxBytes)return null;
                    var data=new byte[n];Buffer.BlockCopy(scratch,0,data,0,n);
                    return data;
                }
                finally { Array.Clear(scratch,0,scratch.Length); }
#endif
            }
            catch(Exception){return null;}
            finally { Array.Clear(scope,0,scope.Length); }
        }

        static bool WriteDevice(int slot,string binding,byte[] data)
        {
            if(data==null)return false;
            var scope=Encoding.UTF8.GetBytes(binding??"");
            try
            {
                if(scope.Length==0||data.Length==0||data.Length>MaxBytes)return false;
#if UNITY_ANDROID
                var aad=Signed(scope);var value=Signed(data);
                try { return WithActivity((box,host)=>box.CallStatic<bool>("write",host,slot,aad,value)); }
                finally { Array.Clear(aad,0,aad.Length);Array.Clear(value,0,value.Length); }
#else
                return KeySave(slot,scope,scope.Length,data,data.Length)==1;
#endif
            }
            catch(Exception){return false;}
            finally { Array.Clear(scope,0,scope.Length);Array.Clear(data,0,data.Length); }
        }
    }
}
#endif
