using System;
using Tide.Sim;

namespace Tide.Net
{
    // Wire format. Never add tokens, internal IDs or password hashes to public room records.
    // All DTOs use public fields, numeric enums, null-free arrays and flat objects for JsonUtility.
    public static class Online
    {
        public const string Version = "1.0.1";
        public const string LobbyUrl = "http://127.0.0.1:47210";
        public const string Api = "/api/";
        public const string Play = "/play";
    }

    [Serializable]
    public sealed class LobbyRequest
    {
        public string version = Online.Version, rules = World.RulesVersion;
        public string account = "", password = "", name = "", room = "", matchId = "";
        public string text = "", query = "", target = "", region = "";
        public int map = -1, credits, timeLimit = 1800, victory, slot, team, faction, ai, style, limit;
        public bool ready, hidden, closed, takeover = true;
        public bool freeAlliance;
        public string revision = "", allianceId = "";
    }

    [Serializable]
    public sealed class LobbyReply
    {
        public bool ok;
        public string rules = World.RulesVersion;
        public string code = "", error = "", token = "", serverVersion = "", announcement = "", minVersion = "";
        public string node = "", ticket = "", replay = "", message = "";
        public int seat = -1, defaultCredits, maxAi, maxSeats;
        public int[] maps = Array.Empty<int>();
        public Profile me;
        public Room room;
        // Room listings and other players never carry pending invitations.
        public AllianceOffer[] alliances = Array.Empty<AllianceOffer>();
        public Room[] rooms = Array.Empty<Room>();
        public History[] history = Array.Empty<History>();
        public Notice[] notices = Array.Empty<Notice>();
        public Friend[] friends = Array.Empty<Friend>();
        public PlatformGame[] games = Array.Empty<PlatformGame>();
    }

    [Serializable]
    public sealed class PlatformGame
    {
        public string id = "", title = "", genre = "", description = "", lastPlayed = "";
        public int launches;
        public bool available;
    }

    [Serializable]
    public sealed class Profile
    {
        public string id = "", account = "", name = "";
        public int games, wins, draws, losses;
    }

    [Serializable]
    public sealed class Notice
    {
        public string id = "", text = "", room = "", at = "";
    }

    [Serializable]
    public sealed class Friend
    {
        public string id = "", name = "", status = "";
        public bool online;
    }

    [Serializable]
    public sealed class History
    {
        public string matchId = "", at = "", room = "", result = "", version = "";
        public int map, winner, team, ticks, victory;
        public int faction = -1;
        public bool freeAlliance;
        public string rules = "";
        public int[] teams = Array.Empty<int>();
        public int[] scores = Array.Empty<int>();
    }

    [Serializable]
    public sealed class AllianceOffer
    {
        public string id = "", from = "", to = "";
    }

    [Serializable]
    public sealed class Room
    {
        public string rules = "", revision = "";
        public bool freeAlliance;
        public string id = "", name = "", host = "", phase = "", matchId = "", reason = "", nodeId = "", region = "";
        public int map, credits, timeLimit, victory, limit, queue, seed, winner = -1, ticks;
        public bool hidden, locked, takeover, quick;
        public Slot[] slots = Array.Empty<Slot>();
        public int maxSeats, maxAi;
        public int[] maps = Array.Empty<int>();
        public int[] scores = Array.Empty<int>();
    }

    [Serializable]
    public sealed class Slot
    {
        public string id = "", name = "";
        public int slot, seat = -1, team, faction, ai, style, progress;
        public bool ready, closed, online;
    }

    [Serializable]
    public sealed class PlayRequest
    {
        public string rules = World.RulesVersion;
        public string matchId = "", ticket = "", control = "";
        public int ack = -1, progress = 100;
        public int eventAck;
        public Cmd[] commands = Array.Empty<Cmd>();
    }

    [Serializable]
    public sealed class PlayReply
    {
        public bool ok;
        public string code = "", error = "", phase = "", control = "", frame = "";
        public int tick, baseline = -1, seq, remainingMs, winner = -1, seat = -1;
        public int[] progress = Array.Empty<int>();
        public Refusal[] refusals = Array.Empty<Refusal>();
        public SimEvent[] recent = Array.Empty<SimEvent>();
        public bool eventsTruncated;
    }

    [Serializable]
    public sealed class Refusal
    {
        public int seq;
        public string reason = "";
    }
}

