using System.Data;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace Tide.Admin;

// Nullable fields distinguish an omitted value from an intentional unlisting
// or a move to position zero. Only the revision is supplied for a restoration.
internal sealed record CatalogEdit(long? Revision, string? Description, int? DisplayOrder, bool? Available);

internal sealed partial class AdminApi
{
    private const string TideGameId = "tideworks";
    private sealed record CatalogItem(string Id, string Title, string Genre, string Description,
        bool Available, int DisplayOrder, long Revision);
    private static CatalogItem GameRow(NpgsqlDataReader r) => new(r.GetString(0), r.GetString(1),
        r.GetString(2), r.GetString(3), r.GetBoolean(4), r.GetInt32(5), r.GetInt64(6));

    private async Task<object?> PlayerGames(string id)
    {
        if (!await store.HasPlatform(Ct)) return null;
        return await store.Data.Sql("""
            select g.id,g.title,a.launches,a.first_played,a.last_played from tide_platform_activity a
            join tide_platform_game g on g.id=a.game where a.player=$1 order by a.last_played desc,g.id
            """, id).Read(r => new
            {
                id = r.GetString(0), title = r.GetString(1), launches = r.GetInt32(2),
                firstPlayed = r.Time(3), lastPlayed = r.Time(4)
            }, Ct);
    }

    private async Task<IResult> ReadPlatform(string method)
    {
        if (!await store.HasPlatform(Ct)) return Fail(503, "当前大厅尚未提供《潮界工事》入口数据。");
        if (_r.Days is not (1 or 7 or 30)) return Fail(400, "请选择今日、近 7 天或近 30 天。");
        if (method == "platformHistory") return await GameHistory();

        // All queries see one consistent, read-only snapshot, even when a
        // player registers or launches while this response is being prepared.
        await using var conn = await store.Data.OpenConnectionAsync(Ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.RepeatableRead, Ct);
        await conn.Sql("set transaction read only").Run(Ct);
        var today = await conn.Sql("select (now() at time zone 'UTC')::date").Scalar<DateOnly>(Ct);
        var first = today.AddDays(1 - _r.Days);
        var midnight = first.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        if (method == "platformUsers") return await GameUsers(conn, first, today);

        var totals = (await conn.Sql("""
            select count(*),count(*) filter(where test),count(*) filter(where created>=$1),
                (select count(distinct player) from tide_platform_activity),
                (select count(distinct player) from tide_platform_daily where day between $2 and $3),
                (select count(*) from tide_match where outcome='finished' and ended>=$1),
                (select count(*) from tide_match where outcome='finished')
            from tide_player
            """, midnight, first, today).Read(r => new
            {
                accounts = r.GetInt64(0), tests = r.GetInt64(1), registrations = r.GetInt64(2),
                allPlayers = r.GetInt64(3), players = r.GetInt64(4), tideFinished = r.GetInt64(5),
                allTideFinished = r.GetInt64(6)
            }, Ct)).Single();
        var games = await conn.Sql("""
            with lifetime as (
                select game,count(*) players,sum(launches) launches,max(last_played) latest
                from tide_platform_activity group by game
            ), recent as (
                select game,count(distinct player) players,sum(launches) launches
                from tide_platform_daily where day between $1 and $2 group by game
            )
            select g.id,g.title,g.genre,g.description,g.available,g.display_order,g.revision,
                coalesce(l.players,0),coalesce(l.launches,0),l.latest,coalesce(p.players,0),coalesce(p.launches,0)
            from tide_platform_game g left join lifetime l on l.game=g.id left join recent p on p.game=g.id
            order by g.display_order,g.id
            """, first, today).Read(r =>
            {
                var game = GameRow(r);
                // Match rows currently belong only to Tideworks. Never copy
                // their counts to a new title that has no result feed.
                bool tide = game.Id == TideGameId;
                return new
                {
                    game, supported = tide, allPlayers = r.GetInt64(7), allLaunches = r.GetInt64(8),
                    latest = r.OptionalTime(9), players = r.GetInt64(10), launches = r.GetInt64(11),
                    finished = tide ? totals.tideFinished : (long?)null,
                    allFinished = tide ? totals.allTideFinished : (long?)null
                };
            }, Ct);
        var daily = await conn.Sql("""
            with dates as (
                select $1::date+i as day from generate_series(0,$2::date-$1::date) i
            ), activity as (
                select day,count(distinct player) players,sum(launches) launches
                from tide_platform_daily where day between $1 and $2 group by day
            ), registrations as (
                select (created at time zone 'UTC')::date as day,count(*) total
                from tide_player where created >= $3 group by 1
            ), results as (
                select (ended at time zone 'UTC')::date as day,count(*) total
                from tide_match where ended >= $3 and outcome='finished' group by 1
            )
            select d.day,coalesce(a.players,0),coalesce(a.launches,0),coalesce(r.total,0),coalesce(m.total,0)
            from dates d left join activity a using(day) left join registrations r using(day)
            left join results m using(day) order by d.day
            """, first, today, midnight).Read(r => new
            {
                day = r.GetFieldValue<DateOnly>(0), players = r.GetInt64(1), launches = r.GetInt64(2),
                registrations = r.GetInt64(3), tideFinished = r.GetInt64(4)
            }, Ct);
        await tx.CommitAsync(Ct);
        return Ok(new { first, today, totals, games, daily });
    }

    private async Task<IResult> GameUsers(NpgsqlConnection conn, DateOnly first, DateOnly today)
    {
        if (_r.State is not ("" or "opened" or "never")) return Fail(400, "启动筛选无效。");
        if (!await conn.Sql("select exists(select 1 from tide_platform_game where id=$1)", _r.Target).Scalar<bool>(Ct))
            return Fail(404, "找不到游戏入口。");
        var rows = await conn.Sql("""
            with launches as (
                select player,sum(launches) total from tide_platform_daily
                where game=$1 and day between $2 and $3 group by player
            )
            select p.id,p.nickname,p.test,p.created,coalesce(a.launches,0),a.first_played,a.last_played,
                coalesce(d.total,0),p.games,count(*) over()
            from tide_player p left join tide_platform_activity a on a.player=p.id and a.game=$1
            left join launches d on d.player=p.id
            where ($4='' or strpos(lower(p.id),lower($4))>0 or strpos(lower(p.nickname),lower($4))>0)
                and ($5='' or ($5='opened' and d.total>0) or ($5='never' and a.player is null))
            order by a.last_played desc nulls last,p.created desc,p.id offset $6 limit $7
            """, _r.Target, first, today, _r.Search.Trim(), _r.State, _r.Offset, _r.Limit).Read(r => new
            {
                id = r.GetString(0), name = r.GetString(1), test = r.GetBoolean(2), created = r.Time(3),
                allLaunches = r.GetInt32(4), firstPlayed = r.OptionalTime(5), lastPlayed = r.OptionalTime(6),
                launches = r.GetInt64(7), allFinished = _r.Target == TideGameId ? r.GetInt32(8) : (int?)null,
                count = r.GetInt64(9)
            }, Ct);
        return Ok(new { first, today, items = rows, total = rows.FirstOrDefault()?.count ?? 0 });
    }

    // The append-only audit is the catalog history. Each successful entry
    // carries the complete original snapshot, including the initial version.
    private async Task<IResult> GameHistory()
    {
        if (_r.Target != TideGameId) return Fail(400, "尚不支持管理该游戏。");
        var rows = await store.Data.Sql("""
            select request_id,at,actor,action,reason,prior,changed,count(*) over() from tide_ops.audit
            where target=$1 and action in ('platform.publish','platform.rollback') and outcome='success'
            order by id desc offset $2 limit $3
            """, _r.Target, _r.Offset, _r.Limit).Read(r => new
            {
                requestId = r.GetString(0), at = r.Time(1), actor = r.GetString(2), action = r.GetString(3),
                reason = r.GetString(4), before = r.OptionalJson(5), after = r.OptionalJson(6), count = r.GetInt64(7)
            }, Ct);
        return Ok(new { items = rows, total = rows.FirstOrDefault()?.count ?? 0 });
    }

    private async Task<Review> ReviewGame()
    {
        if (_r.Target != TideGameId || !await store.HasPlatform(Ct)) return Invalid("尚不支持管理该游戏。");
        var current = (await store.Data.Sql("""
            select id,title,genre,description,available,display_order,revision from tide_platform_game where id=$1
            """, _r.Target).Read(GameRow, Ct)).SingleOrDefault();
        if (current == null) return Invalid("找不到该游戏。");
        var edit = _r.Catalog;
        if (edit == null || current.Revision != edit.Revision) return Invalid("入口配置已更新，请刷新再编辑。");
        bool rollback = _r.Action == "platform.rollback";
        string summary;
        if (rollback)
        {
            if (edit.Description != null || edit.Available.HasValue || edit.DisplayOrder.HasValue)
                return Invalid("恢复历史时不能同时更改入口配置。");
            var prior = await store.Data.Sql("""
                select prior::text from tide_ops.audit where request_id=$1 and target=$2
                    and action in ('platform.publish','platform.rollback') and outcome='success'
                """, _r.Reference, current.Id).Scalar<string>(Ct);
            if (prior == null) return Invalid("查不到原始入口版本。");
            var previous = Secure.Parse<CatalogItem>(prior);
            if (previous.Id != current.Id || previous.Revision >= current.Revision)
                return Invalid("历史入口版本不适用于此游戏。");
            edit = new(current.Revision, previous.Description, previous.DisplayOrder, previous.Available);
            summary = $"将《{current.Title}》的版本 {previous.Revision} 恢复为一个新版本。";
        }
        else summary = $"更新《{current.Title}》入口。";
        if (edit.DisplayOrder is not (>= 0 and <= 9999) || !edit.Available.HasValue)
            return Invalid("请填写 0 至 9999 的排序值并明确入口状态。");
        var description = edit.Description?.Trim();
        if (string.IsNullOrEmpty(description) || description.Length > 240 || description.Any(char.IsControl))
            return Invalid("游戏简介须为一行 1 至 240 个字符。");
        var changed = current with { Description = description, DisplayOrder = edit.DisplayOrder.Value,
            Available = edit.Available.Value };
        if (changed == current) return Invalid("入口配置没有变化。");
        if (!changed.Available) summary += "暂停后将阻止新启动。已有房间、进行中的对局和断线重连不受影响。";
        else if (!current.Available) summary += "玩家可以重新进入游戏。";
        return new Review(summary, current, changed with { Revision = current.Revision + 1 });
    }

    private async Task<IResult> PublishGame(Review review, CancellationToken ct)
    {
        var before = (CatalogItem)review.Before!;
        var next = (CatalogItem)review.After!;
        await using var conn = await store.Data.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        int updated = await conn.Sql("""
            update tide_platform_game set description=$1,display_order=$2,available=$3,revision=revision+1
            where id=$4 and revision=$5 and description=$6 and display_order=$7 and available=$8
                and title=$9 and genre=$10
            """, next.Description, next.DisplayOrder, next.Available, before.Id, before.Revision,
            before.Description, before.DisplayOrder, before.Available, before.Title, before.Genre).Run(ct);
        bool ok = updated == 1;
        string message = ok ? $"《{next.Title}》入口 v{next.Revision} 已生效" : "入口版本已变化，请刷新后重新预览。";
        int logged = await conn.Sql("""
            update tide_ops.audit set outcome=$2,message=$3,prior=$4::jsonb,changed=$5::jsonb
            where request_id=$1 and outcome='pending'
            """, _id, ok ? "success" : "rejected", message, Secure.Format(before),
            Secure.Format(ok ? next : before)).Run(ct);
        if (logged != 1) throw new InvalidOperationException("未能确认入口变更记录。");
        await tx.CommitAsync(ct);
        _pending = false;
        return ok ? Ok(null, message) : Fail(409, message);
    }
}
