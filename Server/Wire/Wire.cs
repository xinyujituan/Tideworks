using System.Net;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using Tide.Net;
using Tide.Sim;

namespace Tide.Wire;

public static class Wire
{
    // Admission expires quickly. Active rooms have a separate grace period so a
    // scheduler restart cannot pause a healthy match or cause cross-node migration.
    public const int AdmissionSeconds=4, AuthoritySeconds=40, ExpireSeconds=45;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        IncludeFields = true,
        PropertyNameCaseInsensitive = false,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict,
        MaxDepth = 36
    };

    public static string Serialize<T>(T item) => JsonSerializer.Serialize(item, Json);
    public static T Deserialize<T>(string value) =>
        JsonSerializer.Deserialize<T>(value, Json) ?? throw new InvalidDataException("空记录");
    public static T Clone<T>(T item) => Deserialize<T>(Serialize(item));

    public static string Id() => Guid.NewGuid().ToString("N");
    public static string RandomKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    public static bool Same(string a, string b) =>
        !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b)
        && CryptographicOperations.FixedTimeEquals(MemoryMarshal.AsBytes(a.AsSpan()),MemoryMarshal.AsBytes(b.AsSpan()));

    public static bool ValidId(string id) => id != null && Regex.IsMatch(id, @"\A[a-zA-Z0-9_-]{1,48}\z");
    public static string Bearer(HttpContext context)
    {
        string header = context.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && header.Length <= 200
            ? header[7..] : "";
    }

    public static string Required(IConfiguration config, string key)
    {
        if (string.IsNullOrWhiteSpace(config[key])) throw new InvalidOperationException("缺少配置 " + key);
        return config[key]!;
    }

    public static byte[] Secret(string file)
    {
        var bytes = Convert.FromBase64String(File.ReadAllText(file).Trim());
        return bytes.Length == 32 ? bytes : throw new InvalidDataException("节点身份必须为 32 字节随机值");
    }

    public static string CheckUrl(string url, bool local)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.UserInfo.Length != 0 ||
            uri.PathAndQuery != "/" || uri.Fragment.Length != 0 ||
            !(uri.Scheme == "https" || local && uri.Scheme == "http" && uri.IsLoopback))
            throw new InvalidDataException("须提供 HTTPS 根地址，仅允许本机回环使用 HTTP。");
        return uri.GetLeftPart(UriPartial.Authority);
    }

    public static WebApplicationBuilder Configure(string[] args, int defaultPort,int requestLimit=96*1024)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var builder = WebApplication.CreateBuilder(args);
        var c = builder.Configuration;
        bool local = c["TIDE_LOCAL"] == "1";
        string url = CheckUrl(c["TIDE_URL"] ?? $"http://127.0.0.1:{defaultPort}", local);
        if (local && !new Uri(url).IsLoopback) throw new InvalidDataException("开发模式仅允许回环。");
        if (!local && c["TIDE_TEST"] == "1") throw new InvalidDataException("测试选项仅适用于本机。");
        if (c.GetSection("Kestrel:Endpoints").GetChildren().Any())
            throw new InvalidDataException("请仅通过 TIDE_URL 配置监听，避免重复或意外绑定。");
        builder.WebHost.UseUrls(url);
        builder.WebHost.ConfigureKestrel(o =>
        {
            o.AddServerHeader = false;
            o.Limits.MaxRequestBodySize = requestLimit;
            o.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(8);
            o.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(40);
        });
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ "; o.UseUtcTimestamp = true; });
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
        builder.Logging.AddFilter("Npgsql", LogLevel.Warning);
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.IncludeFields = true;
            o.SerializerOptions.PropertyNameCaseInsensitive = false;
            o.SerializerOptions.NumberHandling = Json.NumberHandling;
            o.SerializerOptions.MaxDepth = Json.MaxDepth;
            // Outgoing DTOs initialize their own build number for Unity. Incoming
            // requests must positively declare compatibility. Never inherit server
            // defaults just because an older JSON serializer omitted a new field.
            o.SerializerOptions.TypeInfoResolver=(o.SerializerOptions.TypeInfoResolver ??
                new DefaultJsonTypeInfoResolver()).WithAddedModifier(t=>
            {
                // Commands and public requests have an explicit, closed input vocabulary.
                if (t.Type==typeof(LobbyRequest) || t.Type==typeof(PlayRequest) || t.Type==typeof(Tide.Sim.Cmd))
                    t.UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow;
                if (t.Type==typeof(LobbyRequest)) t.CreateObject=()=>new LobbyRequest {version="",rules=""};
                if (t.Type==typeof(PlayRequest)) t.CreateObject=()=>new PlayRequest {rules=""};
            });
        });
        if (local && !string.IsNullOrEmpty(c["TIDE_STOP_FILE"])) builder.Services.AddHostedService<LocalStop>();
        return builder;
    }

    public static void Limit(IServiceCollection services, string name, int burst, int seconds)
    {
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.OnRejected = (ctx, ct) => new ValueTask(ctx.HttpContext.Response.WriteAsJsonAsync(
                new { ok = false, code = "RATE", error = "操作过快，稍后重试" }, ct));
            o.AddPolicy(name, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "local",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = burst, Window = TimeSpan.FromSeconds(seconds), QueueLimit = 0,
                    AutoReplenishment = true
                }));
        });
    }

    public static void UseTide(this WebApplication app)
    {
        // Single-hop nginx. It replaces the header with the socket peer.
        // Do not accept a proxy from the network or trust forwarded schemes.
        if (app.Configuration["TIDE_LOOPBACK_PROXY"] == "1")
        {
            var endpoint = new Uri(Required(app.Configuration, "TIDE_URL"));
            if (app.Configuration["TIDE_LOCAL"] == "1" || !endpoint.IsLoopback || endpoint.Scheme != "https")
                throw new InvalidDataException("本机反代模式只接受回环 HTTPS 监听。");
            var proxy = new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor,
                ForwardLimit = 1
            };
            proxy.KnownIPNetworks.Clear();
            proxy.KnownProxies.Clear();
            proxy.KnownProxies.Add(IPAddress.Loopback);
            proxy.KnownProxies.Add(IPAddress.IPv6Loopback);
            app.UseForwardedHeaders(proxy);
        }
        app.Use(async (context, next) =>
        {
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers.CacheControl = "no-store";
            if (app.Configuration["TIDE_LOCAL"] != "1" && !context.Request.IsHttps)
            {
                context.Response.StatusCode = 403;
                return;
            }
            try { await next(context); }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
            catch (Exception ex) when (!context.Response.HasStarted)
            {
                // Logging a raw exception/invalid body can expose credentials.
                var clientError = ex is JsonException or BadHttpRequestException;
                if (!clientError)
                    app.Logger.LogError("请求 {Trace} 失败，类型 {Error}，位置 {Site}",
                        context.TraceIdentifier, ex.GetType().Name, ex.StackTrace);
                context.Response.StatusCode = clientError ? 400 : 503;
                await context.Response.WriteAsJsonAsync(new
                {
                    ok = false, code = clientError ? "INPUT" : "TEMP",
                    error = clientError ? "请求格式有误" : "服务暂时不可用，请重试"
                });
            }
        });
        app.UseRateLimiter();
    }

    public static string Sign(Ticket ticket, byte[] secret)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(ticket, Json);
        return Convert.ToBase64String(body) + "." + Convert.ToBase64String(HMACSHA256.HashData(secret, body));
    }

    public static Ticket? Verify(string token, byte[] secret)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 1500) return null;
        var segments = token.Split('.');
        if (segments.Length != 2) return null;
        try
        {
            var body = Convert.FromBase64String(segments[0]);
            var mac = Convert.FromBase64String(segments[1]);
            if (!CryptographicOperations.FixedTimeEquals(mac, HMACSHA256.HashData(secret, body))) return null;
            var ticket = JsonSerializer.Deserialize<Ticket>(body, Json);
            return ticket?.Expiry > DateTimeOffset.UtcNow.ToUnixTimeSeconds() ? ticket : null;
        }
        catch (Exception e) when (e is FormatException or JsonException) { return null; }
    }
}

internal sealed class LocalStop(IConfiguration config, IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(350));
        while (await timer.WaitForNextTickAsync(stoppingToken))
            if (File.Exists(config["TIDE_STOP_FILE"])) { lifetime.StopApplication(); break; }
    }
}

// Internal traffic is authenticated per node. No lobby auth tokens or account names go to a node.
public sealed record Ticket(string MatchId, string Lease, int Seat, long Epoch, long Serial, long Expiry);
public sealed record Grant(string MatchId, string Lease, bool Active, bool Takeover, MatchConfig? Setup,
    long[] Epochs, int BenchmarkUnits = 0, int Scenario = 0);
public sealed record LeaseResponse(Grant[] Grants, bool Draining, int Capacity);
public sealed record Beat(
    string Node, string Boot, string Region, string Version, string Url, bool Ready,
    int Capacity, int UnitBudget, double CpuPercent, double MemoryMb, double NetworkKbps,
    double StepMs, double P99Ms, double TimeoutPercent, double SchedulingMs, double RttMs,
    MatchStatus[] Rooms)
{
    public string Rules { get; init; }="";
    public long Received { get; init; }
    public long Sent { get; init; }
    public long Allocated { get; init; }
    public int Gen0 { get; init; }
    public int Gen1 { get; init; }
    public int Gen2 { get; init; }
    public double CpuMs { get; init; }
    public double GcPauseMs { get; init; }
    public double UptimeSeconds { get; init; }
}
public sealed record MatchStatus(
    string MatchId, string Lease, string Phase, int Tick, int[] Progress, bool[] Connected,
    int Disconnects, int Reconnects, string Fault, double StepMs, double P99Ms,
    double TimeoutPercent, double SchedulingMs, int Entities, long RequestBytes, long ResponseBytes)
{
    public MatchStatistics? Stats { get; init; }
    public int[] TeamScores { get; init; } = [];
}
public sealed record MatchStatistics(
    int Samples,int Missed,double SumMs,double P50,double P95,double P99,double MaxMs,
    double WaitingP99,long Movement,long Damage,long Vision,long AiDecisions,long Spawned,
    int Reinforced,int Rebuilt,int Grants,int OreRefills,
    int Units,int Buildings,long Produced,long Gathered)
{
    public double WaitingP50 { get; init; }
    public double WaitingP95 { get; init; }
    public double WaitingMax { get; init; }
    public int LateBeforeStep { get; init; }
    public int OverBudgetSteps { get; init; }
    public ClockProgress Clock { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public BenchmarkProfile? Histogram { get; init; }
}
public readonly record struct ClockProgress(
    int Resets,double DeferredMs,double RepaidMs,double PendingMs,double LostMs,double PeakMs);
// Non-zero pairs of (bucket in 0.1 ms, count). Only present on local load-test metrics.
public sealed record BenchmarkProfile(int[] Steps,int[] Waits)
{
    public BenchmarkTiming? Timing { get; init; }
}
public sealed record BenchmarkPart(double TotalMs,int Above40,int LongestWhenOver40,int[] Bins);
public readonly record struct BenchmarkIncident(int Sample,int Tick,double StartMs,double WaitMs,
    double InputMs,double RulesMs,double ViewMs,double GcMs,bool Over40,bool Missed);
public sealed record BenchmarkTiming(BenchmarkPart Input,BenchmarkPart Rules,BenchmarkPart View,
    double GcMs,int WithGc,int Over40WithGc,int Incidents,BenchmarkIncident[] Recent);
public sealed record Settlement(
    string Node, string Boot, string MatchId, string Lease, int Winner, int Ticks, byte[] Replay);
public sealed record SettlementAck(bool Accepted, bool Final, string Reason);

