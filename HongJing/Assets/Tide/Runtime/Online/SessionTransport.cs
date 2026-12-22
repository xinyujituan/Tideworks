using System;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Tide.Client
{
    // One explicitly owned request per lane. No background Task touches a Unity object.
    internal sealed class SessionTransport : IDisposable
    {
        readonly UnityWebRequest request;
        readonly double opened, sendAfter, releaseAfter;
        readonly int maxBytes;
        readonly bool drop;
        bool sent, error;
        public int Milliseconds { get; private set; }
        public long Uploaded { get; private set; }
        public long Downloaded { get; private set; }
        public bool Dropped => drop;
        public long Status { get; private set; }
        internal bool ConnectionUnavailable => !error && !drop && request!=null && request.isDone &&
            request.result==UnityWebRequest.Result.ConnectionError && request.responseCode<=0;
        public string Body { get; private set; }
        internal readonly ExchangeTrace.Request Trace;

        public static bool Origin(string raw, bool loopbackOnly, out string endpoint)
        {
            endpoint = "";
            raw = raw?.Trim();
            if (string.IsNullOrEmpty(raw) || raw.Length > 240 || raw.IndexOfAny(new[] {'\\', '?', '#', '@', '\r', '\n', '\t'}) >= 0 ||
                !Uri.TryCreate(raw, UriKind.Absolute, out var u) || u.UserInfo.Length != 0 || u.AbsolutePath != "/" ||
                u.Port < 1 || u.Port > 65535 || string.IsNullOrEmpty(u.Host)) return false;
            bool local = u.IsLoopback && (u.Host == "127.0.0.1" || u.Host == "[::1]" || u.Host == "localhost");
            if (loopbackOnly && !local) return false;
            if (u.Scheme != "https" && (u.Scheme != "http" || !local)) return false;
            endpoint = u.GetLeftPart(UriPartial.Authority);
            return true;
        }

        public SessionTransport(string endpoint, string path, object parameters, string token,
            int maxBytes, int timeout, int targetRtt = 0, bool drop = false, ExchangeTrace.Request trace = null)
        {
            Trace=trace;
            opened = Time.realtimeSinceStartupAsDouble;
            sendAfter = opened + targetRtt * .0005;
            releaseAfter = opened + targetRtt * .001;
            this.maxBytes = maxBytes;
            this.drop = drop;
            try
            {
                bool get = parameters == null;
                request = new UnityWebRequest(endpoint + path, get ? "GET" : "POST");
                request.redirectLimit = 0;
                request.timeout = timeout;
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Accept", "application/json");
#if TIDE_PUBLIC
                // Lobby, match polling and reconnect all use this same HTTP transport.
                if (string.Equals(endpoint, ClientOptions.DefaultLobby, StringComparison.OrdinalIgnoreCase) &&
                    (path == Tide.Net.Online.Play || path.StartsWith(Tide.Net.Online.Api, StringComparison.Ordinal)))
                {
                    request.SetRequestHeader("X-Tide-Version", Application.version);
#if UNITY_ANDROID
                    request.SetRequestHeader("X-Tide-Platform", "android");
#else
                    request.SetRequestHeader("X-Tide-Platform", "windows");
#endif
                }
#endif
                if (!get)
                {
                    var body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(parameters));
                    request.uploadHandler = new UploadHandlerRaw(body);
                    request.SetRequestHeader("Content-Type", "application/json");
                    if (!string.IsNullOrEmpty(token)) request.SetRequestHeader("Authorization", "Bearer " + token);
                }
                if (targetRtt == 0) Send();
            }
            catch (Exception) { error = true; }
        }
        void Send()
        {
            sent = true;
            try
            {
                Trace?.Sending();
                var operation=request.SendWebRequest();
                if(Trace!=null)operation.completed+=Trace.Observe;
            }
            catch (Exception) { error = true; }
        }

        void TraceResult()
        {
            if(Trace==null)return;
            bool usable=request!=null&&!error&&request.isDone&&request.responseCode>0;
            Trace.Response(usable?request.responseCode:0,Uploaded,Downloaded,
                usable?request.GetResponseHeader("Server-Timing"):null);
        }

        public bool Complete()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (!error && !sent && now >= sendAfter) Send();
            if (!error && sent && request.downloadedBytes > (ulong)maxBytes)
            {
                request.Abort();
                error = true;
            }
            if (!error && (!sent || !request.isDone)) return false;
            if (!error)Trace?.Observe(null);
            if (!error && now < releaseAfter) return false;
            Trace?.Poll();
            Milliseconds = (int)Math.Min(60000, Math.Max(0, (now - opened) * 1000));
            if (request == null) {TraceResult();return true;}
            Uploaded = (long)request.uploadedBytes;
            Downloaded = (long)request.downloadedBytes;
            if (error || drop || request.result == UnityWebRequest.Result.ConnectionError ||
                request.result == UnityWebRequest.Result.DataProcessingError) {TraceResult();return true;}
            Status = request.responseCode;
            if ((Status == 200 || Status >= 400 && Status < 600) && Downloaded <= maxBytes)
                Body = request.downloadHandler.text;
            TraceResult();
            return true;
        }

        public T Read<T>() where T : class
        {
            if (string.IsNullOrEmpty(Body)) return null;
            try { return JsonUtility.FromJson<T>(Body); }
            catch (Exception) { return null; }
        }
        public void Dispose()
        {
            if (request == null) return;
            if (sent && !request.isDone) request.Abort();
            request.Dispose();
            Body = null;
        }
    }
}
