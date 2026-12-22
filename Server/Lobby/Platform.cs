using Tide.Net;
using static Tide.Wire.Wire;

namespace Tide.Lobby;

internal sealed partial class Harbour
{
    // The catalog is content, not a source of program paths. New local games
    // must also be supported by the client and added here explicitly.
    private static bool SupportedGame(string? id) => id is "tideworks";

    private async Task OpenLibrary(Change db, string player, LobbyRequest request, LobbyReply reply, bool launch)
    {
        // Preserve the same rolling-upgrade boundary used at sign-in. Opening
        // the library never issues a new ticket, epoch or seat assignment.
        var open = db.Of(player);
        if (open != null && open.Allocated()) CheckBoundClient(db, open, request);
        else CheckVersion(request);

        if (launch)
        {
            Check(SupportedGame(request.target), "GAME_UNKNOWN", "当前客户端不支持这款游戏");
            // Keep the catalog decision and both counters in a single transaction.
            // An operator can change availability concurrently via the admin site.
            bool enabled = await db.Single("SELECT available FROM tide_platform_game WHERE id=$1 FOR SHARE",
                r => r.GetBoolean(0), request.target);
            Check(enabled, "GAME_UNAVAILABLE", "该游戏入口暂未开放");
            await db.Execute("""
                WITH recorded AS (
                    INSERT INTO tide_platform_activity(player,game,launches)
                    VALUES($1,$2,1)
                    ON CONFLICT(player,game) DO UPDATE SET
                        last_played=greatest(tide_platform_activity.last_played,excluded.last_played),
                        launches=least(tide_platform_activity.launches::bigint+1,2147483647)::int
                    RETURNING player,game
                )
                INSERT INTO tide_platform_daily(day,game,player,launches)
                SELECT (now() AT TIME ZONE 'UTC')::date,game,player,1 FROM recorded
                ON CONFLICT(day,game,player) DO UPDATE SET
                    launches=least(tide_platform_daily.launches::bigint+1,2147483647)::int
                """, player, request.target);
        }

        reply.games = await db.Query("""
            SELECT g.id,g.title,g.genre,g.description,g.available,a.last_played,coalesce(a.launches,0)
            FROM tide_platform_game g
            LEFT JOIN tide_platform_activity a ON a.game=g.id AND a.player=$1
            ORDER BY g.display_order,g.id
            """, row => new PlatformGame
            {
                id=row.GetString(0), title=row.GetString(1), genre=row.GetString(2),
                description=row.GetString(3), available=row.GetBoolean(4) && SupportedGame(row.GetString(0)),
                lastPlayed=row.IsDBNull(5) ? "" : row.GetDateTime(5).ToString("O"), launches=row.GetInt32(6)
            }, player);
        await IncludeRoom(db, reply, player);
    }
}

