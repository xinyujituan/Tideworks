using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Tide.Admin;

public static class TideAdminExtensions
{
    public static IServiceCollection AddTideAdmin(this IServiceCollection services, IConfiguration configuration,
        string[]? mapNames = null, int[]? mapCapacities = null)
    {
        services.AddSingleton(new AdminOptions(configuration));
        services.AddSingleton(new TidePolicies(mapNames, mapCapacities));
        services.AddSingleton<AdminStore>();
        services.AddScoped<AdminApi>();
        services.AddHostedService<AdminMonitor>();
        return services;
    }

    public static WebApplication MapTideAdmin(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<AdminOptions>();
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            bool page = path.StartsWithSegments("/admin");
            if (!page && !path.StartsWithSegments("/api/admin"))
            {
                await next();
                return;
            }
            var headers = context.Response.Headers;
            headers.CacheControl = "no-store";
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers.ContentSecurityPolicy = "default-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'; object-src 'none'; img-src 'self' data:; style-src 'self' 'unsafe-inline'";
            if (!options.Allow(context))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { message = "本机模式仅支持回环访问。生产管理后台必须通过 HTTPS 访问。" });
                return;
            }
            if (!options.Local)
                headers.StrictTransportSecurity = "max-age=31536000";
            if (page && path.Value?.TrimEnd('/') == "/admin")
            {
                if (path == "/admin") { context.Response.Redirect("/admin/"); return; }
                context.Request.Path = "/admin/index.html";
            }
            await next();
        });

        if (Directory.Exists(options.WebRoot))
            app.UseStaticFiles(new StaticFileOptions { RequestPath = "/admin", FileProvider = new PhysicalFileProvider(options.WebRoot) });
        else
            app.Logger.LogWarning("管理后台静态文件未部署。请先构建 AdminWeb 并设置 TIDE_WEB_ROOT。");
        app.MapPost("/api/admin/{method}", (string method, HttpContext ctx, AdminApi api) => api.Handle(method, ctx));
        return app;
    }
}

internal sealed record Request(
    string Action = "", string Target = "", string Reason = "", int Value = 0,
    string Text = "", string Reference = "", TidePolicy? Policy = null, string Ticket = "",
    string Name = "", string Password = "", string Code = "", string Enrollment = "", string Invite = "",
    string Search = "", string State = "", int Offset = 0, int Limit = 20, int Hours = 1,
    string Actor = "", DateTimeOffset? From = null, DateTimeOffset? Until = null,
    int Days = 7, CatalogEdit? Catalog = null, int Victory = -1, bool TestAccounts = false, int Map = -1);
internal sealed record Problem(int Status, string Message);

internal sealed partial class AdminApi(AdminStore store, ITideOperations ops, ILogger<AdminApi> log)
{
    private const string Cookie = "TideOps";
    private string CookieName => store.Options.Local ? Cookie : "__Secure-" + Cookie;
    private HttpContext _ctx = null!;
    private readonly string _id = Guid.NewGuid().ToString("N");
    private CancellationToken Ct => _ctx.RequestAborted;
    private Request _r = null!;
    private Actor _actor = null!;
    private bool _pending;

    private IResult Ok(object? data = null, string message = "已完成") => Results.Json(new { data, message, requestId = _id }, Secure.Json);
    private IResult Fail(int status, string message) => Results.Json(new { message, requestId = _id }, Secure.Json, statusCode: status);

    internal async Task<IResult> Handle(string method, HttpContext ctx)
    {
        _ctx = ctx;
        try
        {
            var req = ctx.Request;
            string origin = req.Headers.Origin.ToString();
            if (!req.HasJsonContentType() || req.Headers["X-Tide-Admin"] != "1" ||
                !origin.Equals($"{req.Scheme}://{req.Host}", StringComparison.OrdinalIgnoreCase) ||
                req.Headers["Sec-Fetch-Site"] is { Count: > 0 } site && site != "same-origin")
                return Fail(403, "来源校验失败，请从后台原网址登录。");
            if (req.ContentLength > 65536) return Fail(413, "请求过大。");
            if (ctx.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } max)
                max.MaxRequestBodySize = 65536;
            var raw = await JsonSerializer.DeserializeAsync<JsonElement>(req.Body, Secure.Json, Ct);
            if (raw.ValueKind != JsonValueKind.Object ||
                raw.EnumerateObject().Any(f => f.Value.ValueKind == JsonValueKind.Null && f.Name is not ("from" or "until" or "policy")))
                return Fail(400, "请求参数格式有误。");
            _r = raw.Deserialize<Request>(Secure.Json) ?? throw new JsonException();
            if (_r.Target.Length > 160 || _r.Search.Length > 120 || _r.Action.Length > 48 ||
                _r.Text.Length > 1200 || _r.Reason.Length > 240 || _r.Name.Length > 32 ||
                _r.Actor.Length > 32 || _r.Reference.Length > 180 || _r.State.Length > 32 ||
                _r.Password.Length > 128 || _r.Code.Length > 6 || _r.Invite.Length > 128 ||
                _r.Enrollment.Length > 3000 || _r.Ticket.Length > 80 || _r.Offset < 0 || _r.Limit is < 1 or > 100)
                return Fail(400, "参数长度或分页范围超出限制。");
            if (method is "enroll" or "activate" or "login")
                return await Authenticate(method);
            var cookie = req.Cookies[CookieName];
            var actor = cookie is { Length: 43 } ? await store.Session(Secure.Hash(cookie), req.Headers["X-Tide-Active"] == "1", Ct) : null;
            if (method == "session")
                return Ok(new { user = actor?.Public, first = actor is null && await store.IsFresh(Ct), local = store.Options.Local, test = store.Options.Test,
                    platform = await store.HasPlatform(Ct), standings = await HasMatchHistory(),
                    roomModes = ops is IRoomModeSearch, mapStandings = true, mapNames = store.Policies.MapNames,
                    mapCapacities = store.Policies.MapCapacities, now = DateTimeOffset.UtcNow });
            if (actor == null) return Fail(401, "管理员会话已过期或已撤销，请重新登录。");
            _actor = actor;
            if (method == "logout")
            {
                await store.Data.Sql("delete from tide_ops.session where digest=$1", actor.Digest).Run();
                _ctx.Response.Cookies.Delete(CookieName, CookieSettings());
                await store.Log(_id, actor.Name, "logout", actor.Name, "", "success", "主动退出");
                return Ok();
            }
            string permission = method switch
            {
                "preview" or "confirm" => _r.Action,
                "access" or "policyHistory" => method == "policyHistory" ? "policy" : "access",
                _ => method
            };
            if (!actor.Can(permission))
            {
                await store.Log(_id, actor.Name, permission, _r.Target, _r.Reason, "denied", "无此操作权限");
                return Fail(403, "当前账号没有此操作权限。");
            }
            return method switch
            {
                "preview" => await Preview(),
                "confirm" => await Confirm(),
                _ => await Read(method)
            };
        }
        catch (JsonException) { return Fail(400, "请核对参数类型。"); }
        catch (BadHttpRequestException e) { return Fail(e.StatusCode, "无法接收请求。"); }
        catch (OperationCanceledException) when (Ct.IsCancellationRequested && !_pending)
        {
            return Fail(499, "客户端已断开。");
        }
        catch (Exception e)
        {
            log.LogError("管理后台请求 {RequestId} 执行失败 ({Kind})。", _id, e.GetType().Name);
            if (_pending)
            {
                try { await store.Finish(_id, "error", "执行或确认异常，请核对实际结果。"); }
                catch (Exception) { log.LogError("请核对未完成审计 {RequestId}。", _id); }
            }
            return Fail(503, "暂时无法访问管理服务，请刷新核实操作结果。");
        }
    }
}
