using System.Text.Json;
using Tide.Net;
using Tide.Node;
using Tide.Wire;
using static Tide.Wire.Wire;

// 16 commands, each selecting up to 2048 ten-digit entity IDs, plus metadata.
var builder=Configure(args,47211,512*1024);
var settings=new NodeSettings(builder.Configuration);
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<SimulationPool>();
builder.Services.AddSingleton<NodeHost>();
builder.Services.AddHostedService(sp=>sp.GetRequiredService<NodeHost>());
Limit(builder.Services,"play",settings.Test?25000:360,1);
var app=builder.Build();
app.UseRouting();
app.UseTide();
app.MapGet("/health",(NodeHost host)=>Results.Json(host.Health,statusCode:host.Ready?200:503));
app.MapGet("/metrics",(NodeHost host,HttpContext c)=>
    settings.Test || Same(Bearer(c),Convert.ToBase64String(settings.Secret)) ?
        Results.Json(host.Metrics,Json) : Results.Unauthorized());
app.MapPost(Online.Play,async (PlayRequest request,NodeHost host,HttpContext http)=>
{
    var match=host.Find(request.matchId);
    var reply=match==null ? Match.Error("MATCH","对局不可用，请回大厅查看结果") :
        await match.Play(request,http.Request.ContentLength??0,http.RequestAborted);
    byte[] body=JsonSerializer.SerializeToUtf8Bytes(reply,Json);
    host.Traffic(http.Request.ContentLength??0,body.Length);
    match?.Sent(body.Length);
    return Results.Bytes(body,"application/json; charset=utf-8");
}).RequireRateLimiting("play");
await app.RunAsync();

