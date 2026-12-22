using Microsoft.AspNetCore.Http.Features;
using Npgsql;
using Tide.Admin;
using Tide.Lobby;
using Tide.Net;
using Tide.Wire;
using static Tide.Wire.Wire;

var builder = Configure(args,47210);
var services = builder.Services;
bool testing = builder.Configuration["TIDE_TEST"] == "1";
Limit(services,"accounts",testing ? 4000 : 30,60);
Limit(services,"lobby",testing ? 8000 : 120,1);
services.AddSingleton(_=>NpgsqlDataSource.Create(Required(builder.Configuration,"TIDE_DB")));
services.AddSingleton<Harbour>();
services.AddSingleton<ITideOperations>(sp=>sp.GetRequiredService<Harbour>());
services.AddHostedService(sp=>sp.GetRequiredService<Harbour>());
services.AddTideAdmin(builder.Configuration,Tide.Sim.MapData.Names,Tide.Sim.MapData.Capacities);
var app = builder.Build();
app.UseRouting();
app.UseTide();
app.MapTideAdmin();
app.MapGet("/health",(Harbour lobby)=>Results.Json(new
    { ok=lobby.Ready,role="lobby",version=Online.Version,rules=Tide.Sim.World.RulesVersion,test=testing },statusCode:lobby.Ready ? 200:503));
foreach (string action in new[]{"register","login","appeal","join"})
    app.MapPost("/api/"+action,(LobbyRequest q, HttpContext c,Harbour lobby)=>
        lobby.Handle(action,q,Bearer(c),c.RequestAborted)).RequireRateLimiting("accounts");
app.MapPost("/api/{action}",(string action,LobbyRequest q,HttpContext c,Harbour lobby)=>
    lobby.Handle(action,q,Bearer(c),c.RequestAborted)).RequireRateLimiting("lobby");

app.MapPost("/internal/{node}/{action}",async (string node,string action,HttpContext context,Harbour lobby)=>
{
    if (!lobby.NodeAuthorized(node,Bearer(context))) return Results.Unauthorized();
    if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly:false } feature)
        feature.MaxRequestBodySize = action=="settle" ? ReplayArchive.RequestLimit : 4*1024*1024;
    try
    {
        if (action=="beat")
        {
            var beat = await context.Request.ReadFromJsonAsync<Beat>(Json,context.RequestAborted);
            if (beat?.Node!=node) return Results.BadRequest();
            return Results.Json(await lobby.Heartbeat(beat,context.RequestAborted),Json);
        }
        if (action=="settle")
        {
            var result = await context.Request.ReadFromJsonAsync<Settlement>(Json,context.RequestAborted);
            if (result?.Node!=node || result.Replay is not {Length: >0}) return Results.BadRequest();
            return Results.Json(await lobby.Settle(result,context.RequestAborted),Json);
        }
        return Results.NotFound();
    }
    catch (Refused e) { return Results.Conflict(new {code=e.Code,error=e.Message}); }
    catch (InvalidDataException) { return Results.BadRequest(); }
});

await app.RunAsync();

