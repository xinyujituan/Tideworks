using System;
using System.Collections.Generic;
using System.IO;

namespace Tide.Sim
{
    public sealed partial class World
    {
        public const string RulesVersion = "1.15.0";
        public bool UsesLogistics { get; private set; }
        public bool UsesOperations { get; private set; }
        public bool UsesVeterancy { get; private set; }
        private bool marchYield;
        public bool UsesFieldDamage { get; private set; }
        public bool UsesFrontline { get; private set; }
        partial void HashDemolition(Action<int> add);
        public bool UsesTowerRange { get; private set; }
        public bool UsesRefinerySlots { get; private set; }
        public bool UsesManeuvers { get; private set; }
        public bool UsesAirOps { get; private set; }
        public bool UsesTraffic { get; private set; }
        public bool UsesCombinedArms { get; private set; }
        public bool UsesNations { get; private set; }
        public bool UsesBarracks { get; private set; }
        private bool before131, rules141;
        private bool legacyRoutes, legacyCollision, legacyOpening, legacyEnd, legacySpacing, legacyPlacement;
        private string activeRules = RulesVersion;
        private readonly List<ReplayKey> keys = new List<ReplayKey>(20);

        private ReplayKey CaptureKey()
        {
            return new ReplayKey {
                tick = Tick, actionCount = recording.Count, hash = StateHash(),
                full = FrameCodec.EncodeBase64(View(-1))
            };
        }

        public ReplayData Replay()
        {
            if (benchmarkScenario >= 0) throw new InvalidOperationException("基准场景不记录回放");
            var actions = recording.ToArray();
            for (int i = 0; i < actions.Length; ++i) actions[i].cmd = actions[i].cmd?.Copy();
            var frames = new ReplayKey[keys.Count + 1];
            keys.CopyTo(frames);
            frames[keys.Count] = CaptureKey();
            return new ReplayData { simulation = activeRules,
                config = config.Copy(), tick = Tick, actions = actions, hash = StateHash(), keys = frames };
        }

        // For offline resumption only. Never grant the holder of a replay file
        // authority over an online room. Regenerate legal past actions, then
        // start fresh AI plans using only each team's current filtered view.
        public static World Restore(ReplayData data)
        {
            var player = new ReplayPlayer(data);
            while (player.Step()) { }
            if (!player.Verified) throw new InvalidDataException("规则版本或存档校验不匹配，无法继续");
            var w = player.World;
            foreach (var entry in data.actions)
            {
                var action = entry;
                action.cmd = entry.cmd?.Copy();
                w.recording.Add(action);
            }
            if (data.keys != null && data.keys.Length > 0)
            {
                w.keys.Clear();
                // The final frame is only a validation marker. A periodic
                // checkpoint for the same tick, if present, is retained.
                for (int i = 0; i < data.keys.Length - 1; ++i) w.keys.Add(data.keys[i]);
            }
            w.playingBack = false;
            return w;
        }

        public int StateHash()
        {
            int hash = 486187739;
            void add(int v) => hash = unchecked((hash ^ v) * 16777619);
            add(Tick); add(Winner); add(Ended ? 1 : 0); add(config.map); add(config.seed); add(TideTicks);
            if (UsesBarracks) { add(UsesLogistics ? 1150 : UsesOperations ? 1140 : UsesVeterancy ? 1130 : marchYield ? 1121 : UsesFieldDamage ? 1120 : UsesFrontline ? 1110 : UsesTowerRange ? 1101 : UsesRefinerySlots ? 1100 : UsesManeuvers ? 190 : UsesAirOps ? 180 : UsesTraffic ? 170 : UsesCombinedArms ? 160 : UsesNations ? 150 : 140); add(config.victory); }
            if (UsesFrontline) HashDemolition(add);
            if (UsesOperations) HashOperations(add);
            if (!legacyEnd && shortageSince >= 0) add(shortageSince);
            for (int i = 0; i < players.Length; ++i)
            {
                var p = players[i];
                add(p.credits); add(p.gathered); add(p.spent); add(p.units); add(p.buildings);
                if (UsesNations) { add(p.team); add(p.faction); }
                add(p.tech); add(p.kills); add(p.losses); add(p.lastSeq); add(p.ai);
            }
            for (int i = 0; i < live.Count; ++i)
            {
                var a = live[i];
                add(a.id); add(a.owner); add((int)a.kind); add(a.hp); add(a.x); add(a.z);
                if (UsesVeterancy) { add(a.experience); add(a.lastHit); }
                if (UsesOperations && a.kind==Kind.Spy) { add(a.detectedTeams); add(a.lastExposure); }
                if (UsesFieldDamage && FieldDamage.HasWeapon(a.kind)) { add(a.weaponDamage); add(a.rebuild); }
                if (!before131 && a.kind == Kind.Harvester) add(a.workerPhase);
                if (UsesTraffic && a.unit)
                {
                    add(a.dockId); add(a.dockX); add(a.dockZ);
                    add(a.avoidSide); add(a.avoidUntil); add(a.stuck);
                    if (marchYield && a.clearUntil > Tick) { add(a.clearUntil); add(a.clearFromX); add(a.clearFromZ); }
                    if (UsesLogistics && a.bodyRadius==Half)
                    {
                        add(a.settledGoal);
                        if(a.settledGoal!=0 && a.clearUntil<=Tick){add(a.clearFromX);add(a.clearFromZ);}
                    }
                    add(a.order.slotX); add(a.order.slotZ);
                }
                if (UsesAirOps && a.unit)
                {
                    if (a.kind == Kind.Harvester) { add(a.order.fixedMine ? 1 : 0); add(a.unloading ? 1 : 0); }
                    if (UsesRefinerySlots && a.kind == Kind.Harvester)
                    {
                        add(a.tipStart); add(a.rejectedDepot); add(a.reconsiderAt);
                    }
                    if (a.d.air)
                    {
                        add((int)a.flight); add(a.fieldId); add(a.bay); add(a.azimuth); add(a.altitude);
                        add(a.service); add(a.returnBy); add(a.runUntil); add(a.escapeUntil); add(a.flightSide);
                        add(a.approachSince); add(a.fixUntil); add(a.fixX); add(a.fixZ);
                        add(a.avoidSide); add(a.avoidUntil);
                    }
                    add(a.orderCount);
                    for(int j=0;j<a.orderCount;++j)
                    {
                        var q=a.orders[j]; add((int)q.op); add(q.target); add(q.x); add(q.z);
                        if (UsesFrontline && q.op==Op.ForceFire) add(q.demolish ? 1 : 0);
                        add(q.slotX); add(q.slotZ); add(q.fixedMine ? 1 : 0);
                    }
                }
                if (UsesManeuvers && a.kind==Kind.Ore) add(a.oreWaves);
                if (UsesManeuvers && a.order.op==Op.Patrol)
                {
                    add(a.order.fromX); add(a.order.fromZ);
                    add((int)a.patrolTail.op); add(a.patrolTail.x); add(a.patrolTail.z);
                    add(a.patrolTail.slotX); add(a.patrolTail.slotZ);
                }
                if (UsesNations && a.quietSince >= 0) add(a.quietSince);
                if (UsesCombinedArms && a.seated > 0)
                {
                    add(a.seated);
                    for (int j = 0; j < a.seated; j++)
                    {
                        var guest = a.passengers[j];
                        add(guest.id); add(guest.owner); add((int)guest.kind);
                        add(guest.hp); add(guest.cooldown); add(guest.cargo);
                        if (UsesVeterancy) { add(guest.experience); add(guest.lastHit); }
                    }
                }
                if (rules141 && a.d.air)
                {
                    add(a.airRally ? 1 : 0);
                    if (a.airRally) add(a.settleUntil);
                }
                add(a.cargo); add(a.remaining); add(a.cooldown); add(a.victim); add(a.queueCount);
                if (UsesBarracks && a.d.building)
                {
                    add(a.rallyX); add(a.rallyZ); add(a.rallyTarget);
                    add(a.repairing ? 1 : 0); add(a.blocked ? 1 : 0);
                }
                add((int)a.order.op); add(a.order.x); add(a.order.z); add(a.order.target);
                if (UsesFrontline && a.order.op==Op.ForceFire) add(a.order.demolish ? 1 : 0);
                for (int j = 0; j < a.queueCount; ++j)
                {
                    add((int)a.queue[j]); add(a.work[j]);
                    if (UsesVeterancy) add(a.unpaid!=null && a.unpaid[j] ? 1 : 0);
                }
            }
            if (stations != null)
            {
                add(TideLine.Mode);
                foreach (var site in stations)
                {
                    add(site.id); add(site.x); add(site.z); add(site.links); add(site.home);
                    add(site.owner); add(site.captor); add(site.progress);
                    add(site.contested ? 1 : 0); add(site.linked ? 1 : 0);
                }
                foreach (int score in teamScores) add(score);
            }
            return hash;
        }

        private void ConfigureRules(string simulation)
        {
            legacyRoutes = string.IsNullOrEmpty(simulation) || simulation == "1.0.0";
            legacyCollision = legacyRoutes || simulation == "1.1.0";
            legacyOpening = legacyCollision || simulation == "1.1.1";
            legacyEnd = legacyOpening || simulation == "1.2.0";
            legacySpacing = legacyEnd || simulation == "1.2.1";
            legacyPlacement = legacySpacing || simulation == "1.2.2";
            if (!legacyPlacement && simulation != "1.2.3" && simulation != "1.3.0" &&
                simulation != "1.3.1" && simulation != "1.4.0" && simulation != "1.4.1" && simulation != "1.5.0" && simulation != "1.6.0" && simulation != "1.7.0" && simulation != "1.8.0" && simulation != "1.9.0" &&
                simulation != "1.10.0" && simulation != "1.10.1" && simulation != "1.11.0" &&
                simulation != "1.12.0" && simulation != "1.12.1" && simulation != "1.13.0" && simulation != "1.14.0" && simulation != RulesVersion)
                throw new InvalidDataException("缺少此回放使用的规则版本 · " + simulation);
            activeRules = legacyRoutes ? "1.0.0" : simulation;
            UsesLogistics = activeRules == RulesVersion;
            UsesOperations = UsesLogistics || activeRules == "1.14.0";
            UsesVeterancy = UsesOperations || activeRules == "1.13.0";
            marchYield = UsesVeterancy || activeRules == "1.12.1";
            UsesFieldDamage = marchYield || activeRules == "1.12.0";
            UsesFrontline = UsesFieldDamage || activeRules == "1.11.0";
            UsesTowerRange = UsesFrontline || activeRules == "1.10.1";
            UsesRefinerySlots = UsesTowerRange || activeRules == "1.10.0";
            UsesManeuvers = UsesRefinerySlots || activeRules == "1.9.0";
            UsesAirOps = UsesManeuvers || activeRules == "1.8.0";
            UsesTraffic = UsesAirOps || activeRules == "1.7.0";
            UsesCombinedArms = UsesTraffic || activeRules == "1.6.0";
            UsesNations = UsesCombinedArms || activeRules == "1.5.0";
            rules141 = UsesNations || activeRules == "1.4.1";
            UsesBarracks = rules141 || activeRules == "1.4.0";
            before131 = !UsesBarracks && activeRules != "1.3.1";
        }
        internal void BeginReplay() => playingBack = true;
        internal void Play(ReplayAction action)
        {
            if (action.level >= 0) SetAI(action.seat, action.level);
            else
            {
                string problem = SubmitCore(action.seat, action.cmd, true);
                if (problem.Length != 0) throw new InvalidDataException("回放指令不再适用 · " + Tick + " · " + problem);
            }
        }
    }

    public sealed class ReplayPlayer
    {
        private readonly ReplayData data;
        private int position, nextKey;
        private bool consistent = true;
        public World World { get; }
        public bool Finished => World.Tick == data.tick;
        public bool Verified => Finished && consistent && nextKey == (data.keys?.Length ?? 0) &&
                                position == data.actions.Length && World.StateHash() == data.hash;

        public ReplayPlayer(ReplayData data)
        {
            if (data?.config == null || data.version != 1 || data.actions == null || data.tick < 0 ||
                data.tick > 7200 * World.Hz || data.actions.Length > 2000000 || (data.keys?.Length ?? 0) > 24)
                throw new InvalidDataException("回放数据缺失或版本不匹配");
            this.data = data;
            World = new World(data.config, data.simulation);
            World.BeginReplay();
            Apply();
        }

        private void Apply()
        {
            VerifyKeys();
            while (position < data.actions.Length && data.actions[position].tick == World.Tick)
            {
                World.Play(data.actions[position++]);
                VerifyKeys();
            }
            if (position < data.actions.Length && data.actions[position].tick < World.Tick)
                throw new InvalidDataException("回放指令顺序错误");
        }

        private void VerifyKeys()
        {
            if (data.keys == null) return;
            while (nextKey < data.keys.Length)
            {
                var key = data.keys[nextKey];
                if (key.tick != World.Tick || key.actionCount != position) break;
                if (key.hash != World.StateHash() || key.full != FrameCodec.EncodeBase64(World.View(-1)))
                    consistent = false;
                ++nextKey;
            }
        }

        public Snapshot KeyFrame(int index)
        {
            if (data.keys == null || (uint)index >= (uint)data.keys.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
            return FrameCodec.Decode(Convert.FromBase64String(data.keys[index].full));
        }

        public bool Step()
        {
            if (Finished) return false;
            if (World.Ended) throw new InvalidDataException("回放提前结束");
            World.Step();
            Apply();
            return true;
        }
    }
}
