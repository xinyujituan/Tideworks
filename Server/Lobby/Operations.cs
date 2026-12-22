using Npgsql;
using Tide.Admin;
using Tide.Net;
using Tide.Sim;
using static Tide.Wire.Wire;
using static Tide.Lobby.RoomRecord;

namespace Tide.Lobby;

internal sealed partial class Harbour
{
    private static AdminRoom Projection(Room room, DateTimeOffset created, DateTimeOffset? queued,
        DateTimeOffset? started, DateTimeOffset? ended, bool stalled)
    {
        bool finished = room.phase=="finished";
        string outcome = room.phase=="void" ? "作废" : !finished ? "" : room.winner<0 ? "平局" :
            $"{(room.freeAlliance ? "同盟" : "队伍")} {room.winner+1} 胜";
        return new AdminRoom(room.id,room.name,room.phase,room.nodeId,room.matchId,room.map,created,
            room.slots.Where(Occupied).Select(s=>new AdminSeat(s.id,s.name,s.team,s.faction,s.ai>0,s.ready,
                !finished ? "" : room.winner<0 ? "平" : room.winner==s.team ? "胜" : "负")).ToArray(),
            queued,started,ended,outcome,stalled ? "超过 20 秒未推进" : room.reason,finished,stalled)
        {
            Victory=room.victory, Rules=room.rules, FreeAlliance=room.freeAlliance,
            TeamScores=room.scores,
            ScoreTarget=room.victory==TideLine.Mode ? TideLine.Goal : 0
        };
    }
    private static AdminRoom Projection(RoomRecord r) =>
        Projection(r.Room,r.Created,r.Queued,r.Started,r.Ended,r.Stalled(DateTimeOffset.UtcNow)) with
        {
            UnitCost=r.Allocated() || r.Room.phase=="queued" ? r.Cost : 0
        };

    private static IEnumerable<AdminRoom> ProjectOpenRooms(Change db, IEnumerable<RoomRecord> records)
    {
        // Page/search filters must never renumber the waiting list. Avoid a
        // second sort of all rooms for pages that only contain active games.
        Dictionary<string,int>? positions=null;
        QueueCapacity capacity=default;
        foreach (var r in records)
        {
            var room=Projection(r);
            if (room.State=="queued")
            {
                if (positions==null)
                {
                    positions=QueueOrder(db).Select((v,i)=>(v.Room.id,Position:i+1))
                        .ToDictionary(x=>x.id,x=>x.Position);
                    capacity=QueueCapacity.Read(db, DateTimeOffset.UtcNow);
                }
                room=room with { QueuePosition=positions[room.Id], QueueReason=capacity.Reason(r) };
            }
            yield return room;
        }
    }

    private static AdminNode ProjectNode(Change db, Machine m)
    {
        var beat = m.Beat;
        var assigned = db.Rooms.Where(r=>r.Allocated() && r.Room.nodeId==beat.Node).ToArray();
        int reserved = assigned.Count(r=>r.Room.phase=="reserved");
        bool healthy = m.OnlineNow(DateTimeOffset.UtcNow);
        string warning = !healthy ? "节点离线或未就绪" :
            !m.Compatible ? "旧版节点，只保留已有对局" : m.Warning;
        bool sampled=beat.Rooms.Any(r=>r.Stats?.Samples>0);
        return new AdminNode(beat.Node,beat.Region,beat.Version,beat.Url,healthy,m.Drain,m.Capacity(),
            assigned.Length-reserved,reserved,beat.CpuPercent,beat.MemoryMb,beat.NetworkKbps,beat.StepMs,
            beat.TimeoutPercent,m.LastBeat,warning,beat.Capacity)
        {
            Rules=beat.Rules, Compatible=m.Compatible,
            StepP99Ms=sampled ? beat.P99Ms:null, WaitP99Ms=sampled ? beat.SchedulingMs:null,
            UnitUsed=assigned.Sum(r=>r.Cost), UnitBudget=beat.UnitBudget,
            Entities=beat.Rooms.Sum(r=>r.Entities)
        };
    }

    public Task<AdminSnapshot> SnapshotAsync(CancellationToken ct) => Apply(async db =>
    {
        var counts = (await db.Query("""
            SELECT kind,sum(amount)::integer FROM tide_event WHERE at>now()-interval '24 hours' GROUP BY kind
            """, r=>(kind:r.GetString(0),amount:r.GetInt32(1)))).ToDictionary(v=>v.kind,v=>v.amount);
        var stats = await db.Single("""
            SELECT count(*)::integer,coalesce(avg(ticks)/20,0)::double precision FROM tide_match
            WHERE outcome='finished' AND ended>now()-interval '24 hours'
            """, r=>(finished:r.GetInt32(0),duration:r.GetDouble(1)));
        var players = await db.Query("""
            SELECT id,(expires>now() AND seen>now()-interval '45 seconds') IS TRUE
            FROM tide_player WHERE seen>now()-interval '24 hours'
            """,r=>(id:r.GetString(0),online:r.GetBoolean(1)));
        var online = players.Where(p=>p.online).Select(p=>p.id).ToHashSet();
        foreach (var r in db.Rooms.Where(r=>r.Allocated()))
            foreach (var p in r.Humans().Where(s=>s.online)) online.Add(p.id);
        return new AdminSnapshot(
            db.Nodes.OrderBy(n=>n.Beat.Node).Select(n=>ProjectNode(db,n)).ToArray(),
            ProjectOpenRooms(db,db.Rooms.Where(r=>!r.Final()).OrderByDescending(r=>r.Created)).ToArray(),
            online.Count,players.Length,counts.GetValueOrDefault("start"),counts.GetValueOrDefault("started"),
            counts.GetValueOrDefault("disconnect"),counts.GetValueOrDefault("reconnect"),counts.GetValueOrDefault("seats"),
            stats.finished,stats.duration,counts.GetValueOrDefault("void")+counts.GetValueOrDefault("load-failed")+counts.GetValueOrDefault("release"));
    },ct);

    private static AdminRoom ReadCompleted(NpgsqlDataReader reader)
    {
        var room = Deserialize<Room>(reader.GetString(0));
        DateTimeOffset? started = reader.IsDBNull(1) ? null : reader.GetDateTime(1);
        DateTimeOffset ended = reader.GetDateTime(2);
        return Projection(room,started ?? ended,null,started,ended,false);
    }

    public Task<AdminPage<AdminRoom>> RoomsAsync(string search,string state,int offset,int limit,CancellationToken ct) =>
        RoomsAsync(search,state,offset,limit,-1,ct);

    public Task<AdminPage<AdminRoom>> RoomsAsync(string search,string state,int offset,int limit,int victory,
        CancellationToken ct) => Apply(async db =>
    {
        bool Match(string value) => value.Contains(search,StringComparison.OrdinalIgnoreCase);
        var ordered = state=="queued" ? QueueOrder(db) : db.Rooms.OrderByDescending(r=>r.Created);
        var pending = ordered.Where(r=>!r.Final() && (state.Length==0 || r.Room.phase==state) &&
            (victory==-1 || r.Room.victory==victory) &&
            (Match(r.Room.id) || Match(r.Room.name) || Match(r.Room.matchId) || Match(r.Room.nodeId) ||
             r.Humans().Any(s=>Match(s.id) || Match(s.name)))).ToArray();
        var result = ProjectOpenRooms(db,pending.Skip(offset).Take(limit)).ToList();
        int historic = 0;
        if (state is "" or "finished" or "void")
        {
            const string filter = """
                FROM tide_match m WHERE ($1='' OR m.outcome=$1)
                AND ($3=-1 OR coalesce((m.lineup->>'victory')::int,0)=$3)
                AND ($2='' OR strpos(lower(m.id),lower($2))>0 OR strpos(lower(m.room),lower($2))>0
                OR strpos(lower(m.node),lower($2))>0 OR strpos(lower(m.lineup->>'name'),lower($2))>0
                OR EXISTS(SELECT 1 FROM jsonb_array_elements(m.lineup->'slots') s
                    WHERE strpos(lower(s->>'name'),lower($2))>0 OR strpos(lower(s->>'id'),lower($2))>0))
                """;
            historic = await db.Single("SELECT count(*)::int "+filter,r=>r.GetInt32(0),state,search,victory);
            if (result.Count<limit && historic>0)
                result.AddRange(await db.Query("SELECT lineup::text,started,ended "+filter+
                    " ORDER BY ended DESC,m.id OFFSET $4 LIMIT $5", ReadCompleted,state,search,victory,Math.Max(0,offset-pending.Length),limit-result.Count));
        }
        return new AdminPage<AdminRoom>(result.ToArray(),pending.Length+historic);
    },ct);

    private const string AdminPlayerFields = """
        SELECT id,account,nickname,(expires>now() AND seen>now()-interval '45 seconds') IS TRUE,
            created,last_login,games,wins,banned_until,test
        FROM tide_player
        """;
    private static AdminPlayer ReadPlayer(Change db,NpgsqlDataReader r)
    {
        string id = r.GetString(0), account = r.GetString(1);
        var room = db.Of(id);
        bool playing = room?.Allocated()==true && room.Humans().Any(s=>s.id==id && s.online);
        return new AdminPlayer(id, account[..1]+"***"+account[^1..],r.GetString(2),playing||r.GetBoolean(3),
            r.GetDateTime(4),r.IsDBNull(5)?null:r.GetDateTime(5),r.GetInt32(6),r.GetInt32(7),
            r.IsDBNull(8)?null:r.GetDateTime(8),room?.Room.id??"",r.GetBoolean(9));
    }

    public Task<AdminPage<AdminPlayer>> PlayersAsync(string search,int offset,int limit,CancellationToken ct) => Apply(async db =>
    {
        const string filter = " WHERE ($1='' OR strpos(lower(id),lower($1))>0 OR strpos(lower(nickname),lower($1))>0 OR account=lower($1))";
        int count = await db.Single("SELECT count(*)::int FROM tide_player"+filter,r=>r.GetInt32(0),search);
        var items = await db.Query(AdminPlayerFields+filter+" ORDER BY created DESC OFFSET $2 LIMIT $3",
            r=>ReadPlayer(db,r),search,offset,limit);
        return new AdminPage<AdminPlayer>(items,count);
    },ct);

    public Task<AdminPlayerDetail?> PlayerAsync(string playerId,CancellationToken ct) => Apply<AdminPlayerDetail?>(async db =>
    {
        var player = await db.Single(AdminPlayerFields+" WHERE id=$1",r=>ReadPlayer(db,r),playerId);
        if (player == null) return null;
        var logins = await db.Query("SELECT at,success,device FROM tide_login WHERE player=$1 ORDER BY at DESC LIMIT 50",
            r=>new AdminLogin(r.GetDateTime(0),r.GetBoolean(1),r.GetString(2)),playerId);
        var matches = await db.Query("""
            SELECT m.lineup::text,m.started,m.ended FROM tide_match m JOIN tide_result r ON r.match=m.id
            WHERE r.player=$1 ORDER BY m.ended DESC LIMIT 30
            """,ReadCompleted,playerId);
        var appeals = await db.Query("SELECT id,at,text,reply FROM tide_appeal WHERE player=$1 ORDER BY at DESC LIMIT 50",
            r=>new AdminAppeal(r.GetString(0),r.GetDateTime(1),r.GetString(2),r.GetString(3)),playerId);
        return new AdminPlayerDetail(player,logins,matches,appeals);
    },ct);

    public async Task<AdminReplay?> ReplayAsync(string matchId,CancellationToken ct)
    {
        await using var cmd = database.CreateCommand("SELECT replay FROM tide_match WHERE id=$1 AND outcome='finished'");
        cmd.Parameters.AddWithValue(matchId);
        return await cmd.ExecuteScalarAsync(ct) is byte[] data ? new AdminReplay(Tide.Wire.ReplayArchive.Bytes(data)) : null;
    }

    public async Task<AdminOutcome> ExecuteAsync(AdminCommand command,CancellationToken ct)
    {
        try
        {
            return await Apply(async db =>
            {
                string target = command.Target;
                if (command.Action is AdminActions.Drain or AdminActions.Resume or AdminActions.Capacity)
                {
                    var machine = db.Node(target) ?? throw new Refused("NODE","节点不存在");
                    var before = ProjectNode(db,machine);
                    var edit = db.Edit(machine);
                    if (command.Action == AdminActions.Capacity)
                    {
                        Check(command.Value>0 && command.Value<=edit.Beat.Capacity,"CAP","上限超出节点声明容量");
                        edit.Cap = command.Value;
                    }
                    else edit.Drain = command.Action == AdminActions.Drain;
                    return new AdminOutcome(true,"接局设置已生效，现有对局不迁移",before,ProjectNode(db,edit));
                }
                if (command.Action is AdminActions.Dissolve or AdminActions.Abort)
                {
                    var room = db.Room(target) ?? throw new Refused("ROOM","房间不存在");
                    var before = Projection(room);
                    if (command.Action == AdminActions.Dissolve)
                    {
                        Check(room.Room.phase is "waiting" or "queued","PHASE","仅可解散等待或排队房间");
                        foreach (var s in room.Humans()) await db.Notice(s.id,"房间已由管理员解散");
                        db.Remove(room);
                        return new AdminOutcome(true,"已解散并通知玩家",before,new { state="closed" });
                    }
                    Check(command.Reference==room.Room.matchId && before.CanAbort,"PHASE","对局已恢复或状态改变，禁止终止");
                    await Abort(db,room,"异常对局终止，不计战绩");
                    return new AdminOutcome(true,"异常对局已作废",before,Projection(db.Room(target)!));
                }

                var player = await db.Single(AdminPlayerFields+" WHERE id=$1",r=>ReadPlayer(db,r),target)
                             ?? throw new Refused("PLAYER","玩家不存在");
                switch (command.Action)
                {
                    case AdminActions.Kick: case AdminActions.Ban:
                        bool ban = command.Action == AdminActions.Ban;
                        if (ban) Check(command.Value is >=1 and <=5256000,"VALUE","封禁时间无效");
                        long epoch = await db.Single("""
                            UPDATE tide_player SET session_hash=NULL,expires=now(),epoch=epoch+1,
                            banned_until=CASE WHEN $2 THEN now()+make_interval(mins=>$3) ELSE banned_until END
                            WHERE id=$1 RETURNING epoch
                            """,r=>r.GetInt64(0),target,ban,command.Value);
                        Rotate(db,target,epoch);
                        var room = db.Of(target);
                        if (room != null && room.Room.phase is "waiting" or "queued" or "reserved")
                            Leave(db,db.Edit(room),target);
                        await db.Notice(target,ban ? "账号曾被限时封禁，可联系运营申诉" : "上次会话由管理员结束");
                        break;
                    case AdminActions.Unban:
                        await db.Execute("UPDATE tide_player SET banned_until=NULL WHERE id=$1",target);
                        await db.Notice(target,"账号已解除限制");
                        break;
                    case AdminActions.Notify:
                        await db.Notice(target,Clean(command.Text,600));
                        break;
                    case AdminActions.Reply:
                        string text = Clean(command.Text,600);
                        int changed = await db.Execute("""
                            UPDATE tide_appeal SET reply=$1,replied_at=now()
                            WHERE player=$2 AND id=$3 AND replied_at IS NULL
                            """,text,target,command.Reference);
                        Check(changed==1,"APPEAL","申诉不存在或已回复");
                        await db.Notice(target,"申诉回复 · "+text);
                        break;
                    default: throw new Refused("OP","不支持的操作");
                }
                var after = await db.Single(AdminPlayerFields+" WHERE id=$1",r=>ReadPlayer(db,r),target);
                return new AdminOutcome(true,"操作成功",player,new { player=after,command.Reference,command.Text });
            },ct);
        }
        catch (Refused refused) { return new AdminOutcome(false,refused.Message); }
    }
}

