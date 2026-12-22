using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Headers;
using Tide.Net;
using Tide.Sim;
using Tide.Wire;
using static Tide.Wire.Wire;

namespace Tide.Node;

internal sealed class NodeSettings
{
    public readonly string Id, Region, Url, Lobby, Boot=Guid.NewGuid().ToString("N");
    public readonly int Capacity, UnitBudget, DisconnectSeconds;
    public readonly int DelayedCreationMs;
    public readonly string? TestRoot;
    public readonly byte[] Secret;
    public readonly bool Test, Local, RepeatResult;
    public NodeSettings(IConfiguration config)
    {
        Local=config["TIDE_LOCAL"]=="1";
        Test=Local && config["TIDE_TEST"]=="1";
        TestRoot=Test ? config["TIDE_TEST_CA_FILE"] : null;
        DelayedCreationMs=Test ? int.Parse(config["TIDE_TEST_CREATE_DELAY_MS"]??"0"):0;
        RepeatResult=Test && config["TIDE_TEST_REPEAT_RESULT"]=="1";
        Url=CheckUrl(Required(config,"TIDE_PUBLIC_URL"),Local);
        Lobby=CheckUrl(Required(config,"TIDE_LOBBY"),Local);
        Id=Required(config,"TIDE_NODE_ID");
        Region=Required(config,"TIDE_REGION");
        Secret=Tide.Wire.Wire.Secret(Required(config,"TIDE_NODE_KEY_FILE"));
        Capacity=int.Parse(Required(config,"TIDE_CAPACITY"));
        UnitBudget=int.Parse(Required(config,"TIDE_UNIT_BUDGET"));
        DisconnectSeconds=Test ? int.Parse(config["TIDE_DISCONNECT_SECONDS"]??"120") : 120;
        if (!ValidId(Id) || Id!=Id.ToUpperInvariant() || Region.Length>48 || Capacity is <1 or >10000 || UnitBudget is <300 or >100000000 ||
            DisconnectSeconds is <1 or >120 || DelayedCreationMs is <0 or >25000 ||
            (Local && (!new Uri(Url).IsLoopback || !new Uri(Lobby).IsLoopback)))
            throw new InvalidDataException("节点身份、区域、容量或地址无效");
    }
}

internal sealed class NodeHost(NodeSettings settings, SimulationPool pool, ILogger<NodeHost> log,
    IHostApplicationLifetime lifetime) : BackgroundService
{
    private readonly ConcurrentDictionary<string,Match> _matches = new();
    private readonly Dictionary<string,Task<bool>> _receipts = [];
    private readonly Process _process=Process.GetCurrentProcess();
    private readonly HttpClient _client=InternalClient.Create(TimeSpan.FromSeconds(4),settings.TestRoot);
    // Large results must not share the short deadline or a connection queue with heartbeats.
    private readonly HttpClient _results=InternalClient.Create(TimeSpan.FromSeconds(90),settings.TestRoot);
    private readonly SemaphoreSlim _archiveSlots=new(2,2);
    private bool _delayed;
    private readonly Stopwatch _since=Stopwatch.StartNew();
    private volatile Beat? _metrics;
    private volatile bool _registered, _drain;
    private volatile int _limit=settings.Capacity;
    private double _lastBeat, _rtt, _previousSeconds;
    private long _previousBytes;
    private long _received,_sent;
    private TimeSpan _previousCpu;
    private int _failures, _heartbeatNumber;
    public bool Ready => _registered && _since.Elapsed.TotalSeconds-Volatile.Read(ref _lastBeat)<AdmissionSeconds;
    public object Health => new
    {
        ok=Ready,role="node",version=Online.Version,id=settings.Id,
        draining=_drain,capacity=_limit,active=_matches.Values.Count(r=>!r.Acknowledged),
        test=settings.Test,rules=World.RulesVersion
    };
    public Beat? Metrics => _metrics;
    public void Traffic(long incoming,long outgoing)
    {
        Interlocked.Add(ref _received,incoming);
        Interlocked.Add(ref _sent,outgoing);
    }
    public Match? Find(string matchId) => string.IsNullOrEmpty(matchId)?null:_matches.GetValueOrDefault(matchId);

    private Beat Sample()
    {
        var rooms=_matches.Values.Where(m=>!m.Acknowledged).Select(m=>m.ArchiveFailed
            ? m.Last with { Fault="archive" } : m.Last).ToArray();
        _process.Refresh();
        double seconds=_since.Elapsed.TotalSeconds;
        var cpu=_process.TotalProcessorTime;
        long traffic=Interlocked.Read(ref _received)+Interlocked.Read(ref _sent);
        double delta=Math.Max(.001,seconds-_previousSeconds);
        double percent=Math.Clamp(100*(cpu-_previousCpu).TotalSeconds/delta/Environment.ProcessorCount,0,100);
        double network=Math.Max(0,traffic-_previousBytes)*8.0/1000/delta;
        _previousSeconds=seconds;
        _previousCpu=cpu;
        _previousBytes=traffic;
        return new Beat(settings.Id,settings.Boot,settings.Region,Online.Version,settings.Url,true,
            settings.Capacity,settings.UnitBudget,percent,_process.WorkingSet64/(1024.0*1024),network,
            rooms.Length==0 ? 0:rooms.Average(m=>m.StepMs),rooms.Length==0 ? 0:rooms.Max(m=>m.P99Ms),
            rooms.Length==0 ? 0:rooms.Max(m=>m.TimeoutPercent),rooms.Length==0 ? 0:rooms.Max(m=>m.SchedulingMs),_rtt,rooms)
        {
            Rules=World.RulesVersion,Received=Interlocked.Read(ref _received),Sent=Interlocked.Read(ref _sent),
            Allocated=GC.GetTotalAllocatedBytes(false),Gen0=GC.CollectionCount(0),Gen1=GC.CollectionCount(1),
            Gen2=GC.CollectionCount(2),CpuMs=cpu.TotalMilliseconds,
            GcPauseMs=GC.GetTotalPauseDuration().TotalMilliseconds,UptimeSeconds=seconds
        };
    }

    private async Task<TResponse> Post<TData,TResponse>(string action,TData data,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,$"{settings.Lobby}/internal/{settings.Id}/{action}");
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Convert.ToBase64String(settings.Secret));
        request.Content=JsonContent.Create(data,options:Json);
        using var response=await (action=="settle" ? _results : _client).SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<TResponse>(Json,ct) ?? throw new InvalidDataException("调度响应为空");
    }

    private async Task<bool> Submit(Match room,ReplayData replay,CancellationToken ct)
    {
        await _archiveSlots.WaitAsync(ct);
        try
        {
            byte[] payload;
            try { payload=ReplayArchive.Pack(replay); }
            catch (InvalidDataException)
            {
                // No incomplete replay may be scored. Report an explicit fault on
                // the next heartbeat instead of retrying an oversized payload forever.
                room.ArchiveFailed=true;
                log.LogError("终局回放超出归档预算 对局 {Match}",room.MatchId);
                return false;
            }
            var world=room.Last;
            var submission=new Settlement(settings.Id,settings.Boot,room.MatchId,room.Lease,
                room.Winner,world.Tick,payload);
            var ack=await Post<Settlement,SettlementAck>("settle",submission,ct);
            if (settings.RepeatResult && ack.Accepted)
            {
                var duplicate=await Post<Settlement,SettlementAck>("settle",submission,ct);
                if (!duplicate.Accepted || duplicate.Reason!="已处理")
                    throw new InvalidDataException("结算重送未匹配原结果");
                log.LogInformation("隔离测试 对局 {Match} 重送结算命中唯一记录",room.MatchId);
            }
            log.LogInformation("结算回执 对局 {Match} 确认 {Accepted} 原因 {Reason}",room.MatchId,ack.Accepted,ack.Reason);
            if (ack.Final && !ack.Accepted) room.ArchiveFailed=true;
            return ack.Final && ack.Accepted;
        }
        catch (HttpRequestException ex) when ((int?)ex.StatusCode==413)
        {
            room.ArchiveFailed=true;
            log.LogError("大厅拒绝终局回放大小 对局 {Match}",room.MatchId);
            return false;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("结算待重试 对局 {Match} 原因 {Type}",room.MatchId,ex.GetType().Name);
            return false;
        }
        finally { _archiveSlots.Release(); }
    }

    private async Task Synchronize(CancellationToken ct)
    {
        var sent=Stopwatch.GetTimestamp();
        _metrics=Sample();
        var beat=_metrics;
        if (settings.Test && beat.Rooms.Any(r=>r.Stats?.Histogram!=null))
        {
            // Keep local test histograms out of the control plane and database.
            beat=beat with {Rooms=beat.Rooms.Select(r=>r.Stats?.Histogram==null ? r :
                r with {Stats=r.Stats with {Histogram=null}}).ToArray()};
        }
        var response=await Post<Beat,LeaseResponse>("beat",beat,ct);
        _rtt=Stopwatch.GetElapsedTime(sent).TotalMilliseconds;
        Volatile.Write(ref _lastBeat,_since.Elapsed.TotalSeconds);
        if (!_registered || _drain!=response.Draining || _limit!=response.Capacity)
            log.LogInformation("已注册 节点 {Node} 限额 {Limit} 停接 {Drain}",settings.Id,response.Capacity,response.Draining);
        _registered=true; _failures=0; _drain=response.Draining; _limit=response.Capacity;
        var keep=new HashSet<string>();
        foreach (var grant in response.Grants)
        {
            keep.Add(grant.MatchId);
            if (_matches.TryGetValue(grant.MatchId,out var running))
            {
                if (running.Lease==grant.Lease) { running.Update(grant); continue; }
                running.Shutdown();
                _matches.TryRemove(grant.MatchId,out _);
            }
            if (grant.Active || grant.Setup==null) continue; // A confirmed world can never be recreated on delivery retry.
            if (!_delayed && settings.DelayedCreationMs>0 && _matches.IsEmpty)
            {
                _delayed=true;
                log.LogInformation("隔离测试 模拟空节点首次创建延迟 {Delay} ms 对局 {Match}",
                    settings.DelayedCreationMs,grant.MatchId);
                await Task.Delay(settings.DelayedCreationMs,ct);
            }
            try
            {
                var match=new Match(grant,settings,log,pool,ct);
                _matches[match.MatchId]=match;
                log.LogInformation("预留已创建 节点 {Node} 对局 {Match} 席位 {Seats}",
                    settings.Id,match.MatchId,grant.Setup.seats.Length);
            }
            catch (Exception ex)
            {
                log.LogError("单局创建失败 {Match} {Type}",grant.MatchId,ex.GetType().Name);
            }
        }

        foreach (var match in _matches.Values)
        {
            if (match.ArchiveFailed) _receipts.Remove(match.MatchId);
            else if (!match.Acknowledged && match.Replay is {} replay && match.Last.Phase=="settling")
            {
                if (!_receipts.TryGetValue(match.MatchId,out var receipt))
                    _receipts[match.MatchId]=Task.Run(()=>Submit(match,replay,ct),ct);
                else if (receipt.IsCompleted)
                {
                    _receipts.Remove(match.MatchId);
                    if (await receipt)
                    {
                        match.Acknowledged=true;
                        match.CleanupAt=DateTimeOffset.UtcNow.AddSeconds(16);
                    }
                }
                continue;
            }
            if (keep.Contains(match.MatchId) || match.CleanupAt>DateTimeOffset.UtcNow) continue;
            match.Shutdown();
            _matches.TryRemove(match.MatchId,out _);
            log.LogInformation("回收 对局 {Match} 最后步 {Tick}",match.MatchId,match.Last.Tick);
        }
        if (++_heartbeatNumber%20==0)
            log.LogInformation("负载 节点 {Node} 对局 {Games} CPU {Cpu:F1}% 内存 {Mb:F1} MiB P99 {P99:F3} ms 超时 {Miss:F2}% 网络 {Kbps:F1} kbps",
                settings.Id,_metrics.Rooms.Length,_metrics.CpuPercent,_metrics.MemoryMb,_metrics.P99Ms,_metrics.TimeoutPercent,_metrics.NetworkKbps);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!lifetime.ApplicationStarted.IsCancellationRequested) await Task.Delay(30,stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Synchronize(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                if (_failures++%10==0)
                    log.LogWarning("调度暂时不可用 {Error} HTTP {Status}，保留现有对局并重试",ex.GetType().Name,(ex as HttpRequestException)?.StatusCode);
                if (_since.Elapsed.TotalSeconds-_lastBeat>AdmissionSeconds) _registered=false;
                if (_since.Elapsed.TotalSeconds-_lastBeat>AuthoritySeconds)
                    foreach (var m in _matches.Values) m.Pause();
            }
            await Task.Delay(_failures>0?700:450,stoppingToken);
        }
    }
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        var matches=_matches.Values.ToArray();
        foreach (var m in matches) m.Shutdown();
        await Task.WhenAll(matches.Select(m=>m.Runner)).WaitAsync(cancellationToken);
    }
    public override void Dispose()
    {
        _process.Dispose();
        _client.Dispose();
        _results.Dispose();
        base.Dispose();
    }
}

