using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace Tide.Client
{
    // Credentials are never placed in PlayerPrefs. On Windows the only file is
    // ciphertext bound to the current Windows identity and canonical lobby URL.
    internal static partial class SessionVault
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        public const bool Supported = true;
        static string Location => Path.Combine(SessionFolder, "tide-session.v1");
        [StructLayout(LayoutKind.Sequential)]
        struct Blob { public int length; public IntPtr data; }
        [DllImport("crypt32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CryptProtectData(ref Blob data, string label, ref Blob entropy, IntPtr reserved,
            IntPtr prompt, int flags, out Blob result);
        [DllImport("crypt32.dll", ExactSpelling=true, SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CryptUnprotectData(ref Blob data, IntPtr label, ref Blob entropy, IntPtr reserved,
            IntPtr prompt, int flags, out Blob result);
        [DllImport("kernel32.dll", ExactSpelling=true)]
        static extern IntPtr LocalFree(IntPtr pointer);

        static byte[] Seal(byte[] input, string url, bool write)
        {
            byte[] salt = Encoding.UTF8.GetBytes("Tideworks.Session.v1\n" + url);
            var a = GCHandle.Alloc(input, GCHandleType.Pinned);
            var b = GCHandle.Alloc(salt, GCHandleType.Pinned);
            Blob result = default;
            try
            {
                var content = new Blob { length=input.Length, data=a.AddrOfPinnedObject() };
                var context = new Blob { length=salt.Length, data=b.AddrOfPinnedObject() };
                bool ok = write
                    ? CryptProtectData(ref content, "Tideworks", ref context, IntPtr.Zero, IntPtr.Zero, 1, out result)
                    : CryptUnprotectData(ref content, IntPtr.Zero, ref context, IntPtr.Zero, IntPtr.Zero, 1, out result);
                if (!ok || result.length < 1 || result.length > 8192) return null;
                var buffer = new byte[result.length];
                Marshal.Copy(result.data, buffer, 0, result.length);
                return buffer;
            }
            finally
            {
                if (result.data != IntPtr.Zero)
                {
                    if (!write && result.length > 0 && result.length <= 8192)
                        Marshal.Copy(new byte[result.length], 0, result.data, result.length);
                    LocalFree(result.data);
                }
                Array.Clear(input, 0, input.Length);
                a.Free();
                b.Free();
            }
        }

        public static string Read(string origin)
        {
            try
            {
                if (!File.Exists(Location) || new FileInfo(Location).Length > 8192) return "";
                var bytes = Seal(File.ReadAllBytes(Location), origin, false);
                if (bytes == null) return "";
                try
                {
                    string token = Encoding.ASCII.GetString(bytes);
                    return SessionLink.ValidToken(token) ? token : "";
                }
                finally { Array.Clear(bytes, 0, bytes.Length); }
            }
            catch (Exception) { return ""; }
        }

        public static bool Write(string origin, string token)
        {
            string temp = Location + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var encrypted = Seal(Encoding.ASCII.GetBytes(token), origin, true);
                if (encrypted == null) return false;
                File.WriteAllBytes(temp, encrypted);
                if (File.Exists(Location)) File.Replace(temp, Location, null);
                else File.Move(temp, Location);
                ClearPractice();
                return true;
            }
            catch (Exception) { return false; }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { } }
        }

        public static void Clear(string origin, string token)
        {
            try
            {
                if (!string.IsNullOrEmpty(token) && Read(origin) == token)
                {
                    File.Delete(Location);
                    ClearPractice();
                }
            }
            catch (Exception) { }
        }
#elif !((UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR)
        public const bool Supported = false;
        public static string Read(string origin) => "";
        public static bool Write(string origin, string token) => false;
        public static void Clear(string origin, string token) { }
#endif
    }
}
