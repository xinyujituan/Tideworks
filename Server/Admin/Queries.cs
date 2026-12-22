using Microsoft.AspNetCore.Http;

namespace Tide.Admin;

internal sealed partial class AdminApi
{
    private async Task<IResult> Read(string method)
    {
        switch (method)
        {
            case "overview":
            case "nodes":
                return Ok(await ops.SnapshotAsync(Ct));
            case "rooms":
                if (_r.Victory is < -1 or > 2) return Fail(400, "请选择有效的胜利规则。");
                if (ops is IRoomModeSearch rooms)
                    return Ok(await rooms.RoomsAsync(_r.Search.Trim(), _r.State, _r.Offset, _r.Limit, _r.Victory, Ct));
                if (_r.Victory != -1) return Fail(400, "当前大厅不支持按胜利规则筛选。");
                return Ok(await ops.RoomsAsync(_r.Search.Trim(), _r.State, _r.Offset, _r.Limit, Ct));
            case "players":
                return Ok(await ops.PlayersAsync(_r.Search.Trim(), _r.Offset, _r.Limit, Ct));
            case "standings":
                return await ReadStandings();
            case "platform":
            case "platformUsers":
            case "platformHistory":
                return await ReadPlatform(method);
            case "player":
                var detail = await ops.PlayerAsync(_r.Target, Ct);
                if (detail == null) return Fail(404, "玩家不存在。");
                var discipline = await store.Data.Sql("""
                    select at,action,reason,changed from tide_ops.audit
                    where target=$1 and outcome='success' and action in ('player.ban','player.unban','player.kick')
                    order by id desc limit 100
                    """, _r.Target).Read(r => new { at = r.Time(0), action = r.GetString(1), reason = r.GetString(2), changed = r.OptionalJson(3) }, Ct);
                var games = await PlayerGames(_r.Target);
                await store.Log(_id, _actor.Name, "player.view", _r.Target, "", "success", "查看脱敏玩家档案");
                return Ok(new { detail.Player, detail.Logins, detail.Recent, detail.Appeals, discipline, games });
            case "replay":
                var replay = await ops.ReplayAsync(_r.Target, Ct);
                await store.Log(_id, _actor.Name, "replay", _r.Target, "", replay == null ? "rejected" : "success",
                    replay == null ? "无有效回放" : "下载已结算对局回放");
                if (replay == null) return Fail(404, "回放不存在或该局尚未结算。");
                bool json = replay.Extension == "json";
                return Results.File(replay.Data, json ? "application/json" : "application/octet-stream", "TideReplay-" + _id[..8] + (json ? ".json" : ".bin"));
            case "policy":
                return Ok(store.Policies.Current);
            case "policyHistory":
                var history = await store.Data.Sql("""
                    select data,actor,reason,at,count(*) over() from tide_ops.policy order by revision desc offset $1 limit $2
                    """, _r.Offset, _r.Limit).Read(r => new
                    {
                        policy = Secure.Parse<TidePolicy>(r.GetString(0)), actor = r.GetString(1),
                        reason = r.GetString(2), at = r.Time(3), count = r.GetInt64(4)
                    }, Ct);
                return Ok(new { items = history, total = history.FirstOrDefault()?.count ?? 0 });
            case "access":
                var accounts = await store.Data.Sql("""
                    select a.name,a.role,a.active,a.created_at,a.last_login,
                    exists(select 1 from tide_ops.session s where s.name=a.name and s.expires_at>now() and s.seen_at>now()-interval '30 minutes')
                    from tide_ops.account a order by a.created_at
                    """).Read(r => new
                    {
                        name = r.GetString(0), role = r.GetString(1), active = r.GetBoolean(2),
                        createdAt = r.Time(3), lastLogin = r.OptionalTime(4), online = r.GetBoolean(5)
                    }, Ct);
                var invites = await store.Data.Sql("""
                    select name,role,issued_by,expires_at from tide_ops.invite where expires_at>now() order by issued_at desc
                    """).Read(r => new { name = r.GetString(0), role = r.GetString(1), by = r.GetString(2), until = r.Time(3) }, Ct);
                return Ok(new { accounts, invites });
            case "audit":
                if (_r.From > _r.Until) return Fail(400, "开始时间不能晚于结束时间。");
                var entries = await store.Data.Sql("""
                    select at,request_id,actor,action,target,reason,outcome,message,prior,changed,count(*) over()
                    from tide_ops.audit
                    where strpos(lower(actor),lower($1))>0 and strpos(lower(action),lower($2))>0
                    and strpos(lower(target),lower($3))>0 and ($4='' or outcome=$4)
                    and ($5::timestamptz is null or at>=$5) and ($6::timestamptz is null or at<=$6)
                    and strpos(request_id,lower($7))>0
                    order by at desc,id desc offset $8 limit $9
                    """, _r.Actor.Trim(), _r.Action.Trim(), _r.Target.Trim(), _r.State, _r.From?.ToUniversalTime(),
                    _r.Until?.ToUniversalTime(), _r.Search.Trim(), _r.Offset, _r.Limit).Read(r => new
                    {
                        at = r.Time(0), requestId = r.GetString(1), actor = r.GetString(2),
                        action = r.GetString(3), target = r.GetString(4), reason = r.GetString(5),
                        outcome = r.GetString(6), message = r.GetString(7), before = r.OptionalJson(8),
                        after = r.OptionalJson(9), count = r.GetInt64(10)
                    }, Ct);
                return Ok(new { items = entries, total = entries.FirstOrDefault()?.count ?? 0 });
            case "trend":
                if (_r.Hours is not (1 or 6 or 24 or 168)) return Fail(400, "采样范围无效。");
                int seconds = _r.Hours switch { 1 => 15, 6 => 90, 24 => 360, _ => 2520 };
                if (_r.Target.Length == 0)
                {
                    var values = await store.Data.Sql("""
                        select max(at),max(online),max(running),max(queued),avg(average_cpu),
                               max(worst_step),max(alerts),max(oldest_queue)
                        from tide_ops.sample where at>=now()-make_interval(hours=>$1)
                        group by floor(extract(epoch from at)/$2) order by max(at)
                        """, _r.Hours, seconds).Read(r => new
                        {
                            at = r.Time(0), online = r.GetInt32(1), running = r.GetInt32(2), queued = r.GetInt32(3),
                            cpu = r.GetDouble(4), step = r.GetDouble(5), alerts = r.GetInt32(6), queueSeconds = r.GetDouble(7)
                        }, Ct);
                    return Ok(new { seconds, values });
                }
                var samples = await store.Data.Sql("""
                    select max(at),max(running),avg(cpu),max(memory),max(step),max(timeout_pct),avg(network),bool_and(healthy),
                           max(step_p99),max(wait_p99),max(unit_used),max(unit_budget),max(entities)
                    from tide_ops.node_sample where at>=now()-make_interval(hours=>$1) and id=$3
                    group by floor(extract(epoch from at)/$2) order by max(at)
                    """, _r.Hours, seconds, _r.Target).Read(r => new
                    {
                        at = r.Time(0), running = r.GetInt32(1), cpu = r.GetDouble(2), memory = r.GetDouble(3),
                        step = r.GetDouble(4), timeout = r.GetDouble(5), network = r.GetDouble(6), healthy = r.GetBoolean(7),
                        stepP99Ms = r.IsDBNull(8) ? (double?)null : r.GetDouble(8),
                        waitP99Ms = r.IsDBNull(9) ? (double?)null : r.GetDouble(9),
                        unitUsed = r.IsDBNull(10) ? (int?)null : r.GetInt32(10),
                        unitBudget = r.IsDBNull(11) ? (int?)null : r.GetInt32(11),
                        entities = r.IsDBNull(12) ? (int?)null : r.GetInt32(12)
                    }, Ct);
                return Ok(new { seconds, values = samples });
            default:
                return Fail(404, "找不到该管理操作。");
        }
    }
}
