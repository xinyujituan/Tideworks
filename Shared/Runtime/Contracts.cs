using System;

namespace Tide.Sim
{
    // Numeric values are part of the replay and wire format. Append new entries only.
    public enum Kind : byte
    {
        None, Ore, Core, Turbine, Depot, Yard, Hangar, Lab, Relay, Beacon, Workshop, Spire,
        Harvester, Scout, Guard, Lancer, Surge, Mender, Bastion, Glider, Wisp, Tempest, Weaver, Rook,
        Barracks = 24, Runner, Carrier, Modular, Engineer, Missile, Rotor = 30, Jetpack = 31, Flak = 32,
        Medic = 33, House = 35, Spy = 36, Sniper, Drone
    }

    public enum TerrainKind : byte { Ground, Water, Cliff, Tide, Bridge, Fixture }
    public enum Op : byte
    {
        None, Move, AttackMove, Patrol, Attack, Follow, Harvest, Hold, Stop, Retreat,
        Build, Train, Cancel, Promote, Sell, Repair, Rally, Research, Ping, Surrender, Board, Disembark, Scatter, ForceFire, Infiltrate
    }

    public enum EventKind : byte
    {
        Built, Trained, Damaged, Destroyed, Depleted, LowPower, PowerRestored, Blocked,
        Research, Ping, TideWarning, TideChanged, Eliminated, Victory,
        EconomyWarning, EconomyResumed, EconomyDraw,
        LineCaptured, LineCut, LineRestored, Embarked, Disembarked,
        Sabotage, Theft, Intelligence, DroneStrike, SpyExposed, Relief
    }

    [Serializable]
    public sealed class Seat
    {
        public string name = "";
        public int team, faction, ai, style;
        internal Seat Copy() => (Seat)MemberwiseClone();
    }

    [Serializable]
    public sealed class MatchConfig
    {
        public int map, seed = 42, credits = 1200, victory, timeLimit = 1800;
        // Offline learning mode changes the training opponent's decisions only.
        public bool tutorial;
        // Zero is an ordinary match. Story operations are local, fixed-scenario games only.
        public int mission;
        public Seat[] seats;

        public string Validate()
        {
            if ((uint)map >= (uint)MapData.Capacities.Length) return "地图编号无效";
            if (seats == null || seats.Length < 2 || seats.Length > MapData.Capacities[map]) return "地图容纳不了当前阵容";
            if (credits < 300 || credits > 10000) return "初始资源应在 300 到 10000 之间";
            if ((uint)victory > TideLine.Mode) return "未知胜利规则";
            if (timeLimit < 60 || timeLimit > 7200) return "对局时限应在 60 秒到 2 小时之间";
            bool opposing = false;
            for (int i = 0; i < seats.Length; ++i)
            {
                Seat s = seats[i];
                if (s == null || (uint)s.team > 7 || (uint)s.faction >= Nations.Count || (uint)s.ai > 3 || (uint)s.style > 3)
                    return "席位参数无效";
                if (s.name != null && s.name.Length > 64) return "名称过长";
                if (s.team != seats[0].team) opposing = true;
            }
            if (mission != 0) return Campaign.Validate(this);
            if (victory == TideLine.Mode) return TideLine.Validate(this);
            return opposing ? "" : "至少需要两支不同的队伍";
        }

        internal MatchConfig Copy()
        {
            var copy = (MatchConfig)MemberwiseClone();
            copy.seats = Array.ConvertAll(seats, s => s.Copy());
            return copy;
        }
    }

    [Serializable]
    public sealed class Cmd
    {
        public int seq, tick, target, index;
        public Op op;
        public Kind kind;
        public int[] ids;
        public float x, z;
        public bool append;

        internal Cmd Copy()
        {
            var copy = (Cmd)MemberwiseClone();
            copy.ids = ids == null ? null : (int[])ids.Clone();
            return copy;
        }
    }

    [Serializable]
    public struct EntityState
    {
        public int id, owner, hp, maxHp, cargo, progress, train, target, lastHit, lastAction;
        // A short-lived, visible shot, independent of the current order. A
        // lethal shot can refer to an already public destruction event.
        public int impactTarget;
        // Private force-fire aim. Map coordinates in 1/128 tiles fit in
        // 15 bits per axis. Reserve zero so even a shot at (0,0) is valid.
        public int impactPoint;
        public float impactX => ((impactPoint-1)&32767)/128f;
        public float impactZ => ((impactPoint-1)>>15)/128f;
        // Mounted weapon wear, separate from hull HP. 100 means the mount is gone.
        public int weaponDamage;
        public int experience;
        public int stars => Veterancy.Stars(experience);
        public bool waitingFunds;
        public Kind kind;
        // Compact, own-seat passenger list. The mounted module is visible
        // on the vehicle, but boarding lists and passengers' IDs are private.
        public int manifest;
        public FlightStage flight;
        public int altitude, airfield;
        public Kind module;
        public float x, z, dx, dz;
        public Op order;
        public bool idle, repairing, blocked;
        public Kind[] queue;
    }

    [Serializable]
    public struct PlayerState
    {
        public string name;
        public int team, faction, ai, credits, power, used, tech, units, buildings, kills, losses, gathered, produced, spent, lastSeq;
        public bool eliminated;
        // Incoming loss of power and the owner's last two successful operations.
        // These timers are private while a match is in progress.
        public int outageUntil, sabotageUntil, scanUntil;
        public bool Powered => outageUntil == 0 && power >= used;
    }

    [Serializable]
    public struct SimEvent
    {
        public int id, tick, owner, entity, target;
        public float x, z;
        public EventKind kind;
        public Kind type;
    }

    [Serializable]
    public sealed class Snapshot
    {
        public int tick, seat, map, seed, winner, tideTicks, timeLimit, victory;
        public bool ended, tideOpen;
        public MissionProgress story;
        public PlayerState[] players;
        public EntityState[] entities;
        public byte[] fog;
        public SimEvent[] events;
        public LineNode[] nodes = Array.Empty<LineNode>();
        public int[] scores = Array.Empty<int>();
        // Visible occupied *cells* whose building or resource centre is still
        // out of sight. Never describes the object's ID, owner, type or extent.
        // Sorted, unique, flattened as z * map.width + x. Missing means empty.
        public int[] blockedCells;
        // Visible or last-seen terrain, sorted by cell. Low byte 255 means cleared.
        public int[] terrainDamage = Array.Empty<int>();

        // Internal planners and explicitly pooled network buffers reuse an
        // array as the fog changes. Normal views and decoded frames are exact.
        [NonSerialized] internal int active = -1;
        // Derived from the world locally or the binary packet header online.
        // No field is appended to the public JSON layout.
        [field: NonSerialized] public bool UsesBarracks { get; internal set; } = true;
        [field: NonSerialized] public bool UsesNations { get; internal set; } = true;
        [field: NonSerialized] public bool UsesManeuvers { get; internal set; }
        [field: NonSerialized] public bool UsesRefinerySlots { get; internal set; }
        [field: NonSerialized] public bool UsesTowerRange { get; internal set; }
        [field: NonSerialized] public bool UsesFrontline { get; internal set; }
        [field: NonSerialized] public bool UsesFieldDamage { get; internal set; }
        [field: NonSerialized] public bool UsesLogistics { get; internal set; }
        [field: NonSerialized] public bool UsesOperations { get; internal set; }
        [field: NonSerialized] public bool UsesVeterancy { get; internal set; }
        [field: NonSerialized] public bool UsesTraffic { get; internal set; }
        [field: NonSerialized] public bool UsesAirOps { get; internal set; }
        [field: NonSerialized] public bool UsesCombinedArms { get; internal set; }
        public int EntityCount => active >= 0 ? active : entities?.Length ?? 0;

        // Snapshots and deltas both preserve ascending stable IDs.
        public EntityState Find(int id)
        {
            int lo = 0, hi = EntityCount - 1;
            while (lo <= hi)
            {
                int mid = lo + (hi - lo) / 2;
                var e = entities[mid];
                if (e.id == id) return e;
                if (e.id < id) lo = mid + 1;
                else hi = mid - 1;
            }
            return default;
        }
    }

    [Serializable]
    public sealed class ReplayData
    {
        public int version = 1;
        public string simulation = "1.0.0";
        public MatchConfig config;
        public ReplayAction[] actions;
        public ReplayKey[] keys;
        public int tick, hash;
    }

    [Serializable]
    public struct ReplayKey
    {
        public int tick, actionCount, hash;
        public string full;
    }

    [Serializable]
    public struct ReplayAction
    {
        public int tick, seat, level;
        public Cmd cmd;
    }
}
