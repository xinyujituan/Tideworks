using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Npgsql;
using Tide.Admin;
using Tide.Net;
using Tide.Sim;
using static Tide.Wire.Wire;

namespace Tide.Lobby;

internal sealed partial class Harbour
{
    private readonly PasswordHasher<string> _hasher = new(Options.Create(new PasswordHasherOptions
    {
        IterationCount = 210000
    }));
    private readonly SemaphoreSlim _hashSlots = new(Math.Max(1, Environment.ProcessorCount / 2));
    private const string ProfileColumns = "id,account,nickname,games,wins,draws,epoch";
    private sealed record Person(Profile User, long Epoch);
    private static Person ReadPerson(NpgsqlDataReader r) => new(new Profile
    {
        id = r.GetString(0), account = r.GetString(1), name = r.GetString(2),
        games = r.GetInt32(3), wins = r.GetInt32(4), draws = r.GetInt32(5),
        losses = r.GetInt32(3) - r.GetInt32(4) - r.GetInt32(5)
    }, r.GetInt64(6));

    private static string Clean(string? value, int length, bool required = true)
    {
        string text = (value ?? "").Trim().Normalize(NormalizationForm.FormC);
        Check((!required || text.Length > 0) && text.Length <= length &&
            !text.Any(c => char.IsControl(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format),
            "INPUT", $"请使用{(required ? "1 至 " : "不超过 ")}{length} 个可显示字符");
        return text;
    }
    private static string Account(string input)
    {
        var account = (input ?? "").Trim().ToLowerInvariant();
        Check(Regex.IsMatch(account, @"\A[a-z0-9_]{3,32}\z"), "ACCOUNT", "账号须为 3 至 32 位英文字母、数字或下划线");
        return account;
    }

    // A patch release can change the simulation without changing which
    // maps a client can render. Live control is still bound to the active
    // room and node by CheckBoundClient. Replays use the recorded rules.
    private static bool OperationRules(string rules) => rules is "1.14.0" or World.RulesVersion;
    private static bool VeteranRules(string rules) => rules == "1.13.0" || OperationRules(rules);
    private static bool FieldRules(string rules) => rules is "1.12.0" or "1.12.1" || VeteranRules(rules);
    private static bool FrontlineRules(string rules) => rules == "1.11.0" || FieldRules(rules);
    private static bool TowerRules(string rules) => rules == "1.10.1" || FrontlineRules(rules);
    private static bool RefineryRules(string rules) => rules == "1.10.0" || TowerRules(rules);
    private static bool ManeuverRules(string rules) => rules == "1.9.0" || RefineryRules(rules);
    private static bool AirRules(string rules) => rules == "1.8.0" || ManeuverRules(rules);
    private static bool TrafficRules(string rules) => rules == "1.7.0" || AirRules(rules);
    private static bool CombinedRules(string rules) => rules == "1.6.0" || TrafficRules(rules);
    private static bool NationRules(string rules) => rules == "1.5.0" || CombinedRules(rules);
    private static bool KnowsTown(string rules) =>
        NationRules(rules) || rules is "1.3.0" or "1.3.1" or "1.4.0" or "1.4.1";

    private static int MapCount(string rules) =>
        CombinedRules(rules) ? MapData.Names.Length : KnowsTown(rules) ? 7 : 6;

    private static int[] ClientMaps(int[] pool,string rules)
    {
        int limit=MapCount(rules);
        return pool.Where(index=>(uint)index<limit).ToArray();
    }

    private static void FilterRoom(LobbyRequest q,LobbyReply result)
    {
        if (result.room is not { } held) return;
        if (held.rules==World.RulesVersion)
            Check(q.version==Online.Version && q.rules==World.RulesVersion,"VERSION","房间需要当前规则版本");
        else if (OperationRules(held.rules))
            Check(q.version==Online.Version && OperationRules(q.rules),"VERSION","当前房间需要支持 1.14.0 规则的客户端");
        else if (VeteranRules(held.rules))
            Check(q.version==Online.Version && VeteranRules(q.rules),"VERSION","当前房间需要支持 1.13.0 规则的客户端");
        else if (FieldRules(held.rules))
            Check(q.version==Online.Version && FieldRules(q.rules),"VERSION","当前房间需要支持 1.12.0 规则的客户端");
        else if (FrontlineRules(held.rules))
            Check(q.version==Online.Version && FrontlineRules(q.rules),"VERSION","当前房间需要支持 1.11.0 规则的客户端");
        else if (TowerRules(held.rules))
            Check(q.version==Online.Version && TowerRules(q.rules),"VERSION","当前房间需要支持 1.10.1 规则的客户端");
        else if (RefineryRules(held.rules))
            Check(q.version==Online.Version && RefineryRules(q.rules),"VERSION","当前房间需要支持 1.10.0 规则的客户端");
        else if (ManeuverRules(held.rules))
            Check(q.version==Online.Version && ManeuverRules(q.rules),"VERSION","当前房间需要支持 1.9.0 规则的客户端");
        else if (AirRules(held.rules))
            Check(q.version==Online.Version && AirRules(q.rules),"VERSION","当前房间需要支持空陆战的客户端");
        else if (TrafficRules(held.rules))
            Check(q.version==Online.Version && TrafficRules(q.rules),"VERSION","当前房间需要支持 1.7.0 规则的客户端");
        else if (CombinedRules(held.rules))
            Check(q.version==Online.Version && CombinedRules(q.rules),"VERSION","当前房间需要支持装甲运兵与驻楼的客户端");
        else if (NationRules(held.rules))
            Check(q.version==Online.Version && NationRules(q.rules),"VERSION","当前房间需要支持国家选择的客户端");
        Check((uint)held.map<MapCount(q.rules) && (KnowsTown(q.rules) || held.victory!=TideLine.Mode),
            "VERSION","当前房间需要新版规则，请更新客户端");
        held.maps=ClientMaps(held.maps,q.rules);
    }

    // Ordered like Replay.ConfigureRules. The empty tag belongs to matches
    // saved before rule numbers were included in the lobby lineup.
    private static readonly string[] ArchiveGenerations =
        ["", "1.0.0", "1.1.0", "1.1.1", "1.2.0", "1.2.1", "1.2.2", "1.2.3", "1.3.0", "1.3.1", "1.4.0", "1.4.1", "1.5.0", "1.6.0", "1.7.0", "1.8.0", "1.9.0", "1.10.0", "1.10.1", "1.11.0", "1.12.0", "1.12.1", "1.13.0", "1.14.0", World.RulesVersion];
    private static string[] ReadableGenerations(LobbyRequest q)
    {
        string rules=q.version=="1.0.0" && q.rules=="" ? "1.2.0" : q.rules;
        int end=Array.IndexOf(ArchiveGenerations,rules);
        return end<=0 ? [] : end==ArchiveGenerations.Length-1 ? ArchiveGenerations : ArchiveGenerations[..(end+1)];
    }

    private LobbyReply Reply(LobbyRequest request)
    {
        TidePolicy p = policies.Current;
        return new LobbyReply
        {
            ok = true, serverVersion = Online.Version, minVersion = p.MinimumVersion,
            // 1.2.3 callers can finish their old matches across a rolling
            // upgrade but cannot index the maps added after their release.
            maps = ClientMaps(p.Maps,request.rules),
            maxSeats = p.MaxSeats,
            announcement = p.Announcement, defaultCredits = p.StartingCredits, maxAi = p.MaxAiDifficulty,
            message = p.Maintenance ? "维护期间暂不接受新局" : ""
        };
    }
    private void CheckVersion(LobbyRequest q, bool maintenance = false)
    {
        var p = policies.Current;
        Check(Version.TryParse(q.version, out var version) && version >= Version.Parse(p.MinimumVersion)
            && q.version == Online.Version && q.rules == Tide.Sim.World.RulesVersion,
            "VERSION", "客户端或地图规则不匹配，请更新后重试");
        if (maintenance) Check(!p.Maintenance, "MAINTENANCE", "维护期间暂不接受新局");
    }

    private static async Task<Person> Authenticate(Change db, string token)
    {
        Check(token.Length is > 20 and < 150, "SESSION", "登录已失效，请重新登录");
        // Verify the current session on every request, but avoid writing a row
        // for every lobby poll when presence is already known to be recent.
        var person = await db.Single($"""
            WITH verified AS MATERIALIZED (
                SELECT {ProfileColumns},seen FROM tide_player
                WHERE session_hash=$1 AND expires>now() AND (banned_until IS NULL OR banned_until<=now())
            ), touch AS (
                UPDATE tide_player p SET seen=now() FROM verified v
                WHERE p.id=v.id AND (v.seen IS NULL OR v.seen<=now()-interval '8 seconds')
            )
            SELECT {ProfileColumns} FROM verified
            """, ReadPerson, Hash(token)) ?? throw new Refused("SESSION", "登录已失效，请重新登录");
        return person;
    }

    private static void Rotate(Change db, string player, long epoch)
    {
        var r = db.Of(player);
        if (r == null) return;
        var edit = db.Edit(r);
        var slot = edit.Humans().Single(s => s.id == player);
        if (slot.seat >= 0 && slot.seat < edit.Epochs.Length) edit.Epochs[slot.seat] = epoch;
    }

    private async Task<LobbyReply> Sign(string op, LobbyRequest q, CancellationToken ct)
    {
        var account = Account(q.account);
        Check(q.password is { Length: >= 8 and <= 128 } && !string.IsNullOrWhiteSpace(q.password), "PASSWORD", "密码长度应为 8 至 128 字符");
        if (op == "register") CheckVersion(q);
        string name = op == "register" ? Clean(q.name,16) : "";
        string text = Clean(q.text, op == "appeal" ? 600 : 64, op == "appeal");
        string hash;
        string player;
        bool valid;
        // Hash outside the scheduler transaction. A burst of logins must not block heartbeats.
        await _hashSlots.WaitAsync(ct);
        try
        {
            if (op == "register")
            {
                hash = _hasher.HashPassword(account, q.password!);
                valid = true;
                player = Id();
            }
            else
            {
                await using var check = database.CreateCommand("SELECT id,hash FROM tide_player WHERE account=$1");
                check.Parameters.AddWithValue(account);
                await using var reader = await check.ExecuteReaderAsync(ct);
                var found = await reader.ReadAsync(ct);
                player = found ? reader.GetString(0) : "";
                hash = found ? reader.GetString(1) : "";
                if (!found) _ = _hasher.HashPassword(account, q.password!);
                valid = found && _hasher.VerifyHashedPassword(account, hash, q.password!) != PasswordVerificationResult.Failed;
            }
        }
        finally { _hashSlots.Release(); }

        var result = await Apply(async db =>
        {
            var reply = Reply(q);
            if (op == "register")
            {
                int inserted = await db.Execute("""
                    INSERT INTO tide_player(id,account,nickname,hash,test)
                    VALUES ($1,$2,$3,$4,$5) ON CONFLICT(account) DO NOTHING
                    """, player, account, name, hash, _test || account.StartsWith("qa_"));
                Check(inserted == 1, "EXISTS", "账号已被使用");
            }
            if (!valid)
            {
                if (player.Length != 0) await db.Execute("INSERT INTO tide_login(player,success,device) VALUES ($1,false,$2)", player, op == "appeal" ? "申诉" : text);
                return new LobbyReply { ok = false, code = "CREDENTIALS", error = "账号或密码不正确" };
            }
            if (op == "appeal")
            {
                var inserted = await db.Execute("""
                    INSERT INTO tide_appeal(id,player,text) SELECT $1,$2,$3 WHERE NOT EXISTS
                    (SELECT 1 FROM tide_appeal WHERE player=$2 AND at>now()-interval '5 minutes')
                    """, Id(), player, text);
                Check(inserted == 1, "RATE", "申诉已收到，请稍后再提交");
                reply.message = "申诉已提交";
                return reply;
            }
            if (op=="login")
            {
                // A rolling upgrade must not let an incompatible login rotate the
                // epoch and disconnect a player from a still-running older world.
                var open=db.Of(player);
                if (open!=null && open.Allocated()) CheckBoundClient(db,open,q);
                else CheckVersion(q);
            }
            string token = RandomKey();
            var person = await db.Single($"""
                UPDATE tide_player SET session_hash=$1,epoch=epoch+1,expires=now()+interval '14 days',last_login=now(),seen=now()
                WHERE id=$2 AND hash=$3 AND (banned_until IS NULL OR banned_until<=now()) RETURNING {ProfileColumns}
                """, ReadPerson, Hash(token), player, hash);
            await db.Execute("INSERT INTO tide_login(player,success,device) VALUES ($1,$2,$3)", player, person != null, text);
            if (person == null)
                return new LobbyReply { ok = false, code = "BANNED", error = "账号暂不可用，可提交申诉" };
            reply.token = token;
            reply.me = person.User;
            Rotate(db, player, person.Epoch);
            await IncludeRoom(db, reply, person.User.id);
            FilterRoom(q,reply);
            return reply;
        }, ct);
        return result;
    }

    public async Task<LobbyReply> Handle(string op, LobbyRequest q, string token, CancellationToken ct)
    {
        try
        {
            if (op == "info") return Reply(q);
            if (op is "register" or "login" or "appeal") return await Sign(op, q, ct);
            byte[]? recorded=null;
            var response=await Apply(async db =>
            {
                var me = await Authenticate(db, token);
                var id = me.User.id;
                var result = Reply(q);
                result.me = me.User;
                switch (op)
                {
                    case "library": case "launch":
                        await OpenLibrary(db, id, q, result, op == "launch");
                        break;
                    case "logout":
                        await db.Execute("UPDATE tide_player SET session_hash=NULL,epoch=epoch+1,expires=now() WHERE id=$1", id);
                        Rotate(db,id,me.Epoch+1);
                        break;
                    case "rename":
                        Check(db.Of(id) == null, "IN_ROOM", "请离开房间后再修改昵称");
                        result.me.name = Clean(q.name, 16);
                        await db.Execute("UPDATE tide_player SET nickname=$1 WHERE id=$2", result.me.name, id);
                        break;
                    case "me":
                        await IncludeRoom(db, result, id);
                        result.notices = await Notices(db, id);
                        result.friends = await Friends(db,id);
                        break;
                    case "read":
                        await db.Execute("UPDATE tide_notice SET seen=true WHERE id=$1 AND player=$2", q.target, id);
                        result.notices = await Notices(db, id);
                        break;
                    case "history":
                        result.history = await db.Query("""
                            SELECT m.id,m.ended,m.room,r.result,m.version,m.map,m.winner,r.team,m.ticks,
                                coalesce((m.lineup->>'victory')::int,0),coalesce(m.lineup->>'rules',''),
                                coalesce(m.lineup->>'scores','[]'),coalesce(m.lineup->>'slots','[]'),
                                coalesce((m.lineup->>'freeAlliance')::boolean,false)
                            FROM tide_result r JOIN tide_match m ON r.match=m.id
                            WHERE r.player=$1 AND m.outcome='finished'
                                AND coalesce(m.lineup->>'rules','')=ANY($3::text[])
                                AND m.map>=0 AND m.map<$2
                                  AND ($2>6 OR coalesce((m.lineup->>'victory')::int,0) IN (0,1))
                            ORDER BY m.ended DESC,m.id LIMIT 100
                            """, r =>
                            {
                                var slots=Deserialize<Slot[]>(r.GetString(12)).Where(RoomRecord.Occupied).ToArray();
                                return new History
                                {
                                    matchId=r.GetString(0), at=r.GetDateTime(1).ToString("O"), room=r.GetString(2),
                                    result=r.GetString(3), version=r.GetString(4), map=r.GetInt32(5), winner=r.GetInt32(6),
                                    team=r.GetInt32(7), ticks=r.GetInt32(8), victory=r.GetInt32(9),
                                    rules=r.GetString(10), scores=Deserialize<int[]>(r.GetString(11)),
                                    teams=slots.Select(s=>s.team).Distinct().ToArray(),
                                    faction=slots.FirstOrDefault(s=>s.ai==0 && s.id==id)?.faction ?? -1,
                                    freeAlliance=r.GetBoolean(13)
                                };
                            }, id,MapCount(q.rules),ReadableGenerations(q));
                        break;
                    case "replay":
                        recorded = await db.Single("""
                            SELECT m.replay FROM tide_result r JOIN tide_match m ON r.match=m.id
                            WHERE r.player=$1 AND m.id=$2 AND m.outcome='finished' AND m.replay IS NOT NULL
                                AND coalesce(m.lineup->>'rules','')=ANY($4::text[])
                                AND m.map>=0 AND m.map<$3
                                AND ($3>6 OR coalesce((m.lineup->>'victory')::int,0) IN (0,1))
                            """, r => r.GetFieldValue<byte[]>(0), id, q.matchId,MapCount(q.rules),ReadableGenerations(q))
                            ?? throw new Refused("NO_REPLAY","回放尚未生成或无权查看");
                        break;
                    case "friend": case "unfriend": case "invite":
                        await Social(db, id, me.User.name, op, q.target, result);
                        break;
                    default:
                        await ManageRoom(db, op, q, result, me);
                        break;
                }
                FilterRoom(q,result);
                return result;
            },ct);
            // Decompression must not hold the coordinator's write transaction.
            if (recorded!=null) response.replay=Tide.Wire.ReplayArchive.Text(recorded);
            return response;
        }
        catch (Refused refusal) { return new LobbyReply { code = refusal.Code, error = refusal.Message }; }
    }

    private static Task<Notice[]> Notices(Change db, string player) =>
        db.Query("SELECT id,text,room,at FROM tide_notice WHERE player=$1 AND NOT seen ORDER BY at DESC LIMIT 50",
            r => new Notice { id=r.GetString(0), text=r.GetString(1), room=r.GetString(2), at=r.GetDateTime(3).ToString("O") }, player);

    private static async Task<Friend[]> Friends(Change db, string player)
    {
        var result=await db.Query("""
        SELECT p.id,p.nickname,CASE WHEN bool_or(f.sender=$1) AND bool_or(f.receiver=$1) THEN 'friend'
          WHEN bool_or(f.sender=$1) THEN 'sent' ELSE 'received' END,
          coalesce(p.seen>now()-interval '45 seconds' AND p.expires>now(),false)
        FROM tide_friend f JOIN tide_player p ON (CASE WHEN f.sender=$1 THEN f.receiver ELSE f.sender END)=p.id
        WHERE f.sender=$1 OR f.receiver=$1 GROUP BY p.id ORDER BY p.nickname LIMIT 200
        """, r => new Friend { id=r.GetString(0), name=r.GetString(1), status=r.GetString(2), online=r.GetBoolean(3) }, player);
        var now=DateTimeOffset.UtcNow;
        foreach (var friend in result)
        {
            var active=db.Of(friend.id);
            if (active?.Room.phase!="running") continue;
            var node=db.Node(active.Room.nodeId);
            if (node!=null && node.Beat.Boot==active.Boot &&
                now-node.LastBeat<TimeSpan.FromSeconds(AdmissionSeconds))
                friend.online=active.Humans().Any(s=>s.id==friend.id && s.online);
        }
        return result;
    }

    private static async Task Social(Change db, string id, string name, string op, string input, LobbyReply result)
    {
        string target = Clean(input,32).ToLowerInvariant();
        var other = await db.Single("SELECT id FROM tide_player WHERE id=$1 OR account=$1 ORDER BY (id=$1) DESC LIMIT 1",
            r => r.GetString(0), target) ?? throw new Refused("PLAYER","未找到玩家");
        Check(other!=id,"PLAYER","请选择其他玩家");
        if (op == "friend")
        {
            int created = await db.Execute("INSERT INTO tide_friend(sender,receiver) VALUES ($1,$2) ON CONFLICT DO NOTHING",id,other);
            if (created == 1) await db.Notice(other, name + " 已添加你为好友");
        }
        else if (op == "unfriend")
            await db.Execute("DELETE FROM tide_friend WHERE (sender=$1 AND receiver=$2) OR (sender=$2 AND receiver=$1)", id, other);
        else
        {
            var room = db.Of(id)?.Room;
            Check(room?.phase == "waiting", "ROOM", "请先进入等待房间");
            bool friend = await db.Single("SELECT count(*)=2 FROM tide_friend WHERE (sender=$1 AND receiver=$2) OR (sender=$2 AND receiver=$1)",
                r => r.GetBoolean(0), id, other);
            Check(friend, "FRIEND", "双方添加好友后即可邀请");
            await db.Notice(other, $"{name} 邀请你加入「{room!.name}」",room.id);
            result.message = "邀请已发送";
        }
        result.friends = await Friends(db,id);
    }
}

