using System.Security.Cryptography;
using System.Text.Json;
using Tide.Net;
using Tide.Sim;
using Tide.Wire;
using static Tide.Wire.Wire;
using static Tide.Lobby.RoomRecord;

namespace Tide.Lobby;

internal sealed partial class Harbour
{
    private string KeyFile(string id)
    {
        Check(ValidId(id), "NODE", "节点身份格式不正确");
        return Path.Combine(_keys,id + ".secret");
    }
    public bool NodeAuthorized(string id, string bearer)
    {
        if (!ValidId(id) || id!=id.ToUpperInvariant() || string.IsNullOrEmpty(bearer)) return false;
        try { return Same(Convert.ToBase64String(Secret(KeyFile(id))),bearer); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidDataException) { return false; }
    }

    private string SignTicket(Ticket body, string node)
    {
        try { return Tide.Wire.Wire.Sign(body,Secret(KeyFile(node))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidDataException)
        { throw new Refused("NODE","节点身份配置暂不可用"); }
    }

    private async Task<bool> Maintain(Change db)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        foreach (var old in db.Rooms.ToArray())
        {
            var room = old.Room;
            if (old.Final() && now-old.Ended > TimeSpan.FromMinutes(15))
            {
                db.Remove(old);
                continue;
            }
            if (room.phase is "waiting" or "queued")
            {
                if (!CurrentRules(old))
                {
                    if (room.phase=="queued") await db.Event("cancel",old);
                    var reset=db.Edit(old);
                    Waiting(reset,"地图或规则已更新，请使用新版重新准备");
                    reset.Room.quick=false;
                    continue;
                }
                foreach (var s in old.Humans().ToArray())
                {
                    DateTimeOffset last = old.Present.GetValueOrDefault(s.id, old.Created);
                    if (now - last > TimeSpan.FromSeconds(120) && now-_boot > TimeSpan.FromSeconds(15))
                    {
                        var rec = db.Edit(old);
                        if (rec.Contains(s.id)) Leave(db, rec, s.id);
                    }
                    else if (s.online && now - last > TimeSpan.FromSeconds(20))
                    {
                        var rec = db.Edit(old);
                        var target = rec.Room.slots[s.slot];
                        target.online = false;
                        if (room.phase == "waiting") target.ready = false;
                    }
                }
                continue;
            }
            if (!old.Allocated()) continue;
            var node = db.Node(room.nodeId);
            bool lost = node == null || node.Beat.Boot != old.Boot || now-node.LastBeat > TimeSpan.FromSeconds(ExpireSeconds);
            if (room.phase == "reserved" && (now-old.Reserved > TimeSpan.FromSeconds(8) || lost))
            {
                await Release(db,old, "预留超时，重新排队");
                continue;
            }
            if (lost && now-_boot > TimeSpan.FromSeconds(18))
            {
                await Abort(db,old, "节点心跳中断，对局作废且不计战绩");
                continue;
            }
            if (room.phase is "loading" or "countdown" && now-old.Reserved > TimeSpan.FromSeconds(55))
            {
                await db.Event("load-failed",old);
                Waiting(db.Edit(old),"加载超时，请检查网络后重新准备");
            }
        }
        if (!policies.Current.Maintenance)
        {
            var waiting = QueueOrder(db).ToArray();
            if (waiting.Length == 0) return true;
            var used = db.Rooms.Where(r=>r.Allocated()).GroupBy(r=>r.Room.nodeId)
                .ToDictionary(g=>g.Key,g=>(count:g.Count(),cost:g.Sum(r=>r.Cost)));
            foreach (var record in waiting)
            {
                var node = Candidate(db,record,now,used);
                if (node == null) continue;
                var r = db.Edit(record);
                r.Room.nodeId = node.Beat.Node;
                var load = used.GetValueOrDefault(node.Beat.Node);
                used[node.Beat.Node]=(load.count+1,load.cost+r.Cost);
                r.Reserved = r.Changed = now;
                r.Boot = node.Beat.Boot;
                r.Lease = Id();
                r.Room.phase = "reserved";
                r.Room.reason = "";
                await db.Event("reserve",r);
                log.LogInformation("预留 房间 {Room} 对局 {Match} 节点 {Node} 预算 {Budget}",
                    r.Room.id,r.Room.matchId,r.Room.nodeId,r.Cost);
            }
        }
        return true;
    }

    private static Machine? Candidate(Change db, RoomRecord room, DateTimeOffset now,
        Dictionary<string,(int count,int cost)> used)
    {
        // Physical room count, anticipated simulation load and runtime headroom are separate budgets.
        var candidates =
            from n in db.Nodes
            where !n.Drain && n.Healthy(now) && n.Beat.Version == room.Version && n.Beat.Rules==room.Room.rules && n.PressureReason().Length == 0
            let load = used.GetValueOrDefault(n.Beat.Node)
            where load.count < n.Capacity() && load.cost + room.Cost <= n.Beat.UnitBudget
            let mismatch = room.Room.region.Length != 0 && n.Beat.Region != room.Room.region
            let score = (mismatch ? 5.0 : 0.0) + 0.75 * load.count/n.Capacity()
                + 0.65 * (load.cost+room.Cost)/n.Beat.UnitBudget + n.Beat.P99Ms/80.0
                + n.Beat.RttMs/500.0 + n.Beat.CpuPercent/200.0
            orderby score,n.Beat.Node
            select n;
        return candidates.FirstOrDefault();
    }

    private static async Task Release(Change db, RoomRecord old, string reason)
    {
        var rec = db.Edit(old);
        await db.Event("release",rec,1,reason);
        rec.Room.phase = "queued";
        rec.Room.reason = reason;
        rec.Room.nodeId = rec.Boot = rec.Lease = "";
        rec.Reserved = null;
    }

    private static bool BoundTo(RoomRecord r, string node, string boot, string lease) =>
        r.Room.nodeId == node && r.Boot == boot && r.Lease == lease && lease.Length != 0;

    public Task<LeaseResponse> Heartbeat(Beat beat, CancellationToken ct) => Apply(async db =>
    {
        Check(ValidId(beat.Node) && ValidId(beat.Boot) && beat.Capacity is >0 and <=10000 &&
            beat.UnitBudget is >= 300 and <= 100000000 && beat.Rooms is { Length: <= 10000 } &&
            beat.Version is { Length: <= 32 } && beat.Rules is { Length: >0 and <=32 } && beat.Region is { Length: <= 48 },
            "BEAT","无效节点声明");
        _ = CheckUrl(beat.Url, _local);
        var now = DateTimeOffset.UtcNow;
        var previous = db.Node(beat.Node);
        Machine machine;
        if (previous == null)
        {
            machine = new Machine { Beat = beat, LastBeat = now };
            db.Add(machine);
            log.LogInformation("新节点 {Node} 区域 {Region} 版本 {Version} 上限 {Capacity}",
                beat.Node,beat.Region,beat.Version,beat.Capacity);
        }
        else
        {
            bool durable=previous.Beat.Boot!=beat.Boot || previous.Beat.Url!=beat.Url ||
                previous.Beat.Version!=beat.Version || previous.Beat.Rules!=beat.Rules || previous.Beat.Capacity!=beat.Capacity ||
                now-previous.Checkpoint>=TimeSpan.FromSeconds(6);
            machine = db.Edit(previous,durable);
            if (machine.Beat.Boot != beat.Boot)
            {
                Check(!machine.Retired.Contains(beat.Boot) && now-machine.LastBeat>TimeSpan.FromSeconds(4),
                    "BUSY","该身份已有活跃节点或此进程已过期");
                machine.Retired = machine.Retired.Append(machine.Beat.Boot).TakeLast(64).ToArray();
                foreach (var old in db.Rooms.Where(r=>r.Allocated() && r.Room.nodeId==beat.Node).ToArray())
                {
                    if (old.Room.phase == "reserved") await Release(db,old,"节点重启，重新排队");
                    else await Abort(db,old,"节点重启，对局作废且不计战绩");
                }
            }
            machine.Beat = beat;
            machine.LastBeat = now;
        }
        machine.Warning = machine.PressureReason();

        var grants = new List<Grant>();
        var byMatch = beat.Rooms!.ToDictionary(r=>r.MatchId);
        foreach (var old in db.Rooms.Where(r=>r.Allocated() && r.Room.nodeId==beat.Node && r.Boot==beat.Boot).ToArray())
        {
            byMatch.TryGetValue(old.Room.matchId,out var status);
            if (status != null && !BoundTo(old,beat.Node,beat.Boot,status.Lease)) status = null;
            if (old.Room.phase == "reserved")
            {
                if (now-old.Reserved > TimeSpan.FromSeconds(8))
                {
                    await Release(db,old,"创建对局超时，重新排队");
                    continue;
                }
                if (status == null)
                {
                    grants.Add(new Grant(old.Room.matchId,old.Lease,false,old.Room.takeover,old.Config(),old.Epochs,
                        _test ? old.BenchmarkUnits : 0, old.Scenario));
                    continue;
                }
                if (status.Phase != "reserved" || status.Fault.Length != 0)
                {
                    await db.Event("load-failed",old);
                    Waiting(db.Edit(old),"节点加载失败，请重试");
                    continue;
                }
                var confirmed = db.Edit(old);
                confirmed.Room.phase = "loading";
                confirmed.Changed = now;
                await db.Event("allocated",confirmed);
                log.LogInformation("确认 房间 {Room} 对局 {Match} 节点 {Node}",
                    confirmed.Room.id,confirmed.Room.matchId,beat.Node);
            }
            else if (status == null)
            {
                // A confirmed world cannot be recreated from initial configuration.
                await Abort(db,old,"原节点已丢失对局，对局作废且不计战绩");
                continue;
            }
            else if (status.Fault.Length > 0)
            {
                if (old.Room.phase is "loading" or "countdown" && status.Tick==0)
                {
                    await db.Event("load-failed",old);
                    Waiting(db.Edit(old),"加载超时或失败，请重新准备");
                }
                else await Abort(db,old, status.Fault=="archive"
                    ? "终局回放未能归档，本局作废且不计战绩" : "对局模拟异常，本局作废且不计战绩");
                continue;
            }
            else if (status.Phase is "loading" or "countdown" or "running" or "settling")
            {
                bool durable=old.Room.phase!=status.Phase || old.Disconnects!=status.Disconnects ||
                    old.Reconnects!=status.Reconnects || now-old.Checkpoint>=TimeSpan.FromSeconds(8);
                var update = db.Edit(old,durable);
                if (status.Tick > update.Room.ticks) update.Advanced = now;
                if (update.Room.phase != status.Phase) update.Changed = now;
                update.Room.phase = status.Phase;
                update.Room.ticks = status.Tick;
                if (update.Room.victory==TideLine.Mode && status.Phase is "running" or "settling" &&
                    status.TeamScores is {Length:8} && status.TeamScores.All(x=>x is >=0 and <=TideLine.Goal))
                    update.Room.scores = status.TeamScores;
                if (update.Started == null && status.Phase is "running" or "settling")
                {
                    update.Started = update.Advanced = now;
                    await db.Event("started",update);
                }
                if (status.Disconnects>update.Disconnects)
                    await db.Event("disconnect",update,status.Disconnects-update.Disconnects);
                if (status.Reconnects>update.Reconnects)
                    await db.Event("reconnect",update,status.Reconnects-update.Reconnects);
                update.Disconnects = status.Disconnects;
                update.Reconnects = status.Reconnects;
                foreach (var player in update.Humans())
                {
                    if ((uint)player.seat < status.Progress.Length) player.progress=status.Progress[player.seat];
                    if ((uint)player.seat < status.Connected.Length)
                    {
                        player.online=status.Connected[player.seat];
                        if (player.online) update.Present[player.id]=now;
                    }
                }
            }
            grants.Add(new Grant(old.Room.matchId,old.Lease,true,old.Room.takeover,null,old.Epochs));
        }
        return new LeaseResponse(grants.ToArray(),machine.Drain,machine.Capacity());
    },ct);

    private readonly SemaphoreSlim _inspectors=new(Math.Clamp(Environment.ProcessorCount/2,1,3));

    // Return only the small verified summary. The complete command list must not
    // be captured by closures waiting for the single database writer.
    private static (string simulation,MatchConfig config,int[] scores) CheckReceipt(Settlement submission)
    {
        var replay=ReplayArchive.Decode(submission.Replay);
        Check(replay.version == 1 && replay.tick == submission.Ticks && replay.config != null &&
            replay.config.Validate().Length == 0 && replay.tick >= 0 &&
            replay.tick <= replay.config.timeLimit * World.Hz && replay.keys is {Length: >0 and <=24} &&
            replay.actions is {Length: <=2000000} && submission.Winner is >= -1 and <= 7,"RESULT","回放摘要不符");
        var last=replay.keys![^1];
        Check(last.tick==replay.tick && last.hash==replay.hash && last.actionCount==replay.actions!.Length &&
            !string.IsNullOrWhiteSpace(last.full),"RESULT","末帧摘要与回放不符");
        var terminal=FrameCodec.Decode(Convert.FromBase64String(last.full));
        var layout=replay.config!;
        bool airOps=AirRules(replay.simulation);
        bool traffic=TrafficRules(replay.simulation);
        bool combinedArms=CombinedRules(replay.simulation);
        bool nations=NationRules(replay.simulation);
        bool barracks=nations || replay.simulation is "1.4.0" or "1.4.1";
        Check(terminal.ended && terminal.seat==-1 && terminal.winner==submission.Winner &&
            terminal.tick==submission.Ticks && terminal.map==layout.map && terminal.seed==layout.seed &&
            terminal.timeLimit==layout.timeLimit && terminal.victory==layout.victory &&
            layout.mission==0 && terminal.story.id==0 &&
            terminal.UsesLogistics==(replay.simulation==World.RulesVersion) &&
            terminal.UsesOperations==OperationRules(replay.simulation) &&
            terminal.UsesVeterancy==VeteranRules(replay.simulation) &&
            terminal.UsesFieldDamage==FieldRules(replay.simulation) &&
            terminal.UsesFrontline==FrontlineRules(replay.simulation) &&
            terminal.UsesTowerRange==TowerRules(replay.simulation) &&
            terminal.UsesRefinerySlots==RefineryRules(replay.simulation) &&
            terminal.UsesManeuvers==ManeuverRules(replay.simulation) && terminal.UsesAirOps==airOps && terminal.UsesTraffic==traffic && terminal.UsesCombinedArms==combinedArms &&
            terminal.UsesNations==nations && terminal.UsesBarracks==barracks &&
            (uint)layout.map<MapCount(replay.simulation) && (KnowsTown(replay.simulation) || layout.victory!=TideLine.Mode) &&
            terminal.players.Length==layout.seats.Length, "RESULT","终局状态与成绩不符");
        // Compare immutable battle seats, never join order or mutable AI takeover.
        for (int i=0;i<layout.seats.Length;++i)
        {
            var frozen=layout.seats[i];
            var actual=terminal.players[i];
            Check(actual.team==frozen.team && actual.faction==frozen.faction,
                "RESULT","终局席位与开局阵容不一致");
        }
        // An authenticated node archive is authoritative even if its last
        // score change happened after the most recent heartbeat. A team may
        // surrender while ahead, so the winning team cannot be inferred here.
        if (layout.victory==TideLine.Mode)
        {
            Check(terminal.nodes.Length==TideLine.Count && terminal.scores.Length==8 &&
                terminal.scores.Select((v,i)=>v is >=0 and <=TideLine.Goal &&
                    (v==0 || terminal.players.Any(p=>p.team==i))).All(v=>v),
                "RESULT","潮线积分或队伍不一致");
        }
        else Check(terminal.nodes.Length==0 && terminal.scores.Length==0,"RESULT","普通局包含额外目标");
        return (replay.simulation,layout,terminal.scores);
    }

    public async Task<SettlementAck> Settle(Settlement submission, CancellationToken ct)
    {
        // Validate outside the scheduler lock. Only the current lease can reach the result writer.
        (string simulation,MatchConfig config,int[] scores) replay;
        string checksum;
        await _inspectors.WaitAsync(ct);
        try
        {
            replay=CheckReceipt(submission);
            checksum=Convert.ToHexString(SHA256.HashData(submission.Replay));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or JsonException or Refused)
        {
            return new SettlementAck(false,true,"结果格式无效");
        }
        finally { _inspectors.Release(); }
        return await Apply(async db =>
        {
            var existing = await db.Single("SELECT outcome,checksum FROM tide_match WHERE id=$1",
                r => (state:r.GetString(0), checksum:r.GetString(1)), submission.MatchId);
            if (existing.state != null)
                return new SettlementAck(existing.state=="finished" && existing.checksum==checksum,true,"已处理");
            var old = db.Rooms.FirstOrDefault(r=>r.Room.matchId == submission.MatchId);
            if (old == null || !BoundTo(old,submission.Node,submission.Boot,submission.Lease) ||
                old.Room.phase is not ("running" or "settling" or "countdown" or "loading"))
                return new SettlementAck(false,true,"已失效的对局租约");
            if (old.BenchmarkUnits > 0 || replay.simulation!=BoundRules(db,old) || Serialize(replay.config) != Serialize(old.Config()) ||
                (submission.Winner != -1 && !old.Room.slots.Any(s=>Occupied(s)&&s.team==submission.Winner)))
                return new SettlementAck(false,true,"局号与回放不一致");
            var rec = db.Edit(old);
            if (rec.Started == null)
            {
                rec.Started = DateTimeOffset.UtcNow.AddSeconds(-submission.Ticks/20.0);
                await db.Event("started",rec);
            }
            rec.Room.ticks = submission.Ticks;
            rec.Room.winner = submission.Winner;
            rec.Room.scores = replay.scores;
            await Finish(db,rec,"finished","",submission.Replay,checksum);
            log.LogInformation("唯一结算 房间 {Room} 对局 {Match} 节点 {Node} 步数 {Ticks} 胜方 {Winner}",
                rec.Room.id,submission.MatchId,submission.Node,submission.Ticks,submission.Winner);
            return new SettlementAck(true,true,"结算已保存");
        },ct);
    }

    private async Task Abort(Change db, RoomRecord record, string reason)
    {
        var edit = db.Edit(record);
        if (edit.Final()) return;
        edit.Room.winner = -1;
        edit.Room.scores=[];
        await Finish(db,edit,"void",reason,null,"");
        log.LogWarning("作废 房间 {Room} 对局 {Match} 节点 {Node} 原因 {Reason}",
            edit.Room.id, edit.Room.matchId,edit.Room.nodeId,reason);
    }

    private static async Task Finish(Change db, RoomRecord rec, string state, string reason, byte[]? replay, string checksum)
    {
        var room = rec.Room;
        room.phase = state;
        room.reason = reason;
        rec.Ended = rec.Changed = DateTimeOffset.UtcNow;
        var inserted = await db.Execute("""
            INSERT INTO tide_match(id,room,node,version,seed,map,started,winner,ticks,outcome,reason,lineup,replay,checksum)
            VALUES ($1,$2,$3,$4,$5,$6,$7::timestamptz,$8,$9,$10,$11,$12::jsonb,$13::bytea,$14)
            ON CONFLICT(id) DO NOTHING
            """,room.matchId,room.id,room.nodeId,rec.Version,room.seed,room.map,rec.Started,room.winner,
            room.ticks,state,reason,Serialize(room),replay,checksum);
        if (inserted != 1) return;
        foreach (var s in rec.Humans())
        {
            string result = state=="void" ? "void" : room.winner == -1 ? "draw" : room.winner == s.team ? "win" : "loss";
            await db.Execute("INSERT INTO tide_result(match,player,team,result) VALUES ($1,$2,$3,$4)",
                room.matchId,s.id,s.team,result);
            if (state=="finished" && rec.BenchmarkUnits==0 && NationRules(room.rules))
            {
                RequireNation(s.faction);
                await db.Execute("INSERT INTO tide_nation_pick(match,player,faction) VALUES ($1,$2,$3)",
                    room.matchId,s.id,s.faction);
            }
            if (state == "finished" && rec.BenchmarkUnits == 0)
                await db.Execute("UPDATE tide_player SET games=games+1,wins=wins+$1,draws=draws+$2 WHERE id=$3",
                    result=="win" ? 1:0,result=="draw" ? 1:0,s.id);
            else if (state == "void") await db.Notice(s.id,$"房间 {room.id} · {reason}");
            if (s.online) rec.Present[s.id] = DateTimeOffset.UtcNow;
        }
        await db.Event(state,rec,1,reason);
    }
}

