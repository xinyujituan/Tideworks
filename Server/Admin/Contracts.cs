namespace Tide.Admin;

// All times are UTC. These records are intentionally projections: no game secrets,
// invite codes, password hashes, personal contact details or per-seat tickets.
public interface ITideOperations
{
    // Current nodes + active rooms (including waiting/queued) + 24h counters.
    Task<AdminSnapshot> SnapshotAsync(CancellationToken ct);

    // Search live and completed rooms by room/match id, player id/name or node.
    Task<AdminPage<AdminRoom>> RoomsAsync(string search, string state, int offset, int limit, CancellationToken ct);
    Task<AdminPage<AdminPlayer>> PlayersAsync(string search, int offset, int limit, CancellationToken ct);
    Task<AdminPlayerDetail?> PlayerAsync(string playerId, CancellationToken ct);
    // Return only completed, immutable replay data. Never include credentials.
    Task<AdminReplay?> ReplayAsync(string matchId, CancellationToken ct);

    // Validate target and state atomically. Action is one of AdminActions below.
    // Before/After values are stored verbatim in audit, no secrets allowed.
    Task<AdminOutcome> ExecuteAsync(AdminCommand command, CancellationToken ct);
}

// Optional extension to support servers where the lobby can filter both
// live records and match history by victory rule before pagination.
public interface IRoomModeSearch
{
    Task<AdminPage<AdminRoom>> RoomsAsync(string search, string state, int offset, int limit, int victory, CancellationToken ct);
}

public sealed record AdminPage<T>(T[] Items, int Total);
public sealed record AdminSnapshot(
    AdminNode[] Nodes, AdminRoom[] Rooms, int Online, int Active24h,
    int Starts24h, int Started24h, int Disconnects24h, int Reconnects24h,
    int HumanSeats24h, int Finished24h, double AverageSeconds24h,
    int Errors24h = 0);

public sealed record AdminNode(
    string Id, string Region, string Version, string Address,
    bool Healthy, bool Draining, int Capacity, int Running, int Reserved,
    double CpuPercent, double MemoryMb, double NetworkKbps, double StepMs,
    double TimeoutPercent, DateTimeOffset LastBeat, string Warning = "",
    int MaxCapacity = 0)
{
    public string Rules { get; init; } = "";
    public bool Compatible { get; init; } = true;
    public double? StepP99Ms { get; init; }
    public double? WaitP99Ms { get; init; }
    public int UnitUsed { get; init; }
    public int UnitBudget { get; init; }
    public int Entities { get; init; }
}

public sealed record AdminRoom(
    string Id, string Name, string State, string NodeId, string MatchId,
    int Map, DateTimeOffset CreatedAt, AdminSeat[] Seats,
    DateTimeOffset? QueuedAt = null, DateTimeOffset? StartedAt = null,
    DateTimeOffset? EndedAt = null, string Result = "", string Warning = "",
    bool ReplayAvailable = false, bool CanAbort = false)
{
    // Projected by the lobby before filtering or paging. The UI must never
    // compute a global rank from the rows visible on a particular page.
    public int QueuePosition { get; init; }
    public string QueueReason { get; init; } = "";
    public int UnitCost { get; init; }
    // The result remains authoritative even when the score leader surrendered.
    // Sparse team numbers index TeamScores directly. Empty means no sample.
    public int Victory { get; init; }
    public bool FreeAlliance { get; init; }
    public int[] TeamScores { get; init; } = [];
    public int ScoreTarget { get; init; }
    public string Rules { get; init; } = "";
}

public sealed record AdminSeat(
    string PlayerId, string Name, int Team, int Faction, bool Ai,
    bool Ready, string Result = "");
public sealed record AdminReplay(byte[] Data, string ContentType = "application/json", string Extension = "json");

public sealed record AdminPlayer(
    string Id, string Account, string Name, bool Online, DateTimeOffset CreatedAt,
    DateTimeOffset? LastLogin, int Matches, int Wins, DateTimeOffset? BannedUntil,
    string RoomId = "", bool IsTest = false);
public sealed record AdminPlayerDetail(
    AdminPlayer Player, AdminLogin[] Logins, AdminRoom[] Recent, AdminAppeal[] Appeals);
public sealed record AdminLogin(DateTimeOffset At, bool Success, string Device = "");
public sealed record AdminAppeal(string Id, DateTimeOffset At, string Text, string Reply = "");

public static class AdminActions
{
    public const string Drain = "node.drain", Resume = "node.resume", Capacity = "node.capacity";
    public const string Dissolve = "room.dissolve", Abort = "room.abort";
    public const string Kick = "player.kick", Ban = "player.ban", Unban = "player.unban",
        Notify = "player.notify", Reply = "player.reply";
}

// Target = node id, room id or player id; Value = capacity / ban minutes.
// Text = player notice or appeal reply. Reference = appeal id (or current match id for abort).
public sealed record AdminCommand(
    string Action, string Target, string Reason, string RequestId,
    int Value = 0, string Text = "", string Reference = "");
public sealed record AdminOutcome(bool Success, string Message, object? Before = null, object? After = null);

public sealed record TidePolicy(
    string Announcement, DateTimeOffset? MaintenanceFrom, DateTimeOffset? MaintenanceUntil,
    string MinimumVersion, int[] Maps, int StartingCredits, int MaxAiDifficulty,
    int MaxSeats, int Revision)
{
    public bool Maintenance => MaintenanceFrom <= DateTimeOffset.UtcNow && DateTimeOffset.UtcNow < MaintenanceUntil;
}

// Single-lobby authority: updates replace immutable snapshots; read Current on each new room.
public sealed class TidePolicies
{
    private volatile TidePolicy _current;
    internal string[] MapNames { get; }
    internal int[] MapCapacities { get; }

    public TidePolicies(string[]? names = null, int[]? capacities = null)
    {
        if ((names is null) != (capacities is null))
            throw new ArgumentException("地图名称和容量必须同时提供。");
        MapNames = names?.ToArray() ?? ["盐港浅滩","断帆潮门","锈礁环港","折光双堤","云塔高地","海眼回廊"];
        MapCapacities = capacities?.ToArray() ?? [2,2,4,4,8,8];
        if (MapNames.Length == 0 || MapNames.Length != MapCapacities.Length ||
            MapNames.Any(string.IsNullOrWhiteSpace) || MapCapacities.Any(n => n is < 2 or > 8))
            throw new ArgumentException("地图名称和席位清单不一致。");
        // Existing operators keep their explicit revisions, including any map restrictions.
        _current = new("", null, null, "1.0.0", Enumerable.Range(0, MapNames.Length).ToArray(), 1200, 3, 8, 1);
    }
    public TidePolicy Current => _current;
    internal void Replace(TidePolicy value) => _current = value;

    internal void Restore(TidePolicy value,bool systemDefault)
    {
        // Never write a map unknown to the previous release during startup.
        // The extension becomes durable only if an operator publishes a new revision.
        bool frontier=MapNames.Length==8 && MapNames[7]=="北境走廊" && MapCapacities[7]==8;
        if (frontier && systemDefault && value is {
                Revision:1, Announcement:"", MaintenanceFrom:null, MaintenanceUntil:null,
                MinimumVersion:"1.0.0", StartingCredits:1200, MaxAiDifficulty:3, MaxSeats:8,
                Maps:[0,1,2,3,4,5] or [0,1,2,3,4,5,6] })
            value=value with { Maps=[..value.Maps,7] };
        Replace(value);
    }
}
