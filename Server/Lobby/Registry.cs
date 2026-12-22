using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using Tide.Admin;
using Tide.Net;
using Tide.Sim;
using Tide.Wire;
using static Tide.Wire.Wire;

namespace Tide.Lobby;

// Private to the waiting roster. Offers are never part of match lineups or public rooms.
internal sealed record AllianceProposal(string Id,string From,string To,DateTimeOffset Until);

internal sealed class RoomRecord
{
    public Room Room { get; set; } = new();
    public AllianceProposal[] Proposals { get; set; } = [];
    public string Password { get; set; } = "";
    public string Lease { get; set; } = "";
    public string Boot { get; set; } = "";
    public string Version { get; set; } = Online.Version;
    public int AiLimit { get; set; } = 3;
    public int SeatLimit { get; set; } = 8;
    public int[] MapPool { get; set; } = [];
    public long[] Epochs { get; set; } = [];
    public int Disconnects { get; set; }
    public int Reconnects { get; set; }
    public int BenchmarkUnits { get; set; }
    public int Scenario { get; set; }
    public DateTimeOffset Created { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset Changed { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? Queued { get; set; }
    public DateTimeOffset? Reserved { get; set; }
    public DateTimeOffset? Started { get; set; }
    public DateTimeOffset? Ended { get; set; }
    public DateTimeOffset Advanced { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset Checkpoint { get; set; }
    public Dictionary<string, DateTimeOffset> Present { get; set; } = [];
    public int Cost { get; set; }

    public bool Contains(string id) => Room.slots.Any(s => s.id == id && s.ai == 0);
    public static bool Occupied(Slot slot) => slot.id.Length != 0 || slot.ai > 0;
    public IEnumerable<Slot> Humans() => Room.slots.Where(s => Occupied(s) && s.ai == 0);
    public bool Final() => Room.phase is "finished" or "void";
    public bool Allocated() => Room.phase is "reserved" or "loading" or "countdown" or "running" or "settling";
    public MatchConfig Config() => new()
    {
        map = Room.map, seed = Room.seed, credits = Room.credits,
        timeLimit = Room.timeLimit, victory = Room.victory,
        seats = Room.slots.Where(Occupied).Select(s => new Seat
        { name = s.name, team = s.team, faction = s.faction, ai = s.ai, style = s.style }).ToArray()
    };
    public bool Stalled(DateTimeOffset now) =>
        Room.phase is "running" or "settling" && (now - Advanced).TotalSeconds > 20;
}

internal sealed class Machine
{
    public required Beat Beat { get; set; }
    public DateTimeOffset LastBeat { get; set; }
    public DateTimeOffset Checkpoint { get; set; }
    public string[] Retired { get; set; } = [];
    public bool Drain { get; set; }
    public int Cap { get; set; }
    public string Warning { get; set; } = "";
    public int Capacity() => Cap <= 0 ? Beat.Capacity : Math.Min(Cap, Beat.Capacity);
    public bool Compatible => Beat.Version==Online.Version && Beat.Rules==World.RulesVersion;
    public bool OnlineNow(DateTimeOffset at) =>
        Beat.Ready && at - LastBeat < TimeSpan.FromSeconds(AdmissionSeconds);
    public bool Healthy(DateTimeOffset at) => OnlineNow(at) && Compatible;
    public string PressureReason() =>
        Beat.CpuPercent >= 84 ? "CPU 接近保护线" :
        Beat.P99Ms >= 40 ? "模拟耗时超出预算" :
        Beat.TimeoutPercent >= 3 ? "超时率超出预算" :
        Beat.SchedulingMs >= 40 ? "调度排队超过预算" :
        Beat.RttMs > 400 ? "控制链路延迟过高" : "";
}

internal sealed class Refused(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

// One short transaction per control-plane operation. A copy-on-write staging map keeps
// failed validation or failed COMMIT from leaking a partial update to readers.
internal sealed class Change(NpgsqlConnection connection, NpgsqlTransaction transaction,
    Dictionary<string, RoomRecord> rooms, Dictionary<string, Machine> nodes, Dictionary<string,string> membership)
{
    private readonly Dictionary<string, RoomRecord?> _editedRooms = [];
    private readonly Dictionary<string, Machine> _editedNodes = [];
    private readonly HashSet<string> _writeRooms = [];
    private readonly HashSet<string> _writeNodes = [];
    public IEnumerable<RoomRecord> Rooms => rooms.Where(p => !_editedRooms.ContainsKey(p.Key)).Select(p => p.Value)
        .Concat(_editedRooms.Values.OfType<RoomRecord>());
    public IEnumerable<Machine> Nodes => nodes.Where(p => !_editedNodes.ContainsKey(p.Key)).Select(p => p.Value)
        .Concat(_editedNodes.Values);
    public RoomRecord? Room(string id) => _editedRooms.TryGetValue(id, out var edit) ? edit : rooms.GetValueOrDefault(id);
    public RoomRecord? Of(string player)
    {
        // Most reads are presence polls. Inspect at most one committed roster
        // and the small set of rooms changed inside this transaction.
        if (membership.TryGetValue(player,out string? id) && Room(id) is {} room && room.Contains(player))
            return room;
        foreach (var change in _editedRooms.Values)
            if (change!=null && change.Contains(player)) return change;
        return null;
    }
    public Machine? Node(string id) => _editedNodes.GetValueOrDefault(id) ?? nodes.GetValueOrDefault(id);

    public RoomRecord Edit(RoomRecord record,bool durable=true)
    {
        if (durable) _writeRooms.Add(record.Room.id);
        if (_editedRooms.TryGetValue(record.Room.id, out var copy)) return copy ?? throw new InvalidOperationException();
        return _editedRooms[record.Room.id] = Clone(record);
    }
    public Machine Edit(Machine machine,bool durable=true)
    {
        if (durable) _writeNodes.Add(machine.Beat.Node);
        if (_editedNodes.TryGetValue(machine.Beat.Node, out var copy)) return copy;
        return _editedNodes[machine.Beat.Node] = Clone(machine);
    }
    public void Add(RoomRecord record) { _editedRooms.Add(record.Room.id, record); _writeRooms.Add(record.Room.id); }
    public void Add(Machine machine) { _editedNodes.Add(machine.Beat.Node, machine); _writeNodes.Add(machine.Beat.Node); }
    public void Remove(RoomRecord record) { _editedRooms[record.Room.id]=null; _writeRooms.Add(record.Room.id); }

    private NpgsqlCommand Command(string sql, params object?[] values)
    {
        var cmd = new NpgsqlCommand(sql, connection, transaction);
        foreach (var value in values) cmd.Parameters.Add(new NpgsqlParameter { Value = value ?? DBNull.Value });
        return cmd;
    }
    public async Task<int> Execute(string sql, params object?[] values)
    {
        await using var cmd = Command(sql, values);
        return await cmd.ExecuteNonQueryAsync();
    }
    public async Task<T[]> Query<T>(string sql, Func<NpgsqlDataReader,T> read, params object?[] values)
    {
        await using var cmd = Command(sql, values);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<T>();
        while (await reader.ReadAsync()) rows.Add(read(reader));
        return rows.ToArray();
    }
    public async Task<T?> Single<T>(string sql, Func<NpgsqlDataReader,T> read, params object?[] values)
    {
        var rows = await Query(sql, read, values);
        return rows.Length == 0 ? default : rows[0];
    }
    public Task<int> Event(string kind, RoomRecord record, int amount = 1, string detail = "") =>
        Execute("INSERT INTO tide_event(kind,room,match,node,amount,detail) VALUES ($1,$2,$3,$4,$5,$6)",
            kind, record.Room.id, record.Room.matchId, record.Room.nodeId, amount, detail);
    public Task<int> Notice(string player, string text, string room = "") =>
        Execute("INSERT INTO tide_notice(id,player,text,room) VALUES ($1,$2,$3,$4)", Id(), player, text, room);

    public async Task CommitAsync()
    {
        Dictionary<string,string>? roster=null;
        if (_writeRooms.Count>0)
        {
            roster=new();
            foreach (var id in _writeRooms)
            {
                if (_editedRooms[id] is not {} proposed) continue;
                foreach (var person in proposed.Humans())
                {
                    if (!roster.TryAdd(person.id,id) ||
                        membership.TryGetValue(person.id,out string? owner) && !_writeRooms.Contains(owner))
                        throw new Refused("IN_ROOM","玩家已在其他房间");
                }
            }
        }
        foreach (var id in _writeRooms)
        {
            var data=_editedRooms[id];
            if (data!=null) data.Checkpoint=DateTimeOffset.UtcNow;
            if (data == null) await Execute("DELETE FROM tide_room WHERE id=$1", id);
            else await Execute("""
                INSERT INTO tide_room(id,payload) VALUES ($1,$2::jsonb)
                ON CONFLICT (id) DO UPDATE SET payload=excluded.payload,updated=now()
                """, id, Serialize(data));
        }
        foreach (var id in _writeNodes)
        {
            var data=_editedNodes[id];
            data.Checkpoint=DateTimeOffset.UtcNow;
            await Execute("""
                INSERT INTO tide_node(id,payload) VALUES ($1,$2::jsonb)
                ON CONFLICT (id) DO UPDATE SET payload=excluded.payload,updated=now()
                """, id, Serialize(data));
        }

        await transaction.CommitAsync();
        if (roster!=null)
        {
            foreach (var id in _writeRooms)
                if (rooms.TryGetValue(id,out var previous))
                    foreach (var person in previous.Humans()) membership.Remove(person.id);
            foreach (var (player,id) in roster) membership[player]=id;
        }
        foreach (var (id, data) in _editedRooms)
        {
            if (data == null) rooms.Remove(id); else rooms[id] = data;
        }
        foreach (var (id, data) in _editedNodes) nodes[id] = data;
    }
}

internal sealed partial class Harbour(
    NpgsqlDataSource database, TidePolicies policies, IConfiguration configuration,
    ILogger<Harbour> log, IHostApplicationLifetime lifetime) : BackgroundService, ITideOperations, IRoomModeSearch
{
    private readonly Dictionary<string, RoomRecord> _rooms = [];
    private readonly Dictionary<string, Machine> _nodes = [];
    private readonly Dictionary<string,string> _membership = [];
    private readonly SemaphoreSlim _gate = new(1,1);
    private readonly string _keys = Path.GetFullPath(Required(configuration, "TIDE_NODE_KEYS"));
    private readonly bool _local = configuration["TIDE_LOCAL"] == "1";
    private readonly bool _test = configuration["TIDE_TEST"] == "1";
    private DateTimeOffset _boot = DateTimeOffset.UtcNow;
    private DateTimeOffset _retry;
    private bool _needsRecovery;
    private NpgsqlConnection _writer = null!;
    private volatile bool _ready;
    public bool Ready => _ready;
    private static void Check(bool ok, string code, string reason)
    {
        if (!ok) throw new Refused(code, reason);
    }

    private async Task ConnectWriter(CancellationToken cancellationToken)
    {
        // An advisory lock belongs to one physical PostgreSQL session. Never return this
        // connection to the shared web pool, including on a transient reconnect.
        var settings=new NpgsqlConnectionStringBuilder(Required(configuration,"TIDE_DB"))
            { Pooling=false,ApplicationName="TideCoordinator" };
        _writer=new NpgsqlConnection(settings.ConnectionString);
        await _writer.OpenAsync(cancellationToken);
        await using var lockWriter = new NpgsqlCommand("SELECT pg_try_advisory_lock(17311204, 47210)", _writer);
        if (await lockWriter.ExecuteScalarAsync(cancellationToken) is not true)
        {
            lifetime.StopApplication();
            throw new InvalidOperationException("本数据库已有大厅写入进程，拒绝双主。");
        }
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await ConnectWriter(cancellationToken);
        await using (var create = new NpgsqlCommand(
            "CREATE TABLE IF NOT EXISTS tide_migration (name text PRIMARY KEY,sha text NOT NULL,applied timestamptz NOT NULL DEFAULT now())", _writer))
            await create.ExecuteNonQueryAsync(cancellationToken);

        var assembly = Assembly.GetExecutingAssembly();
        foreach (string file in assembly.GetManifestResourceNames().Where(s => s.EndsWith(".sql")).Order())
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(file)!);
            string sql = (await reader.ReadToEndAsync(cancellationToken)).Replace("\r\n", "\n");
            await Apply(async c =>
            {
                var sha = await c.Single("SELECT sha FROM tide_migration WHERE name=$1", r => r.GetString(0), file);
                if (sha != null && sha != Hash(sql)) throw new InvalidDataException("已执行的数据库迁移内容被修改 " + file);
                if (sha == null)
                {
                    await c.Execute(sql);
                    await c.Execute("INSERT INTO tide_migration(name,sha) VALUES ($1,$2)", file, Hash(sql));
                }
                return true;
            }, cancellationToken);
        }
        await RestoreState(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    private async Task RestoreState(CancellationToken ct)
    {
        await using var tx=await _writer.BeginTransactionAsync(ct);
        var change=new Change(_writer,tx,_rooms,_nodes,_membership);
        var rooms=await change.Query("SELECT payload::text FROM tide_room", r=>Deserialize<RoomRecord>(r.GetString(0)));
        var nodes=await change.Query("SELECT payload::text FROM tide_node", r=>Deserialize<Machine>(r.GetString(0)));
        await tx.CommitAsync(ct);
        _rooms.Clear();
        _nodes.Clear();
        _membership.Clear();
        foreach (var r in rooms)
        {
            _rooms.Add(r.Room.id,r);
            foreach (var person in r.Humans()) _membership.Add(person.id,r.Room.id);
        }
        foreach (var n in nodes)
        {
            // A stale checkpoint is not evidence of a currently reachable node. Require
            // a fresh heartbeat before admission while preserving existing assignments.
            n.Beat=n.Beat with { Ready=false };
            _nodes.Add(n.Beat.Node,n);
        }
        _boot=DateTimeOffset.UtcNow;
        _needsRecovery=false;
        _ready = true;
        log.LogInformation("大厅已恢复 {RoomCount} 个房间、{NodeCount} 个节点记录", _rooms.Count, _nodes.Count);
    }

    private async Task<T> Apply<T>(Func<Change,Task<T>> work, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_needsRecovery)
            {
                if (DateTimeOffset.UtcNow<_retry) throw new Refused("TEMP","大厅正在恢复数据库连接");
                await _writer.DisposeAsync();
                await ConnectWriter(lifetime.ApplicationStopping);
                await RestoreState(lifetime.ApplicationStopping);
            }
            if (_writer.State!=System.Data.ConnectionState.Open)
                throw new IOException("数据库单写者已断开");
            await using var transaction = await _writer.BeginTransactionAsync();
            var change = new Change(_writer, transaction, _rooms, _nodes, _membership);
            var result = await work(change);
            await change.CommitAsync();
            return result;
        }
        catch (Exception ex) when (ex is NpgsqlException or IOException ||
            ex is InvalidOperationException && _writer.State!=System.Data.ConnectionState.Open)
        {
            // Lost commit acknowledgement: never issue leases from an unconfirmed cache.
            // Acquire a new session lock and reload the durable state before resuming.
            _ready = false;
            _needsRecovery=true;
            _retry=DateTimeOffset.UtcNow.AddMilliseconds(450);
            log.LogError("数据库连接中断，暂停分配并恢复。{Type} {Code} {Inner}",
                ex.GetType().Name, (ex as PostgresException)?.SqlState, ex.InnerException?.GetType().Name);
            throw;
        }
        finally { _gate.Release(); }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await Apply(Maintain, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError("调度周期失败 {Type} {Location}", ex.GetType().Name, ex.StackTrace); }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _ready = false;
        await base.StopAsync(cancellationToken);
        await _gate.WaitAsync(cancellationToken);
        try { if (_writer != null) await _writer.DisposeAsync(); }
        finally { _gate.Release(); }
    }
}

