using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Tide.Admin;

internal static class Db
{
    private static NpgsqlCommand Bind(NpgsqlCommand c, params object?[] args)
    {
        foreach (var arg in args) c.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
        return c;
    }
    internal static NpgsqlCommand Sql(this NpgsqlDataSource db, string text, params object?[] args) => Bind(db.CreateCommand(text), args);
    internal static NpgsqlCommand Sql(this NpgsqlConnection db, string text, params object?[] args) => Bind(new NpgsqlCommand(text, db), args);

    internal static async Task<int> Run(this NpgsqlCommand c, CancellationToken ct = default)
    {
        await using (c) return await c.ExecuteNonQueryAsync(ct);
    }

    internal static async Task<T?> Scalar<T>(this NpgsqlCommand c, CancellationToken ct = default)
    {
        await using (c)
        {
            var r = await c.ExecuteScalarAsync(ct);
            return r is null or DBNull ? default : (T)r;
        }
    }

    internal static async Task<T[]> Read<T>(this NpgsqlCommand c, Func<NpgsqlDataReader, T> map, CancellationToken ct = default)
    {
        await using (c)
        await using (var r = await c.ExecuteReaderAsync(ct))
        {
            var list = new List<T>();
            while (await r.ReadAsync(ct)) list.Add(map(r));
            return list.ToArray();
        }
    }
    internal static DateTimeOffset Time(this NpgsqlDataReader r, int i) => r.GetFieldValue<DateTimeOffset>(i);
    internal static DateTimeOffset? OptionalTime(this NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.Time(i);
    internal static JsonElement? OptionalJson(this NpgsqlDataReader r, int i) =>
        r.IsDBNull(i) ? null : JsonSerializer.Deserialize<JsonElement>(r.GetString(i), Secure.Json);
}

internal sealed class AdminStore(NpgsqlDataSource db, AdminOptions options, TidePolicies policies)
{
    internal NpgsqlDataSource Data => db;
    internal TidePolicies Policies => policies;
    internal AdminOptions Options => options;
    internal SemaphoreSlim ChangeLock { get; } = new(1, 1);

    internal async Task InitializeAsync(CancellationToken ct)
    {
        await using var sql = typeof(AdminStore).Assembly.GetManifestResourceStream("Tide.Admin.schema.sql")
            ?? throw new InvalidOperationException("缺少管理后台迁移文件。");
        using var reader = new StreamReader(sql);
        await db.Sql(await reader.ReadToEndAsync(ct)).Run(ct);
        bool fresh = await IsFresh(ct);
        options.Initialize(fresh);
        if (!fresh)
        {
            // Fail fast on restored databases with a mismatched OTP key. Do not silently replace it.
            var first = (await db.Sql("select name,otp from tide_ops.account limit 1")
                .Read(r => (Name: r.GetString(0), Otp: (byte[])r[1]), ct)).Single();
            options.Open(first.Otp, "otp/" + first.Name);
        }
        await db.Sql("""
            insert into tide_ops.policy (revision,data,actor,reason)
            values (1, $1::jsonb,'system','初始配置') on conflict do nothing
            """, Secure.Format(policies.Current)).Run(ct);
        var latest = (await db.Sql("""
            select data::text,revision=1 and actor='system' and reason='初始配置'
            from tide_ops.policy order by revision desc limit 1
            """).Read(r=>(Policy:Secure.Parse<TidePolicy>(r.GetString(0)),Factory:r.GetBoolean(1)),ct)).Single();
        policies.Restore(latest.Policy,latest.Factory);
    }

    internal Task<bool> IsFresh(CancellationToken ct) =>
        db.Sql("select not exists(select 1 from tide_ops.account)").Scalar<bool>(ct);

    // Standalone admin hosts and older lobbies have no catalog. Never infer
    // zero launches from a missing table, and do not migrate game data here.
    private volatile bool _platform;
    internal async Task<bool> HasPlatform(CancellationToken ct)
    {
        if (!_platform) _platform = await db.Sql("""
            select to_regclass('tide_platform_game') is not null
                and to_regclass('tide_platform_activity') is not null
                and to_regclass('tide_platform_daily') is not null
            """).Scalar<bool>(ct);
        return _platform;
    }

    internal async Task<bool> Allowed(string key, int limit, int seconds, CancellationToken ct)
    {
        var attempts = await db.Sql("""
            insert into tide_ops.throttle (bucket,attempts,reset_at)
            values ($1,1,now()+make_interval(secs=>$2))
            on conflict (bucket) do update set
              attempts=case when throttle.reset_at<now() then 1 else throttle.attempts+1 end,
              reset_at=case when throttle.reset_at<now() then excluded.reset_at else throttle.reset_at end
            returning attempts
            """, Secure.Hash(key), seconds).Scalar<int>(ct);
        return attempts <= limit;
    }

    internal Task<int> Log(string id, string actor, string action, string target, string reason, string outcome,
        string message, object? before = null, object? after = null) =>
        db.Sql("""
            insert into tide_ops.audit(request_id,actor,action,target,reason,outcome,message,prior,changed)
            values($1,$2,$3,$4,$5,$6,$7,$8::jsonb,$9::jsonb)
            """, id, actor, action, target, reason, outcome, message,
            Secure.Format(before), Secure.Format(after)).Run();

    internal async Task Finish(string id, string outcome, string message, object? before = null, object? after = null)
    {
        int count = await db.Sql("""
            update tide_ops.audit set outcome=$2,message=$3,prior=$4::jsonb,changed=$5::jsonb
            where request_id=$1 and outcome='pending'
            """, id, outcome, message, Secure.Format(before), Secure.Format(after)).Run();
        if (count != 1) throw new InvalidOperationException("未能完成审计。");
    }

    internal async Task<Actor?> Session(string digest, bool touch, CancellationToken ct)
    {
        const string valid = """
            s.digest=$1 and s.name=a.name and a.active
            and s.expires_at>now() and s.seen_at>now()-interval '30 minutes'
            """;
        var select = "select a.name,a.role,s.expires_at from tide_ops.session s,tide_ops.account a where " + valid;
        var update = "update tide_ops.session s set seen_at=now() from tide_ops.account a where " + valid +
            " returning a.name,a.role,s.expires_at";
        return (await db.Sql(touch ? update : select, digest)
            .Read(r => new Actor(r.GetString(0), r.GetString(1), digest, r.Time(2)), ct)).SingleOrDefault();
    }
}

internal sealed class AdminMonitor(AdminStore store, ITideOperations ops, ILogger<AdminMonitor> log) : BackgroundService
{
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await store.InitializeAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        int samples = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(10));
                await Sample(deadline.Token);
                if (samples++ % 240 == 0)
                {
                    await store.Data.Sql("""
                        delete from tide_ops.session where expires_at<now() or seen_at<now()-interval '30 minutes';
                        delete from tide_ops.confirmation where expires_at<now();
                        delete from tide_ops.invite where expires_at<now();
                        delete from tide_ops.throttle where reset_at<now();
                        delete from tide_ops.sample where at<now()-interval '14 days';
                        delete from tide_ops.node_sample where at<now()-interval '14 days';
                        """).Run(deadline.Token);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                log.LogWarning("管理后台采样暂时失败 ({Kind})，下个周期重试。", ex.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task Sample(CancellationToken ct)
    {
        var state = await ops.SnapshotAsync(ct);
        var queued = state.Rooms.Where(x => x.State is "queued").ToArray();
        double oldest = queued.Select(x => (DateTimeOffset.UtcNow - (x.QueuedAt ?? x.CreatedAt)).TotalSeconds)
            .DefaultIfEmpty(0).Max();
        await using var conn = await store.Data.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.Sql("""
            insert into tide_ops.sample(online,running,queued,average_cpu,worst_step,alerts,oldest_queue)
            values($1,$2,$3,$4,$5,$6,$7)
            """, state.Online, state.Rooms.Count(x => x.State == "running"), queued.Length,
            state.Nodes.Where(n => n.Healthy).Select(n => n.CpuPercent).DefaultIfEmpty().Average(),
            state.Nodes.Select(n => n.StepMs).DefaultIfEmpty().Max(),
            state.Nodes.Count(n => !n.Healthy || !n.Compatible || n.Warning.Length > 0) + state.Rooms.Count(r => r.Warning.Length > 0),
            Math.Max(oldest, 0)).Run(ct);
        foreach (var node in state.Nodes)
            await conn.Sql("""
                insert into tide_ops.node_sample(id,running,cpu,memory,step,timeout_pct,network,healthy,
                                                 step_p99,wait_p99,unit_used,unit_budget,entities)
                values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13)
                """, node.Id, node.Running, node.CpuPercent, node.MemoryMb, node.StepMs, node.TimeoutPercent,
                node.NetworkKbps, node.Healthy, node.Healthy ? node.StepP99Ms : null, node.Healthy ? node.WaitP99Ms : null,
                node.UnitUsed, node.UnitBudget, node.Healthy ? node.Entities : null).Run(ct);
        await tx.CommitAsync(ct);
    }
}
