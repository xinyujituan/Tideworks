using Microsoft.AspNetCore.Http;

namespace Tide.Admin;

internal sealed partial class AdminApi
{
    // Admin-only fixtures do not own player/match data.
    private Task<bool> HasMatchHistory() => store.Data.Sql("""
        select to_regclass('tide_player') is not null and to_regclass('tide_match') is not null
           and to_regclass('tide_result') is not null
        """).Scalar<bool>(Ct);

    private sealed record Standing(long Rank, string Id, string Name, long Matches, long Wins,
        long Draws, long Losses, DateTimeOffset Latest);

    private sealed record NationTotal(int Faction,long Picks,long Wins,long Draws);
    private async Task<IResult> ReadStandings()
    {
        if (_r.Map < -1 || _r.Map >= store.Policies.MapNames.Length) return Fail(400, "请选择有效的地图。");
        if (_r.Victory is < -1 or > 2) return Fail(400, "请选择有效的胜利规则。");
        if (_r.Days is not (0 or 1 or 7 or 30)) return Fail(400, "请选择今日、近 7 天、近 30 天或全部时间。");
        if (!await HasMatchHistory()) return Fail(503, "当前大厅尚未提供已结算对局。");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        DateOnly? first = _r.Days == 0 ? null : today.AddDays(1 - _r.Days);
        var since = first?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var victory = _r.Victory == -1 ? "" : _r.Victory.ToString(System.Globalization.CultureInfo.InvariantCulture);
        // Use the same immutable player results as the history screen. Keep
        // account classes separate, including when both enter a mixed match.
        // Search happens after rank(), so pages and narrow searches preserve
        // a tied global rank. Return totals even if the page is now empty.
        // Work with standalone admin fixtures and with an older lobby during rollout.
        // Only the join below changes. The filters and summary share one database snapshot.
        bool hasNations=await store.Data.Sql("select to_regclass('tide_nation_pick') is not null").Scalar<bool>(Ct);
        string choices=hasNations
            ? "left join tide_nation_pick n on n.match=r.match and n.player=r.player"
            : "left join (select null::smallint as faction) n on false";
        var rows = await store.Data.Sql($"""
            with settled as (
                select m.id, r.player, r.result, m.ended, n.faction
                from tide_match m join tide_result r on m.id=r.match join tide_player p on p.id=r.player
                {choices}
                where m.outcome='finished' and m.replay is not null and r.result in ('win','loss','draw')
                  and p.test=$1 and ($2::timestamptz is null or m.ended>=$2)
                  and ($3='' or coalesce(m.lineup->>'victory','0')=$3) and ($7=-1 or m.map=$7)
            ), countries as (
                select faction, count(*) picks, count(*) filter(where result='win') wins,
                    count(*) filter(where result='draw') draws
                from settled where faction between 0 and 12 group by faction
            ), scores as (
                select player, count(*) played, count(*) filter(where result='win') wins,
                    count(*) filter(where result='draw') draws, max(ended) latest
                from settled group by player
            ), ranked as (
                select rank() over(order by s.wins desc) place, p.id, p.nickname,
                       s.played, s.wins, s.draws, s.latest
                from scores s join tide_player p on s.player=p.id
            ), filtered as (
                select * from ranked where $4='' or strpos(lower(id), lower($4))>0
                    or strpos(lower(nickname), lower($4))>0
            ), summary as (
                select (select count(distinct id) from settled) finished,
                       (select count(*) from ranked) players,
                       (select count(*) from filtered) total,
                       (select coalesce(json_agg(c order by c.picks desc,c.faction),'[]'::json)::text from countries c) nations
            )
            select s.finished,s.players,s.total,f.place,f.id,f.nickname,f.played,f.wins,f.draws,f.latest,s.nations
            from summary s left join (
                select * from filtered order by place,id offset $5 limit $6
            ) f on true order by f.place,f.id
            """, _r.TestAccounts, since, victory, _r.Search.Trim(), _r.Offset, _r.Limit, _r.Map).Read(r => new
            {
                finished = r.GetInt64(0), players = r.GetInt64(1), total = r.GetInt64(2),
                countries=r.GetString(10),
                row = r.IsDBNull(3) ? null : new Standing(r.GetInt64(3), r.GetString(4), r.GetString(5),
                    r.GetInt64(6), r.GetInt64(7), r.GetInt64(8),
                    r.GetInt64(6) - r.GetInt64(7) - r.GetInt64(8), r.Time(9))
            }, Ct);
        var head = rows[0];
        return Ok(new
        {
            first, today, _r.TestAccounts, _r.Victory, _r.Map, head.finished, head.players, head.total,
            nations=System.Text.Json.JsonSerializer.Deserialize<NationTotal[]>(head.countries,System.Text.Json.JsonSerializerOptions.Web) ?? [],
            items = rows.Select(x => x.row).OfType<Standing>().ToArray()
        });
    }
}
