using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Tide.Net;
using Tide.Sim;
using Tide.Wire;
using static Tide.Wire.Wire;
using static Tide.Lobby.RoomRecord;

namespace Tide.Lobby;

internal sealed partial class Harbour
{
    private static string BoundRules(Change db,RoomRecord room)
    {
        if (!string.IsNullOrEmpty(room.Room.rules)) return room.Room.rules;
        // Persisted rooms from protocol 1.0.0 did not include their rules in the
        // public room DTO. Only use the original node process for this lookup.
        var node=db.Node(room.Room.nodeId);
        return node!=null && node.Beat.Boot==room.Boot ? node.Beat.Rules : "";
    }

    private static void CheckBoundClient(Change db,RoomRecord room,LobbyRequest client)
    {
        string expected=BoundRules(db,room);
        string actual=client.version=="1.0.0" && client.rules=="" ? "1.2.0" : client.rules;
        Check(expected.Length>0 && client.version==room.Version && actual==expected,
            "VERSION",$"本局需要原客户端 {room.Version} 和规则 {expected}，请使用原版完成对局");
    }

    private static bool CurrentRules(RoomRecord rec) =>
        rec.Version==Online.Version && rec.Room.rules==World.RulesVersion;

    private static IEnumerable<RoomRecord> QueueOrder(Change c) =>
        c.Rooms.Where(r => r.Room.phase == "queued").OrderBy(r => r.Queued).ThenBy(r => r.Room.id);

    // A common explanation for both clients. Read the fleet once for an
    // entire dashboard. Candidate() remains authoritative for allocation.
    private readonly record struct QueueCapacity(int Largest, int WithoutPressure)
    {
        public static QueueCapacity Read(Change db, DateTimeOffset now)
        {
            int largest=0, ready=0;
            foreach (var node in db.Nodes)
            {
                if (node.Drain || !node.Healthy(now)) continue;
                largest=Math.Max(largest,node.Beat.UnitBudget);
                if (node.PressureReason().Length==0)
                    ready=Math.Max(ready,node.Beat.UnitBudget);
            }
            return new(largest,ready);
        }

        public string Reason(RoomRecord r) =>
            !CurrentRules(r) || Largest==0 ? "正在等待可接局的节点" :
            Largest<r.Cost ? "当前房型需要更大容量的节点" :
            WithoutPressure<r.Cost ? "现有节点负载较高，待运行稳定后将自动开局" : "正在等待对局名额";
    }

    // Project the launch policy from the saved record, including rooms
    // created by versions that did not expose these fields on the public DTO.
    private static Room PublicRoom(RoomRecord record)
    {
        var room=Clone(record.Room);
        room.revision=""; // Membership, not a public listing, grants a current edit token.
        room.maps=record.MapPool.ToArray();
        room.maxSeats=record.SeatLimit;
        room.maxAi=record.AiLimit;
        return room;
    }

    private static Task IncludeRoom(Change db, LobbyReply reply, string player)
    {
        var r = db.Of(player);
        if (r == null) return Task.CompletedTask;
        bool inLobby=r.Room.phase is "waiting" or "queued" or "finished" or "void";
        if (inLobby || r.Room.phase is "reserved" or "loading" or "countdown")
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            var human=r.Humans().Single(s=>s.id==player);
            if ((inLobby && !human.online) || !r.Present.TryGetValue(player, out var last) || now - last > TimeSpan.FromSeconds(5))
            {
                // While loading, polling the lobby proves presence there but
                // cannot mark an unconnected node seat ready or connected.
                r = db.Edit(r,inLobby);
                r.Present[player] = now;
                if (inLobby) r.Room.slots[human.slot].online=true;
            }
        }
        reply.room = PublicRoom(r);
        reply.room.revision=r.Room.revision;
        reply.alliances=OffersFor(r,player,DateTimeOffset.UtcNow);
        if (r.Allocated()) reply.room.rules=BoundRules(db,r);
        reply.seat = reply.room.slots.Single(s => s.id == player && s.ai == 0).seat;
        if (reply.room.phase == "queued")
        {
            reply.room.queue=QueueOrder(db).TakeWhile(x=>x.Room.id!=r.Room.id).Count()+1;
            reply.room.reason=QueueCapacity.Read(db, DateTimeOffset.UtcNow).Reason(r);
        }
        return Task.CompletedTask;
    }

    private static void ResetReady(RoomRecord rec)
    {
        NextRoster(rec);
        rec.Changed = DateTimeOffset.UtcNow;
        foreach (var s in rec.Room.slots)
        {
            s.ready = s.ai > 0;
            s.seat = -1;
            s.progress = 0;
        }
    }

    private static void Waiting(RoomRecord rec, string reason)
    {
        var room = rec.Room;
        rec.Version=Online.Version;
        room.rules=World.RulesVersion;
        room.phase = "waiting";
        room.reason = reason;
        room.ticks = 0;
        room.winner = -1;
        room.scores = [];
        room.nodeId = room.matchId = rec.Lease = rec.Boot = "";
        room.queue = 0;
        rec.Epochs = [];
        rec.Queued = rec.Reserved = rec.Started = rec.Ended = null;
        rec.Reconnects = rec.Disconnects = 0;
        rec.Advanced = DateTimeOffset.UtcNow;
        foreach (var human in rec.Humans())
            human.online=rec.Present.TryGetValue(human.id,out var last) && rec.Advanced-last<=TimeSpan.FromSeconds(20);
        ResetReady(rec);
    }

    private static Slot Empty(int index, int count) =>
        new() { slot = index, team = index < (count+1)/2 ? 0 : 1, faction = index%2 };

    private static void Configure(RoomRecord rec, LobbyRequest q)
    {
        Check(!q.freeAlliance || rec.Room.freeAlliance, "ALLIANCE", "结盟方式在创建房间时确定");
        Check(!rec.Room.freeAlliance || q.victory!=TideLine.Mode,"ALLIANCE","潮线争夺使用预设队伍");
        int map = q.map == -1 ? rec.Room.map : q.map;
        Check(rec.MapPool.Contains(map) && (uint)map < MapData.Capacities.Length, "MAP", "地图未开放");
        int max = Math.Min(MapData.Capacities[map], rec.SeatLimit);
        int limit = q.limit == 0 && q.victory==TideLine.Mode
            ? (max>=8 ? 8 : max>=4 ? 4 : 2) : q.limit==0 ? max : q.limit;
        Check(limit >= 2 && limit <= max, "SLOTS", $"此地图支持 2 至 {max} 席");
        Check(rec.Room.slots.Skip(limit).All(s => !Occupied(s)), "SLOTS", "请先移除将被关闭的席位");
        Check(q.credits == 0 || q.credits is >= 300 and <= 10000, "CREDITS", "初始资源需在 300 至 10000 之间");
        Check(q.timeLimit is >= 60 and <= 7200 && q.victory is 0 or 1 or TideLine.Mode,
            "RULES", "请选择有效的胜利条件和时限");
        if (q.victory==TideLine.Mode)
        {
            Check(TideLine.Supports(map,2),"MAP","该地图不支持潮线争夺");
            Check(TideLine.Supports(map,limit),"SLOTS","潮线争夺限 2、4、8 席");
        }
        var room = rec.Room;
        room.slots = Enumerable.Range(0,limit).Select(i =>
            i < room.slots.Length ? room.slots[i] : Empty(i,limit)).ToArray();
        room.limit = limit;
        room.map = map;
        room.victory = q.victory;
        room.scores = [];
        room.takeover = q.takeover;
        room.timeLimit = q.timeLimit;
        if (q.credits != 0) room.credits = q.credits;
        ResetReady(rec);
    }

    private RoomRecord Create(Change db, LobbyRequest q, Person me, bool quick)
    {
        var policy = policies.Current;
        string code;
        do
        {
            code = q.hidden ? Convert.ToHexString(RandomNumberGenerator.GetBytes(5))
                : RandomNumberGenerator.GetInt32(100000,1000000).ToString();
        } while (db.Room(code) != null);
        var rec = new RoomRecord
        {
            MapPool = policy.Maps, AiLimit = policy.MaxAiDifficulty, SeatLimit = policy.MaxSeats,
            Room = new Room
            {
                id = code, host = me.User.id, phase = "waiting", quick = quick, rules = World.RulesVersion,
                freeAlliance = !quick && q.freeAlliance,
                name = quick ? "快速交锋" : string.IsNullOrWhiteSpace(q.name) ? me.User.name + "的房间" : Clean(q.name,24),
                map = q.victory==TideLine.Mode && q.map==-1
                    ? policy.Maps.FirstOrDefault(map=>TideLine.Supports(map,2),-1) : policy.Maps[0],
                credits = policy.StartingCredits, hidden = q.hidden,
                locked = !string.IsNullOrEmpty(q.password), region = Clean(q.region,24,false)
            }
        };
        Configure(rec,q);
        if (rec.Room.locked)
        {
            Check(q.password.Length <= 64, "PASSWORD", "房间密码最多 64 字符");
            rec.Password = _hasher.HashPassword(code,q.password);
        }
        TakeSeat(rec, me.User, q.faction);
        db.Add(rec);
        return rec;
    }

    private static void TakeSeat(RoomRecord rec, Profile p, int faction)
    {
        RequireNation(faction);
        var open = rec.Room.slots.Where(s => !Occupied(s) && !s.closed).ToArray();
        Check(open.Length != 0, "FULL", "已满员，请选择其他房间");
        // Prefer the less populated team. Preserve hosts' chosen slot teams.
        var slot = open.OrderBy(s => rec.Room.slots.Count(o => Occupied(o) && o.team == s.team)).ThenBy(s => s.slot).First();
        ResetReady(rec);
        if (rec.Room.freeAlliance) slot.team=IndependentTeam(rec.Room);
        slot.faction = faction;
        slot.id = p.id;
        slot.name = p.name;
        slot.online = true;
        rec.Present[p.id] = DateTimeOffset.UtcNow;
        if (rec.Room.quick) foreach (var human in rec.Humans()) human.ready = true;
    }

    private static void Leave(Change db, RoomRecord rec, string id)
    {
        var room = rec.Room;
        var slot = rec.Humans().Single(s => s.id == id);
        room.slots[slot.slot] = Empty(slot.slot,room.limit);
        rec.Present.Remove(id);
        if (!rec.Humans().Any())
        {
            db.Remove(rec);
            return;
        }
        if (room.host == id) room.host = rec.Humans().First().id;
        if (!rec.Final()) Waiting(rec, "有玩家离开，请重新准备");
        else NextRoster(rec);
    }

    private static void UpdateSlot(RoomRecord rec, LobbyRequest q, string id)
    {
        Check((uint)q.slot < rec.Room.slots.Length, "SLOT", "席位不存在");
        var slot = rec.Room.slots[q.slot];
        bool host = rec.Room.host == id;
        Check(host || slot.id == id && slot.ai == 0, "HOST", "只能修改自己的席位");
        RequireNation(q.faction);
        Check((uint)q.team < 8 && (uint)q.ai <= rec.AiLimit && (uint)q.style <= 3,
            "INPUT", "队伍、国家或电脑设置有误");
        if (slot.ai == 0 && Occupied(slot))
        {
            Check(!q.closed && q.ai == 0, "OCCUPIED", "无法关闭或改动真人身份");
            Check(id==slot.id || q.faction==slot.faction,"FACTION","国家由本人选择");
            Check(!rec.Room.freeAlliance || id==slot.id && q.team==slot.team,
                "ALLIANCE","自由结盟房需要双方确认");
        }
        else
        {
            Check(host, "HOST", "仅房主可编辑空位");
            Check(!q.closed || q.ai == 0, "SLOT", "关闭的位置无法加入电脑");
            if (rec.Room.freeAlliance && q.ai>0)
            {
                var mine=rec.Humans().Single(s=>s.id==id);
                Check(q.team==mine.team || !rec.Humans().Any(s=>s.team==q.team),
                    "ALLIANCE","不能擅自为其他玩家加入电脑盟友");
            }
            slot.ai = q.ai;
            slot.style = q.style;
            slot.closed = q.closed;
            slot.id = "";
            slot.name = q.ai > 0 ? $"电脑 {q.slot+1}" : "";
            slot.online = q.ai > 0;
        }
        slot.team = q.team;
        slot.faction = q.faction;
        ResetReady(rec);
    }

    private static async Task Enqueue(Change db, RoomRecord record)
    {
        var room = record.Room;
        if (room.phase != "waiting") return;
        Check(CurrentRules(record),"VERSION","房间规则已过期，请刷新");
        Check(room.slots.Where(Occupied).Select(s=>s.team).Distinct().Take(2).Count()==2,
            "LINEUP","需要至少两个相互对抗的队伍");
        Check(record.Humans().All(s => s.ready), "READY", "等待所有真人玩家准备");
        var validation = record.Config().Validate();
        Check(string.IsNullOrEmpty(validation), "LINEUP", validation);
        var seated = room.slots.Where(Occupied).ToArray();
        record.Epochs = new long[seated.Length];
        for (int i=0; i<seated.Length; i++)
        {
            var s = seated[i];
            s.seat = i;
            s.progress = s.ai == 0 ? 0 : 100;
            if (s.ai == 0)
            {
                long epoch = await db.Single("SELECT epoch FROM tide_player WHERE id=$1 AND session_hash IS NOT NULL AND expires>now()",
                    r => r.GetInt64(0),s.id);
                Check(epoch > 0, "READY", $"{s.name} 需要重新登录后准备");
                record.Epochs[i] = epoch;
            }
        }
        room.seed = record.BenchmarkUnits > 0 ? 42 : RandomNumberGenerator.GetInt32(int.MaxValue);
        room.matchId = Id();
        room.reason = "";
        NextRoster(record);
        room.phase = "queued";
        record.Queued = record.Changed = DateTimeOffset.UtcNow;
        // Reserve worst-case live entities for a normal game. The additional map
        // and AI weights are admission points, never claims of measured capacity.
        int actors=record.BenchmarkUnits>0 ? record.BenchmarkUnits+record.BenchmarkUnits/5 :
            seated.Length*(Catalog.UnitLimit+Catalog.BuildingLimit);
        int side=MapData.Widths[room.map];
        record.Cost=actors+(side*side+255)/256+seated.Sum(s=>s.ai>0 ? 32+12*s.ai : 0);
        await db.Event("start",record);
        await db.Event("seats",record,record.Humans().Count());
    }

    private async Task ManageRoom(Change db, string op, LobbyRequest q, LobbyReply result, Person me)
    {
        string id = me.User.id;
        var current = db.Of(id);
        if (op == "list")
        {
            string query = Clean(q.query,32,false);
            result.rooms = db.Rooms.Where(r => CurrentRules(r) && r.Room.phase == "waiting" && !r.Room.hidden && !r.Room.quick &&
                q.rules==World.RulesVersion &&
                (q.map == -1 || q.map == r.Room.map) && (r.Room.name.Contains(query,StringComparison.OrdinalIgnoreCase)
                || r.Room.id.Contains(query,StringComparison.OrdinalIgnoreCase))).OrderByDescending(r=>r.Created)
                .Take(100).Select(PublicRoom).ToArray();
            await IncludeRoom(db,result,id);
            return;
        }
        if (op == "room") { await IncludeRoom(db,result,id); return; }

        if (op is "create" or "join" or "quick")
        {
            CheckVersion(q,true);
            RequireNation(q.faction);
            Check(op!="quick" || !q.freeAlliance,"ALLIANCE","快速匹配使用预设队伍");
            if (current != null && (op == "quick" && current.Room.quick &&
                current.Room.victory==q.victory && (q.map==-1 || current.Room.map==q.map) || op == "join" && current.Room.id == q.room))
            {
                await IncludeRoom(db,result,id);
                return;
            }
            Check(current == null, "IN_ROOM", "请先离开当前房间");
            if (op == "create") Create(db,q,me,false);
            else if (op == "quick")
            {
                var candidate = db.Rooms.Where(r => r.Room.quick && r.Room.phase == "waiting" &&
                    r.Room.victory==q.victory &&
                    (q.map == -1 || r.Room.map == q.map) && CurrentRules(r) && policies.Current.Maps.Contains(r.Room.map))
                    .OrderBy(r=>r.Created).FirstOrDefault();
                if (candidate == null)
                    Create(db,new LobbyRequest { map=q.map,limit=2,faction=q.faction,region=q.region,victory=q.victory },me,true);
                else
                {
                    var edit = db.Edit(candidate);
                    TakeSeat(edit,me.User,q.faction);
                    await Enqueue(db,edit);
                }
            }
            else
            {
                var source = db.Room(Clean(q.room,16).ToUpperInvariant()) ?? throw new Refused("ROOM","房号不存在");
                Check(CurrentRules(source),"VERSION","房间正在更新规则，请稍后重试");
                Check(source.Room.phase == "waiting" && !source.Room.quick, "PHASE", "房间已开始或不可加入");
                if (source.Room.locked)
                    Check(!string.IsNullOrEmpty(q.password) && q.password.Length <= 64 &&
                        _hasher.VerifyHashedPassword(source.Room.id,source.Password,q.password) != PasswordVerificationResult.Failed,
                        "ROOM_PASSWORD", "房间密码不正确");
                TakeSeat(db.Edit(source),me.User,q.faction);
            }
            await IncludeRoom(db,result,id);
            return;
        }

        if (current == null)
        {
            if (op == "leave") return;
            throw new Refused("ROOM","尚未加入房间");
        }
        if (!string.IsNullOrEmpty(q.room)) Check(q.room == current.Room.id,"ROOM","当前房号已变化");
        var room = current.Room;
        if (op == "enter")
        {
            Check(room.phase is "loading" or "countdown" or "running", "PHASE", "对局尚未开放或已经结束");
            var node = db.Node(room.nodeId) ?? throw new Refused("NODE","对局服务暂时不可用");
            CheckBoundClient(db,current,q);
            Check(node.Beat.Boot==current.Boot && node.Beat.Rules==BoundRules(db,current) &&
                node.Beat.Version==current.Version,"NODE","正在确认原对局节点，请稍后重试");
            var seat = current.Humans().Single(s => s.id == id).seat;
            long serial = await db.Single("SELECT nextval('tide_ticket_seq')",r=>r.GetInt64(0));
            result.node = node.Beat.Url;
            result.ticket = SignTicket(new Ticket(room.matchId,current.Lease,seat,me.Epoch,serial,
                DateTimeOffset.UtcNow.AddSeconds(30).ToUnixTimeSeconds()),room.nodeId);
            await IncludeRoom(db,result,id);
            return;
        }
        var rec = db.Edit(current);
        CheckRosterRequest(rec,op,q);
        if (op is not ("leave" or "cancel" or "rematch"))
        {
            if (rec.Allocated()) CheckBoundClient(db,rec,q);
            else CheckVersion(q);
        }
        room = rec.Room;
        bool host = room.host == id;
        if (op=="benchmarkfinish" && _test && _local && host && rec.BenchmarkUnits>0 && !rec.Final())
        {
            await db.Event("benchmark-end",rec);
            Waiting(rec,"压测完成，不计战绩");
            rec.BenchmarkUnits=0;
            rec.Scenario=0;
            await IncludeRoom(db,result,id);
            return;
        }
        if (op == "leave")
        {
            Check(room.phase is "waiting" or "queued" or "reserved" || rec.Final(),"RUNNING","正在对局，结束后方可离开");
            Leave(db,rec,id);
            return;
        }
        if (op == "cancel")
        {
            Check(room.phase is "queued" or "reserved" or "loading" or "countdown", "PHASE", "当前阶段无法取消");
            await db.Event("cancel",rec);
            Waiting(rec,"一名玩家取消了本次开局");
        }
        else if (op == "rematch")
        {
            Check(host && rec.Final(), "HOST", "仅房主可在结算后申请再战");
            CheckVersion(q,true);
            // A rematch is a new negotiation, never a direct start.
            if(room.freeAlliance) foreach(var s in room.slots) s.team=s.slot;
            if(room.quick){room.quick=false;room.hidden=true;}
            Waiting(rec,"");
        }
        else if (op == "start" && room.phase != "waiting")
            Check(host && !rec.Final() && !room.freeAlliance && string.IsNullOrEmpty(q.revision),
                "PHASE", "阵容已锁定，结算后请先申请再战");
        else
        {
            Check(room.phase == "waiting", "PHASE", "当前阵容已锁定");
            Check(!room.quick || op is "start" or "ready", "QUICK", "快速匹配使用统一规则");
            switch (op)
            {
                case "benchmark" when _local && _test:
                    Check(host && room.victory!=TideLine.Mode && room.map==5 && room.credits==10000,"BENCH","基准房需使用地图 5 和 10000 资源");
                    int seats=room.slots.Count(Occupied);
                    Check(seats is 2 or 4 or 6 or 8 && q.limit>=48 && q.limit<=seats*250 && q.style is >=0 and <=3,
                        "BENCH","基准规模或场景不合法");
                    rec.BenchmarkUnits=q.limit;
                    rec.Scenario=q.style;
                    break;
                case "nation": ChooseNation(rec,id,q.faction); break;
                case "ally": case "allyAccept": case "allyDecline": case "allyWithdraw": case "allyLeave":
                    AnswerAlliance(rec,op,q,id,DateTimeOffset.UtcNow);
                    break;
                case "slot": UpdateSlot(rec,q,id); break;
                case "kick":
                    Check(host && (uint)q.slot < room.slots.Length, "HOST", "请由房主选择席位");
                    var target = room.slots[q.slot];
                    Check(target.ai == 0 && Occupied(target) && target.id != id, "SLOT", "请选择其他真人玩家");
                    await db.Notice(target.id,"你已被房主移出房间 " + room.id);
                    Leave(db,rec,target.id);
                    break;
                case "config":
                    Check(host, "HOST","仅房主可修改房间");
                    Configure(rec,q);
                    break;
                case "ready":
                    if (q.ready) CheckVersion(q);
                    rec.Humans().Single(s => s.id == id).ready = q.ready;
                    break;
                case "start":
                    Check(host, "HOST", "仅房主可开局");
                    CheckVersion(q,true);
                    await Enqueue(db,rec);
                    break;
                default: throw new Refused("OP","未知请求");
            }
        }
        await IncludeRoom(db,result,id);
    }
}

