using System;
using System.Collections.Generic;

namespace Tide.Sim
{
    public sealed partial class World
    {
        public Action<string> DecisionLog;
        private Bot CreatePlanner(int seat, int level)
        {
            var own = config.seats[seat];
            uint state = unchecked((uint)config.seed * 2654435761u + (uint)(seat + 13) * 197u);
            if (rules141 && !config.tutorial && own.style == 0)
            {
                // A stable stream per team and teammate ordinal. Swapping two
                // solo starting slots now preserves each commander's opening.
                int key = own.team;
                for (int j = 0; j < seat; ++j)
                    if (config.seats[j].team == own.team) key += 8;
                unchecked
                {
                    state = (uint)config.seed ^ (uint)(key + 1) * 0x9e3779b9u;
                    state = (state ^ (state >> 16)) * 0x7feb352du;
                    state = (state ^ (state >> 15)) * 0x846ca68bu;
                    state ^= state >> 16;
                }
            }
            var planner = new Bot(seat,level,own.style,state);
            // Rotate which seat thinks first. The same seed maps to the
            // same order on every host; opening RNG and 3-tick gaps stay intact.
            if (UsesCombinedArms && !config.tutorial)
            {
                uint mix = unchecked((uint)config.seed ^ 0xc2b2ae35u);
                mix = unchecked((mix ^ (mix >> 16)) * 0x7feb352du);
                mix = unchecked((mix ^ (mix >> 15)) * 0x846ca68bu);
                mix ^= mix >> 16;
                int count = config.seats.Length;
                int shift = (int)(((ulong)mix * (uint)count) >> 32);
                planner.next = 4 + (seat + shift) % count * 3;
            }
            return planner;
        }

        private sealed class Bot
        {
            internal readonly int seat, level, style;
            internal FieldGroup fieldGroup;
            internal uint state;
            internal int next, budget, lastScout = -2000, lastWave = -2000, lastBuild, lastCommand, maxSilence, opening;
            internal int seen = -10000, spottedId, previous, waveCount, plan;
            internal int lastIncome, income, lastExpand, lastSale = -500, lastLookout, lastRecruit, clearAfter;
            internal int lossWindow, missing, kills, siegeUntil, rallyUntil, counterTick;
            internal int focusAfter, airUntil, sortieAfter, escortUntil, labAfter;
            internal int lineAfter;
            internal int lastOre = -10000;
            internal int depotBlockedSince = -1, nextDepot;
            internal int lastCamp = -1, lastCampTick, campSweep;
            internal float mineX, mineZ;
            internal float goalX, goalZ;
            internal string strategy = "拓荒";
            internal readonly List<int> troops = new List<int>();
            internal readonly List<int> direct = new List<int>();
            internal readonly List<int> exits = new List<int>();
            internal readonly List<EntityState> bases = new List<EntityState>();
            internal readonly List<EntityState> plants = new List<EntityState>();
            internal readonly int[] owned = new int[Catalog.KindCount], complete = new int[Catalog.KindCount];

            internal Bot(int seat, int level, int style, uint seed)
            {
                this.seat = seat; this.level = level; this.style = style;
                state = seed;
                next = 4 + seat * 3;
                opening = style == 0 ? 1 + Pick(3) : style;
            }
            internal int Pick(int bound)
            {
                state = unchecked(state * 1664525u + 1013904223u);
                return (int)((state >> 8) % (uint)bound);
            }
        }

        public int MaxSilence(int seat)
        {
            var b = bots[seat];
            return b == null ? 0 : Math.Max(b.maxSilence, Tick - b.lastCommand);
        }

        public string Strategy(int seat) => bots[seat]?.strategy ?? "人工指挥";

        private bool Act(Bot b, Cmd c, string reason)
        {
            if (b.budget <= 0) return false;
            c.tick = Tick;
            string text = SubmitCore(b.seat, c, true);
            if (text.Length > 0) return false;
            b.budget--;
            b.maxSilence = Math.Max(b.maxSilence, Tick - b.lastCommand);
            b.lastCommand = Tick;
            DecisionLog?.Invoke("[" + Tick + "] " + b.seat + " · " + b.strategy + " · " + reason + " → " + c.op + " " + c.kind);
            return true;
        }

        private void Think(Bot bot)
        {
            int s = bot.seat;
            bool simple = bot.level == 1;
            bool advanced = bot.level == 3;
            bool training = simple && config.tutorial;
            // Only the training opponent deliberately leaves the learner
            // room for reading and experimenting. It still uses legal commands,
            // pays for units and responds to visible intrusions at home.
            int prepareUntil = training ? 300 * Hz :
                simple ? (bot.opening == 1 ? 165 : bot.opening == 2 ? 95 : 125) * Hz : 0;
            bool preparing = Tick < prepareUntil;
            bot.next = Tick + (simple ? 54 : bot.level == 2 ? 24 : 15) + bot.Pick(5);
            bot.budget = bot.level + 1;
            if (bot.level == 1 && bot.Pick(10) == 0) return;
            Snapshot v = Current(s);
            if (UsesCombinedArms && !config.tutorial)
                bot.fieldGroup ??= new FieldGroup();
            var group = bot.fieldGroup;
            group?.Begin();
            var p = v.players[s];
            var owned = bot.owned;
            var complete = bot.complete;
            Array.Clear(owned, 0, owned.Length);
            Array.Clear(complete, 0, complete.Length);
            bot.troops.Clear();
            bot.direct.Clear();
            bot.bases.Clear();
            bot.plants.Clear();
            int hostiles = 0, near = 0, air = 0, heavy = 0, light = 0, idle = 0, damagedUnits = 0, fighters = 0;
            int antiArmor = 0;
            EntityState core = default, scout = default, lab = default, danger = default, ally = default, damaged = default;
            EntityState objective = default, deposit = default, miner = default, backupScout = default;
            EntityState waitingTruck = default, spy = default, drone = default, entry = default, strikeSite = default;
            bool prospecting = false;
            int objectiveScore = int.MinValue;
            int hx = homeX[s], hz = homeZ[s];
            if (p.gathered != bot.income)
            {
                bot.lastIncome = Tick;
                bot.income = p.gathered;
            }
            if (Tick > bot.lossWindow + 50 * Hz)
            {
                int losses = p.losses - bot.missing, wins = p.kills - bot.kills;
                if (losses >= 4 && losses >= 2 * wins + 2)
                {
                    bot.siegeUntil = Tick + 100 * Hz;
                    bot.rallyUntil = Tick + 12 * Hz;
                    DecisionLog?.Invoke("[" + Tick + "] " + s + " · 连续受挫 · 损失 " + losses + "、突破 " + wins + "，改为远距拆除");
                }
                bot.lossWindow = Tick; bot.missing = p.losses; bot.kills = p.kills;
            }
            for (int i = 0; i < v.EntityCount; ++i)
            {
                var e = v.entities[i];
                int x = Rules.Snap(e.x), z = Rules.Snap(e.z);
                var d = Catalog.Get(e.kind);
                if (e.kind == Kind.Ore)
                {
                    // A known crater is still in the snapshot after its last load.
                    // Only trust recorded stock or a visible incoming shipment.
                    if (UsesManeuvers && e.hp <= 0 && (e.blocked || e.train <= 0)) continue;
                    if ((e.hp > 0 || UsesAirOps) && (deposit.id == 0 || e.hp > 0 && deposit.hp == 0 ||
                        (e.hp > 0) == (deposit.hp > 0) && Dist(x - hx,z - hz)<Dist((int)deposit.x-hx,(int)deposit.z-hz))) deposit=e;
                    continue;
                }
                if (group != null && e.kind!=Kind.Spy && e.kind!=Kind.Drone) ObserveField(group,v,s,e,d);
                if (e.owner < 0 || e.kind == Kind.House && e.owner == s) continue;
                if (e.owner == s)
                {
                    owned[(int)e.kind]++;
                    if (e.progress != 1000) continue;
                    complete[(int)e.kind]++;
                    if (d.building)
                    {
                        bot.bases.Add(e);
                        if (e.kind == Kind.Core) core = e;
                        if (e.kind == Kind.Lab) lab = e;
                        if (e.kind == Kind.Core || e.kind == Kind.Yard || e.kind == Kind.Barracks ||
                            e.kind == Kind.Workshop || e.kind == Kind.Hangar)
                            bot.plants.Add(e);
                        if (e.hp < e.maxHp * 3 / 4 && !e.repairing) damaged = e;
                        if (e.queue != null) for (int j = 0; j < e.queue.Length; j++) owned[(int)e.queue[j]]++;
                        continue;
                    }
                    if (e.kind==Kind.Spy) { if (e.idle) spy=e; continue; }
                    if (e.kind==Kind.Drone) { if (e.idle) drone=e; continue; }
                    if (group != null && group.Reserved(e,Tick)) continue;
                    if (e.kind == Kind.Harvester)
                    {
                        if (e.idle) miner = e;
                        else if (UsesManeuvers)
                        {
                            if (e.order == Op.Move) prospecting = true;
                            if (e.order == Op.Harvest && e.cargo == 0 && waitingTruck.id == 0) waitingTruck = e;
                        }
                        continue;
                    }
                    if (e.kind == Kind.Scout && scout.id == 0) { scout = e; continue; }
                    bot.troops.Add(e.id);
                    bool armed = d.damage > 0 && !FieldDamage.Disabled(e) && e.module != Kind.Medic &&
                        e.module != Kind.Engineer && e.module != Kind.Missile && e.kind != Kind.Missile;
                    if (armed && e.kind != Kind.Wisp) fighters++;
                    if (e.hp * 2 < e.maxHp || FieldDamage.Disabled(e)) damagedUnits++;
                    if (armed && e.idle) backupScout = e;
                    if (e.idle) idle++;
                }
                else if (v.players[e.owner].team == p.team)
                {
                    if (e.kind == Kind.Core && Tick - e.lastHit < 120 && bot.level > 1) ally = e;
                }
                else
                {
                    if (!d.building)
                    {
                        hostiles++;
                        if (e.kind == Kind.Lancer) antiArmor++;
                        if (d.air) air++;
                        else if (e.kind == Kind.Bastion || e.kind == Kind.Rook) heavy++;
                        else light++;
                    }
                    if (Dist(x - hx, z - hz) < 17 * 17 && d.damage > 0 && !FieldDamage.Disabled(e)
                        && (!UsesFieldDamage || e.module != Kind.Engineer && e.module != Kind.Medic))
                    {
                        near++;
                        danger = e;
                    }
                    if (UsesOperations && !d.air)
                    {
                        if (Operations.Entry(e.kind) && e.progress==1000 &&
                            !(e.kind==Kind.Turbine && p.sabotageUntil>Tick) && !(e.kind==Kind.Relay && p.scanUntil>Tick) &&
                            (entry.id==0 || e.kind==Kind.Turbine || e.kind==Kind.Depot && entry.kind==Kind.Relay)) entry=e;
                        if (strikeSite.id==0 || e.kind==Kind.Turbine ||
                            strikeSite.kind!=Kind.Turbine && (e.kind==Kind.Spire || e.kind==Kind.Bastion)) strikeSite=e;
                    }
                    int score = e.kind == Kind.Core ? 12000 : e.kind == Kind.House ? 1000 :
                        d.building ? 7000 : e.kind == Kind.Harvester ? 3000 : 20;
                    if (score > objectiveScore) { objectiveScore = score; objective = e; }
                }
            }
            // Only choose targets from this seat's filtered frame. A lost
            // contact cancels the sortie in ApproachObjective, same as for humans.
            if (drone.id>0 && strikeSite.id>0)
                Act(bot,new Cmd { op=Op.Attack, ids=new[]{drone.id}, target=strikeSite.id },"无人机突击可见目标");
            if (spy.id>0 && entry.id>0 && bot.budget>1)
                Act(bot,new Cmd { op=Op.Infiltrate, ids=new[]{spy.id}, target=entry.id },"间谍潜入已侦察的设施");
            if (deposit.id > 0)
            {
                bot.lastOre = Tick;
                bot.mineX = deposit.x;
                bot.mineZ = deposit.z;
            }
            if (rules141 && config.victory == 1 && objectiveScore >= 7000)
            {
                bot.lastCamp = Rules.Snap(objective.z) * width + Rules.Snap(objective.x);
                bot.lastCampTick = Tick;
            }
            if (objective.id > 0 && objectiveScore >= 3000 && (objectiveScore >= bot.previous || Tick - bot.seen > 800))
            {
                bot.goalX = objective.x; bot.goalZ = objective.z;
                bot.spottedId = objective.id;
                bot.seen = Tick;
                bot.previous = objectiveScore;
            }
            else if (bot.spottedId > 0 &&
                v.fog[Rules.Snap(bot.goalZ) * width + Rules.Snap(bot.goalX)] == 2 && v.Find(bot.spottedId).id == 0)
            {
                bot.spottedId = 0; bot.seen = -10000; bot.previous = 0;
            }
            if (air > 0) bot.airUntil = Tick + (advanced ? 30 : 0) * Hz;
            if (hostiles != 0)
            {
                bot.plan = air > 0 || Tick < bot.airUntil ? 1 : heavy >= 2 ? 2 : light >= 5 ? 3 : 0;
                bot.counterTick = Tick;
            }
            else if (Tick - bot.counterTick > 60 * Hz) bot.plan = 0;
            string last = bot.strategy;
            int force = bot.troops.Count;
            if (advanced && near == 1 && danger.kind == Kind.Scout && Tick - core.lastHit > 5 * Hz &&
                Tick - bot.lastWave < 22 * Hz && fighters >= 4)
                near = 0;
            bool depleted = Tick - bot.lastIncome > 22 * Hz;
            bool siege = Tick < bot.siegeUntil && bot.level > 1;
            bool needMiner = owned[(int)Kind.Harvester] == 0 && core.id != 0;
            bool needIntel = deposit.id == 0 && depleted;
            // An empty army may still fund infantry by selling an idle yard.
            // Use only own information. Preserve a known ore recovery and the
            // last building, and never infer the enemy's cash or force count.
            bool escort = rules141 && config.victory == 1 && !training && needIntel && needMiner &&
                Tick - bot.lastIncome >= 60 * Hz && (complete[(int)Kind.Mender] > 0 || UsesNations && p.units == 0) &&
                complete[(int)Kind.Barracks] > 0 && p.units == complete[(int)Kind.Mender] &&
                owned[(int)Kind.Guard] == 0 && owned[(int)Kind.Scout] == 0;
            bot.strategy = near > 0 ? "回防" :
                hostiles > force * 2 + 2 || force >= 4 && damagedUnits * 3 >= force * 2 && hostiles >= force ? "撤回" :
                bot.plan == 1 ? "防空" : bot.plan == 2 ? "破重" : bot.plan == 3 ? "分散" :
                ally.id > 0 ? "援助" : needMiner || needIntel ? "恢复采集" : siege ? "拆除工事" :
                Tick - bot.seen < 1200 ? "推进" : "探索";
            if (last != bot.strategy)
                DecisionLog?.Invoke("[" + Tick + "] " + s + " · " + last + " → " + bot.strategy + " · 可见敌军 " + hostiles +
                    "，空中 " + air + "，重型 " + heavy + "，基地威胁 " + near + "，己方 " + force + "，侦察步 " + bot.seen);
            bool emergency = near > 0 || bot.strategy == "撤回" || ally.id > 0;
            if (force > 0 && emergency && (last != bot.strategy || Tick - bot.lastWave >= 120))
            {
                bool flee = bot.strategy == "撤回";
                if (flee) bot.rallyUntil = Tick + 15 * Hz;
                var point = near > 0 ? danger : ally;
                if (Act(bot, new Cmd { op = flee ? Op.Retreat : Op.AttackMove, ids = bot.troops.ToArray(),
                    x = point.x, z = point.z }, flee ? "局部兵力差距过大" : near > 0 ? "基地遇袭" : "盟友核心求援")) bot.lastWave = Tick;
            }
            if (Tick >= bot.clearAfter && p.units < Catalog.UnitLimit)
                ClearExits(bot, v, hx, hz);
            // A full truck with no refinery cannot accept another delivery.
            // Wait for a legal replacement instead of repeating Harvest.
            bool receiver = complete[(int)Kind.Depot] > 0 || !UsesRefinerySlots && (group == null || core.id != 0);
            bool restoreDepot = UsesManeuvers && !receiver && complete[(int)Kind.Harvester] > 0 &&
                owned[(int)Kind.Depot] == 0 && bot.bases.Count > 0;
            int refineryCost = Price(Kind.Depot);
            if (!restoreDepot) bot.depotBlockedSince = -1;
            else if (bot.depotBlockedSince < 0) bot.depotBlockedSince = Tick;
            // Four 8 s attempts at normal spacing before releasing the cash.
            // On a tiny surviving bridgehead the only useful purchase can be infantry.
            bool noDepotLot = restoreDepot && Tick - bot.depotBlockedSince >= 30 * Hz;
            if (!receiver && (miner.id > 0 || restoreDepot) && owned[(int)Kind.Depot] == 0 &&
                p.credits >= refineryCost && !emergency &&
                bot.budget > 0 && bot.bases.Count > 0 && Tick >= bot.nextDepot)
            {
                bot.nextDepot = Tick + 8 * Hz;
                var site = bot.bases[(Tick / (8 * Hz)) % bot.bases.Count];
                if (Place(bot,v,Kind.Depot,Rules.Snap(site.x),Rules.Snap(site.z)) ||
                    restoreDepot && Tick - bot.depotBlockedSince >= 8 * Hz && RebuildDepot(bot,v,site))
                {
                    bot.lastBuild = Tick;
                    return;
                }
            }
            // A full truck is busy even when its delivery point is gone.
            // Reserve only affordable rebuilding funds during the retry
            // interval. Leave the player's actual balance unchanged.
            bool depotReserved = restoreDepot && !noDepotLot && !emergency && p.credits >= refineryCost;
            if (depotReserved) p.credits -= refineryCost;
            if (receiver && miner.id > 0 && deposit.id > 0)
            {
                if (v.fog[Rules.Snap(deposit.z) * width + Rules.Snap(deposit.x)] == 2)
                    Act(bot, new Cmd { op = Op.Harvest, ids = new[] { miner.id }, target = deposit.id }, "闲置采矿车重新部署");
                else
                    Act(bot, new Cmd { op = Op.Move, ids = new[] { miner.id }, x = deposit.x, z = deposit.z }, "复查记录中的矿区");
            }
            int costMiner = Price(Kind.Harvester);
            if (needMiner && p.credits >= costMiner && (deposit.id > 0 || !needIntel || p.units == 0))
            {
                if (Act(bot, new Cmd { op = Op.Train, ids = new[] { core.id }, kind = Kind.Harvester }, "运输线中断，优先恢复采集")) return;
            }
            bool fundDepot = UsesRefinerySlots && restoreDepot && p.credits < refineryCost;
            if (!depotReserved && depleted && near == 0 && Tick - bot.lastSale >= 60 &&
                (fundDepot || p.credits < costMiner && (needMiner || needIntel && p.credits < 65)))
            {
                var lot = Liquidate(bot, p, escort);
                if (lot.id != 0 && Act(bot, new Cmd { op = Op.Sell, ids = new[] { lot.id } }, "现金耗尽，出售次要设施恢复周转"))
                {
                    bot.lastSale = Tick;
                    if (escort && lot.kind == Kind.Yard) bot.escortUntil = Tick + 40 * Hz;
                    return;
                }
            }
            // Retain the proceeds for one or two infantry before exploring.
            bool regroup = rules141 && Tick < bot.escortUntil && !emergency && needIntel && needMiner;
            if (regroup && owned[(int)Kind.Guard] < 2 && p.credits >= Price(Kind.Guard))
            {
                if (simple && Tick - bot.lastRecruit < 8 * Hz) return;
                foreach (var site in bot.plants)
                    if (site.kind == Kind.Barracks && !site.blocked && Act(bot, new Cmd {
                        op = Op.Train, kind = Kind.Guard, ids = new[] { site.id } }, p.units == 0 ? "恢复地面编队" : "为维修车补充护卫"))
                    {
                        bot.lastRecruit = Tick;
                        return;
                    }
            }
            if (needIntel && !regroup && Tick - bot.lastLookout > 160)
            {
                var runner = scout.id != 0 ? scout : backupScout.id != 0 ? backupScout : miner;
                // A truck on automatic assignment is never marked idle. When
                // there is no other scout and no known seam, release just one
                // empty vehicle. Leave the rest on automatic redeployment.
                bool fallback = UsesManeuvers && runner.id == 0 && !prospecting && !emergency &&
                    receiver && waitingTruck.id > 0;
                if (fallback) runner = waitingTruck;
                if (runner.id > 0 && (runner.idle || fallback))
                {
                    int k = FindProspect(bot, v, hx, hz);
                    if (Act(bot, new Cmd { op = Op.Move, ids = new[] { runner.id }, x = k % width, z = k / width }, "矿脉见底，扫描未探索陆地"))
                    {
                        bot.lastLookout = Tick;
                        bot.lastScout = Tick;
                    }
                }
            }
            if (damaged.id > 0 && p.credits > (needMiner ? 190 : 50))
                Act(bot, new Cmd { op = Op.Repair, ids = new[] { damaged.id } }, "设施受损");
            if (advanced && hostiles > 0 && fighters >= 2 && Tick >= bot.focusAfter &&
                bot.strategy != "撤回" && (near > 0 || objective.kind != Kind.Core))
                Coordinate(bot,v);
            if (bot.budget <= 0) return;

            if (group != null)
            {
                DirectFieldGroup(bot,v,fighters,emergency,needMiner || needIntel || depleted,siege);
                if (bot.budget <= 0) return;
                force = bot.troops.Count;
            }

            int building(Kind k) => owned[(int)k];
            bool built(Kind k) => complete[(int)k] > 0;
            // A team can issue several purchases per thought. The filtered
            // snapshot is a copy, so recheck our own balance after each one.
            void Recount()
            {
                if (UsesLogistics) p.credits = Math.Max(0,players[s].credits-(depotReserved ? refineryCost : 0));
            }
            Recount();
            int researchBudget = UsesLogistics ? Catalog.ResearchCost : advanced ? 460 : 600;
            bool stable = UsesLogistics && !simple && !config.tutorial && !emergency &&
                !depleted && !needMiner && !needIntel && receiver && p.Powered && built(Kind.Yard);
            // Keep a screen of medium armour before committing to a tech
            // route. Do not divert emergency purchases or counter units.
            bool screen = stable && fighters>=4 && antiArmor<2 && bot.plan!=1 && bot.plan!=2 &&
                Tick>=group.nextArmor && building(Kind.Lancer)>0 &&
                building(Kind.Runner)+building(Kind.Bastion)==0 && building(Kind.Lab)==0;
            if (screen)
            {
                screen=false;
                foreach(var factory in bot.plants)
                    if(factory.kind==Kind.Yard && !factory.blocked && !(factory.queue?.Length>1))
                    {screen=true;break;}
            }
            bool develop = stable && !screen && p.tech==0 && Tick >= bot.labAfter &&
                fighters >= (building(Kind.Lab)>0 ? 4 : 6);
            if (!develop && deposit.id != 0 && p.credits >= (UsesLogistics ? Price(Kind.Beacon) : 240) && Tick - bot.lastExpand > 260 && !emergency &&
                bot.level > 1 && Dist((int)deposit.x - hx,(int)deposit.z - hz) > 15 * 15)
            {
                if (Expand(bot,v,deposit)) { bot.lastExpand = Tick; Recount(); }
            }
            // Fund one sortie at a time, only with a protected economy and
            // an existing ground screen. No faction-specific discounts.
            int planes = building(Kind.Glider) + building(Kind.Wisp) + building(Kind.Tempest);
            int ground = fighters - building(Kind.Glider) - building(Kind.Tempest) - (UsesAirOps ? building(Kind.Rotor) + building(Kind.Jetpack) : 0);
            bool aviation = rules141 && (UsesLogistics || config.victory == 1) && !simple && !config.tutorial &&
                p.tech == 2 && built(Kind.Lab) && built(Kind.Yard) && ground >= (UsesLogistics ? 4 : 5) &&
                complete[(int)Kind.Harvester] >= 2 && !depleted && !emergency &&
                (!siege || UsesLogistics && ground>=6) && Tick >= bot.sortieAfter && p.Powered;
            bool fundHangar = aviation && building(Kind.Hangar) == 0;
            // A prosperous army may stage one specialist before scouts make
            // contact. Only a currently visible target can trigger an order.
            bool reserveOperative = UsesOperations && !simple && !config.tutorial && !emergency && !depleted &&
                !needMiner && !preparing && p.Powered && fighters>=6 && p.credits>=850 &&
                complete[(int)Kind.Harvester]>=2;
            bool droneBase=UsesOperations && p.faction==Nations.Ukraine && !simple && !emergency &&
                !depleted && !preparing && p.Powered && ground>=4 && (UsesLogistics || p.credits>=700) &&
                complete[(int)Kind.Harvester]>=2 && built(Kind.Yard) && building(Kind.Hangar)==0 &&
                (!siege || UsesLogistics && strikeSite.id>0) && Tick>=bot.sortieAfter;
            if (droneBase) fundHangar=true;
            bool wantDrone=UsesOperations && p.faction==Nations.Ukraine && !simple &&
                !emergency && !needMiner && !preparing && p.Powered && (UsesLogistics || p.credits>=300) &&
                building(Kind.Drone)<(strikeSite.id>0 ? 2 : ground>=4 ? 1 : 0);
            int reserveAir = fundHangar ? Price(Kind.Hangar) + Price(Kind.Guard) : 0;
            if(UsesLogistics && wantDrone && built(Kind.Hangar) && !depleted)reserveAir=Price(Kind.Drone);
            int margin = fundHangar ? -Catalog.Get(Kind.Hangar,p.faction,UsesBarracks,UsesNations).power : 15;
            Kind build = Kind.None;
            if (p.power - p.used < margin && building(Kind.Turbine) == complete[(int)Kind.Turbine]) build = Kind.Turbine;
            else if (UsesBarracks && building(Kind.Turbine) == 0) build = Kind.Turbine;
            else if (UsesBarracks && building(Kind.Barracks) == 0)
                build = built(Kind.Turbine) ? Kind.Barracks : Kind.None;
            else if (building(Kind.Yard) == 0)
                build = !UsesBarracks || built(Kind.Barracks) ? Kind.Yard : Kind.None;
            else if (building(Kind.Turbine) == 0) build = Kind.Turbine;
            else if (UsesAirOps && built(Kind.Turbine) && !AirOps.InfantryAA(p.faction) &&
                (air>0 || bot.plan==1 && fighters>=4) && building(Kind.Flak)<(air>2?2:1)) build = Kind.Flak;
            else if (near > 0 && building(Kind.Spire) < 2 && built(Kind.Turbine)) build = Kind.Spire;
            // The drone factory is unlocked by the first yard, independently
            // of the research route. Use that window before a second yard.
            else if (UsesLogistics && droneBase && p.credits>=reserveAir && p.power-p.used>=margin)
                build=Kind.Hangar;
            else if (screen) build = Kind.None;
            else if (develop) build = building(Kind.Lab)==0 ? Kind.Lab : Kind.None;
            else if (advanced && built(Kind.Yard) && building(Kind.Workshop) == 0 && bot.plan == 1) build = Kind.Workshop;
            else if (fundHangar)
                build = p.credits >= reserveAir && p.power - p.used >= margin ? Kind.Hangar : Kind.None;
            else if (reserveOperative && built(Kind.Yard) && building(Kind.Relay)==0 &&
                (bot.plan==3 || advanced && bot.plan!=1)) build=Kind.Relay;
            else if (advanced && built(Kind.Yard) && building(Kind.Yard) == 1 && building(Kind.Harvester) >= 3 &&
                p.credits >= 420 && fighters >= 4 && !siege) build = Kind.Yard;
            else if (advanced && fighters < 7 && !siege && p.credits < 800) build = Kind.None;
            else if (built(Kind.Yard) && building(Kind.Workshop) == 0 && (bot.plan == 1 || bot.opening == 3 || siege || p.credits > 650)) build = Kind.Workshop;
            else if (built(Kind.Yard) && building(Kind.Lab) == 0 && (p.credits > 500 || force >= 6)) build = Kind.Lab;
            else if (built(Kind.Yard) && building(Kind.Hangar) == 0 && p.credits > 640 && bot.plan != 1) build = Kind.Hangar;
            else if (built(Kind.Turbine) && building(Kind.Spire) < (bot.opening == 1 ? 2 : 1) && p.credits > 520) build = Kind.Spire;
            else if (building(Kind.Relay) == 0 && p.credits > 800) build = Kind.Relay;
            else if (building(Kind.Yard) == 1 && (!UsesLogistics || built(Kind.Yard)) && p.credits > 850) build = Kind.Yard;
            if (preparing && build != Kind.Yard && build != Kind.Turbine && build != Kind.Barracks) build = Kind.None;
            if (build != Kind.None && Tick - bot.lastBuild >= 20 && p.credits >= Price(build) && !(depleted && needMiner))
            {
                if (Place(bot, v, build, hx, hz)) { bot.lastBuild = Tick; Recount(); }
                else if (develop && build == Kind.Lab)
                {
                    bot.labAfter=Tick+20*Hz;
                    develop=false;
                }
                else if (fundHangar && build == Kind.Hangar)
                {
                    // Do not pin the treasury if every site is blocked.
                    bot.sortieAfter = Tick + 20 * Hz;
                    reserveAir = 0;
                }
            }
            if (lab.id != 0 && p.tech == 0 && p.credits >= researchBudget &&
                (!UsesLogistics || !emergency && !needMiner && !needIntel && p.Powered) &&
                Act(bot, new Cmd { op = Op.Research, ids = new[] { lab.id },
                    index = UsesNations && !config.tutorial
                        ? (bot.plan == 1 || siege || bot.opening == 1 || bot.opening == 3 && !built(Kind.Hangar) && bot.plan != 2 ? 1 : 2)
                        : (bot.plan == 1 || bot.opening == 1 || p.faction == 0 || advanced && !built(Kind.Hangar) ? 1 : 2) },
                    "科技路线与侦察结果匹配"))
            {
                Recount();
                develop=false;
            }

            if (stations != null && !emergency && bot.budget > 0 && Tick >= bot.lineAfter) DirectLine(bot, v);
            if (stations == null && scout.id > 0 && !needIntel && (!preparing || Tick > prepareUntil - 20 * Hz) &&
                Tick - bot.lastScout > 180 && (scout.idle || Tick - bot.lastScout > 700))
            {
                int dest = Exploration(bot, v);
                if (Act(bot, new Cmd { op = Op.Move, ids = new[] { scout.id }, x = dest % width, z = dest / width }, Map.id == Frontier.Id ? "探查未覆盖区域" : "探查未覆盖海岸"))
                    bot.lastScout = Tick;
            }
            int wave = (bot.opening == 2 ? 6 : bot.opening == 1 ? 10 : 8) + (siege ? 3 : 0);
            if (advanced && !siege && Tick - bot.seen < 900 && fighters >= 6 && hostiles <= fighters / 2)
                wave = 6;
            bool finalPush = depleted && p.credits < 85 && fighters > 0 && Tick - bot.lastWave > 400;
            bool commit = force >= wave && (idle >= 3 || Tick - bot.lastWave > 520) ||
                          !siege && force >= (advanced ? 7 : 4) && p.credits < 80 && Tick - bot.lastWave > 550 || finalPush;
            bool searchCamp = rules141 && config.victory == 1 && finalPush && Tick - bot.seen >= 1600 &&
                bot.lastCamp >= 0 && Tick - bot.lastCampTick < 300 * Hz;
            // Do not redirect a marching group every 20 seconds.
            if (searchCamp && idle == 0 && Tick - bot.lastWave < 60 * Hz) commit = false;
            // In elimination games a surviving outbuilding can be in plain sight
            // while cash is too high for a last stand yet too low to replace losses.
            bool sweep = rules141 && config.victory == 1 && !training && needIntel &&
                hostiles == 0 && objectiveScore == 7000 && objective.id == bot.spottedId &&
                fighters >= 2 && idle >= 2 && Tick - bot.lastWave > 400 && !commit;
            if (stations == null && !preparing && !emergency && force > 0 && Tick > bot.rallyUntil && Tick - bot.lastWave >= 140 && (commit || sweep))
            {
                int dest = Exploration(bot, v);
                bool intel = Tick - bot.seen < 1600;
                if (group != null && Map.id == Frontier.Id && config.victory == 1 &&
                    !intel && !searchCamp && Tick >= 300 * Hz)
                    dest = SearchDistrict(bot,v,dest);
                if (searchCamp)
                {
                    // Check the public starting harbour nearest the last seen
                    // structure. No live enemy positions are queried.
                    int best = int.MaxValue, x = bot.lastCamp % width, z = bot.lastCamp / width;
                    for (int i = 0; i < Map.capacity; ++i)
                    {
                        int d = Dist(Map.spawnX[i] - bot.lastCamp % width, Map.spawnZ[i] - bot.lastCamp / width);
                        if (d < best) { best = d; x = Map.spawnX[i]; z = Map.spawnZ[i]; }
                    }
                    int corner = bot.campSweep++ & 3;
                    int px = Clamp(x + ((corner & 1) == 0 ? -7 : 7), 2, width - 3);
                    int pz = Clamp(z + ((corner & 2) == 0 ? -7 : 7), 2, Map.height - 3);
                    if (Demolition.Walkable(Map,v,px,pz)) dest = pz * width + px;
                }
                if (Act(bot, new Cmd { op = Op.AttackMove, ids = bot.troops.ToArray(), x = intel ? bot.goalX : dest % width,
                    z = intel ? bot.goalZ : dest / width }, sweep ? "清除已侦察工事" : intel ? "推进至侦察记忆点" :
                    Map.id == Frontier.Id ? "编队搜索阵地" : "编队探索海岸"))
                {
                    bot.lastWave = Tick;
                    bot.waveCount++;
                }
            }
            if (near == 0 && objective.kind == Kind.Core && force >= 3 && bot.level > 1 && Tick - bot.lastWave > 60)
            {
                for (int i = 0; i < bot.troops.Count; ++i)
                {
                    var e = v.Find(bot.troops[i]);
                    if (FieldDamage.Disabled(e) || !CombinedArms.CanHit(e.kind,e.module,Kind.Core) || e.order == Op.Attack) continue;
                    if (Dist((int)(objective.x - e.x), (int)(objective.z - e.z)) <= 9 * 9)
                        bot.direct.Add(e.id);
                }
                if (bot.direct.Count >= 2)
                    Act(bot, new Cmd { op = Op.Attack, ids = bot.direct.ToArray(), target = objective.id }, "可见核心进入推进范围");
            }
            if (aviation && built(Kind.Hangar) && planes < Math.Min(3, 1 + ground / 6) && bot.budget > 0)
            {
                foreach (var field in bot.plants)
                {
                    if (field.kind != Kind.Hangar || field.blocked || field.queue?.Length > 0) continue;
                    bool strike = bot.plan == 2 || bot.plan == 3 || building(Kind.Glider) > 0 ||
                        bot.previous >= 7000 && Tick - bot.seen < 60 * Hz;
                    Kind plane = bot.plan == 1 && building(Kind.Wisp) == 0 ? Kind.Wisp :
                        strike && building(Kind.Tempest) == 0 ? Kind.Tempest : Kind.Glider;
                    if (wantDrone) plane=Kind.Drone;
                    if(UsesAirOps)
                    {
                        int free=AirOps.Bays-AirOps.Assigned(v,field.id);
                        if(free<AirOps.Slots(plane))plane=free>0?Kind.Glider:Kind.Rotor;
                        if(plane==Kind.Rotor && building(Kind.Rotor)>=Math.Max(1,ground/5))continue;
                    }
                    reserveAir = Price(plane) + Price(Kind.Guard);
                    if (p.credits >= reserveAir && Act(bot, new Cmd { op = Op.Train, ids = new[] { field.id }, kind = plane },
                        plane == Kind.Wisp ? "应对已侦察的空中威胁" : plane == Kind.Tempest ? "支援地面攻坚" : "空中机动支援"))
                    {
                        bot.sortieAfter = Tick + 12 * Hz;
                        Recount();
                    }
                    break;
                }
            }
            // Give the armor route a chance to field one front-line tank
            // before routine purchases consume the budget. Only visible
            // opponents are counted above. No reservation during a crisis,
            // against a counter, or when no yard can accept a normal order.
            int armorBudget = 0, armorYard = 0;
            bool heavyArmor = UsesNations && (UsesLogistics || config.victory == 1) && !simple && !config.tutorial &&
                p.tech == 1 && built(Kind.Lab) && building(Kind.Bastion) == 0 &&
                ground >= 5 && complete[(int)Kind.Harvester] >= 2 && !depleted &&
                !emergency && !siege && p.power >= p.used && bot.plan == 0 && antiArmor < 2;
            Kind armorChoice = screen ? Kind.Runner : Kind.Bastion;
            if (screen || heavyArmor)
            {
                foreach (var factory in bot.plants)
                {
                    if (factory.kind != Kind.Yard || factory.blocked || factory.queue?.Length > 1) continue;
                    armorBudget = Price(armorChoice);
                    armorYard = factory.id;
                    break;
                }
            }
            for (int i = 0; i < bot.plants.Count && bot.budget > 0; ++i)
            {
                var plant = bot.plants[i];
                if (plant.blocked) continue;
                if (plant.queue != null && plant.queue.Length >= (bot.level == 1 ? 1 : 2)) continue;
                Kind choice = Kind.None;
                switch (plant.kind)
                {
                    case Kind.Core:
                        if (building(Kind.Harvester) < (bot.opening == 1 || advanced ? 4 : 3) && deposit.id > 0) choice = Kind.Harvester;
                        else if (!UsesBarracks && building(Kind.Scout) == 0 && (needIntel || bot.spottedId == 0)) choice = Kind.Scout;
                        break;
                    case Kind.Barracks:
                        if (building(Kind.Scout) == 0 && (needIntel || bot.spottedId == 0)) choice = Kind.Scout;
                        else if (emergency || building(Kind.Guard) < 4 ||
                            !simple && building(Kind.Guard) < 5 + fighters / 4 &&
                            (!built(Kind.Yard) || p.credits >= 225 || fighters < 4)) choice = Kind.Guard;
                        break;
                    case Kind.Yard:
                        if (plant.id == armorYard) { choice = armorChoice; break; }
                        if (siege && built(Kind.Workshop) && built(Kind.Lab) && building(Kind.Rook) == 0 && p.credits < 300) continue;
                        if (advanced && bot.plan == 1 && built(Kind.Workshop) && building(Kind.Weaver) < 2 && p.credits < 220) continue;
                        if (UsesBarracks && bot.plan != 2 && fighters >= 5 && building(Kind.Mender) * 7 < fighters)
                            choice = Kind.Mender;
                        else if (bot.plan == 2) choice = Kind.Lancer;
                        else if (bot.plan == 3 && built(Kind.Lab) && bot.Pick(3) == 0) choice = Kind.Surge;
                        else if (p.tech == 1 && built(Kind.Lab) && p.credits > 260 && bot.Pick(4) == 0) choice = Kind.Bastion;
                        else if (UsesBarracks) choice = Kind.Lancer;
                        else if (advanced && fighters < 8) choice = Kind.Guard;
                        else if (building(Kind.Mender) * 6 < force && force >= 6) choice = Kind.Mender;
                        else choice = bot.Pick(3) == 0 ? Kind.Lancer : Kind.Guard;
                        break;
                    case Kind.Workshop:
                        if (siege && built(Kind.Lab) && building(Kind.Rook) < 2) choice = Kind.Rook;
                        else if (bot.plan == 1 || building(Kind.Weaver) * 8 < force) choice = Kind.Weaver;
                        else if (built(Kind.Lab) && force > 6 && p.credits > 280) choice = Kind.Rook;
                        break;
                    case Kind.Hangar:
                        if (aviation || rules141 && Tick < bot.sortieAfter) continue;
                        // A full runway and a complete rotor patrol do not
                        // prevent the hangar from assembling a one-way drone.
                        if (wantDrone) { choice=Kind.Drone; break; }
                        if (p.credits > 240) choice = bot.plan == 1 ? Kind.Wisp : p.tech == 2 && built(Kind.Lab) ? Kind.Tempest : Kind.Glider;
                        if(UsesAirOps && choice!=Kind.None)
                        {
                            int free=AirOps.Bays-AirOps.Assigned(v,plant.id);
                            if(free<AirOps.Slots(choice))choice=free>0?Kind.Glider:Kind.Rotor;
                            if(choice==Kind.Rotor && building(Kind.Rotor)>=Math.Max(1,ground/5))continue;
                        }
                        break;
                }
                if (group != null && (plant.kind == Kind.Barracks || plant.kind == Kind.Yard))
                    choice = FieldPurchase(bot,p,plant.kind,choice,ground,antiArmor,
                        emergency,needMiner || needIntel || depleted,siege,preparing);
                if (UsesOperations && !simple && !emergency && !needMiner && p.Powered && !preparing && p.credits>360)
                {
                    if (plant.kind==Kind.Barracks && fighters>=4 && built(Kind.Relay) && building(Kind.Spy)==0 &&
                        (entry.id>0 || reserveOperative && (advanced || bot.plan==3)))
                        choice=Kind.Spy;
                    else if (plant.kind==Kind.Barracks && fighters>=3 && light>=2 && building(Kind.Sniper)<2 && built(Kind.Turbine))
                        choice=Kind.Sniper;
                }
                // Reserve funds for the next missing production step. Emergency
                // defence and replacement miners always take priority.
                if (UsesBarracks && !emergency && !needMiner && !needIntel && !noDepotLot && choice != Kind.None)
                {
                    int reserve=0;
                    if(building(Kind.Barracks)==0) reserve=Price(Kind.Barracks);
                    else if(building(Kind.Yard)==0) reserve=Price(Kind.Yard);
                    else if(UsesLogistics ? develop : !simple && fighters>=6)
                    {
                        if(building(Kind.Lab)==0) reserve=Price(Kind.Lab);
                        else if(UsesLogistics || built(Kind.Lab) && p.tech==0) reserve=researchBudget;
                    }
                    if (choice != Kind.Harvester && !(UsesLogistics && choice==Kind.Drone)) reserve = Math.Max(reserve, reserveAir);
                    if (choice != Kind.Harvester && plant.id != armorYard) reserve = Math.Max(reserve, armorBudget);
                    if (p.credits < reserve + Price(choice)) continue;
                }
                if (simple && choice != Kind.Harvester)
                {
                    int rest = preparing ? (training ? 60 : 20) : 8;
                    int max = preparing ? (training ? 4 : 6) : 16;
                    if (force >= max || Tick - bot.lastRecruit < rest * Hz) continue;
                }
                if (needMiner && choice != Kind.Harvester && !(choice == Kind.Scout && needIntel) && near == 0) continue;
                if (choice != Kind.None && p.credits >= Price(choice))
                    if (Act(bot, new Cmd { op = Op.Train, ids = new[] { plant.id }, kind = choice }, "补充编队"))
                    {
                        Recount();
                        if (choice==Kind.Harvester) continue;
                        bot.lastRecruit = Tick;
                        if (group != null) group.Ordered(choice,Tick);
                    }
            }
        }

        // Only coordinate units that are already engaged within their own
        // reach. Scout sightings on the far side of the map cannot redirect
        // this group. One target and one small command per planning cycle.
        private void Coordinate(Bot bot, Snapshot v)
        {
            bot.focusAfter = Tick + 30;
            EntityState selected = default;
            int best = int.MinValue;
            for (int i = 0; i < bot.troops.Count; ++i)
            {
                var e = v.Find(bot.troops[i]);
                if (e.target == 0 || e.order == Op.Retreat || e.order == Op.Attack) continue;
                var target = v.Find(e.target);
                if (target.id == 0 || target.owner < 0 || v.players[target.owner].team == v.players[bot.seat].team) continue;
                var d = Catalog.Get(target.kind);
                int score = (d.damage > 0 && !FieldDamage.Disabled(target) ? 500 : 0) + (d.air && !(UsesManeuvers && AirOps.OnRunway(target.kind,target.altitude)) ? 120 : 0) - target.hp;
                if (score > best) { best = score; selected = target; }
            }
            if (selected.id == 0) return;
            bot.direct.Clear();
            for (int i = 0; i < bot.troops.Count && bot.direct.Count < 6; ++i)
            {
                var e = v.Find(bot.troops[i]);
                if (e.order == Op.Retreat || e.order == Op.Attack || FieldDamage.Disabled(e) ||
                    !CombinedArms.CanHit(e.kind,e.module,selected.kind,UsesManeuvers && AirOps.OnRunway(selected.kind,selected.altitude))) continue;
                var weapon = e.module == Kind.None ? Catalog.Get(e.kind,v.players[bot.seat].faction,UsesBarracks,UsesNations)
                    : CombinedArms.Module(e.module,v.players[bot.seat].faction);
                float dx = e.x - selected.x, dz = e.z - selected.z, reach = weapon.range + 1.5f;
                if (dx*dx + dz*dz <= reach*reach) bot.direct.Add(e.id);
            }
            if (bot.direct.Count >= 2)
                Act(bot, new Cmd { op = Op.Attack, ids = bot.direct.ToArray(), target = selected.id }, "邻近编队协同，优先压制可见的受损目标");
            bot.direct.Clear();
        }

        private void ClearExits(Bot bot, Snapshot v, int hx, int hz)
        {
            foreach (var plant in bot.plants)
            {
                if (!plant.blocked) continue;
                bot.exits.Clear();
                int radius = Catalog.Get(plant.kind).size / 2 + 1;
                for (int i = 0; i < v.EntityCount; ++i)
                {
                    var e = v.entities[i];
                    if (e.owner != bot.seat || Catalog.Get(e.kind).building || Catalog.Get(e.kind).air) continue;
                    if (e.kind == Kind.Harvester && !e.idle) continue;
                    if (bot.fieldGroup != null && bot.fieldGroup.Reserved(e,Tick)) continue;
                    if (Math.Abs(e.x - plant.x) <= radius + .5f && Math.Abs(e.z - plant.z) <= radius + .5f)
                        bot.exits.Add(e.id);
                }
                if (bot.exits.Count == 0) continue;
                if (Act(bot, new Cmd { op = Op.Move, ids = bot.exits.ToArray(),
                    x = hx + (hx < width / 2 ? 8 : -8), z = hz }, "腾出生产出口"))
                {
                    bot.clearAfter = Tick + 40;
                    return;
                }
            }
        }

        private EntityState Liquidate(Bot bot, PlayerState self, bool escort)
        {
            // The last building is the survival condition in elimination.
            // Human sale commands remain valid, including a deliberate loss.
            if (rules141 && config.victory == 1 && self.buildings <= 1) return default;
            int score = 0;
            EntityState chosen = default;
            foreach (var e in bot.bases)
            {
                if (e.queue != null && e.queue.Length != 0) continue;
                int priority;
                switch (e.kind)
                {
                    case Kind.Lab: priority = self.tech != 0 ? 90 : 68; break;
                    case Kind.Relay: priority = 85; break;
                    case Kind.Beacon: priority = 72; break;
                    case Kind.Flak: priority = bot.complete[(int)Kind.Flak]>1?67:15; break;
                    case Kind.Hangar: priority = UsesAirOps && bot.complete[(int)Kind.Wisp]+bot.complete[(int)Kind.Glider]+bot.complete[(int)Kind.Tempest]>0?0:64; break;
                    case Kind.Workshop: priority = bot.plan == 1 ? 16 : 61; break;
                    case Kind.Depot:
                        // A working truck still needs somewhere to unload
                        // after the loss of the command centre.
                        if (UsesManeuvers && (UsesRefinerySlots || bot.complete[(int)Kind.Core] == 0) &&
                            bot.complete[(int)Kind.Depot] <= 1 && bot.complete[(int)Kind.Harvester] > 0) continue;
                        priority = bot.complete[(int)Kind.Depot] > 1 ? 66 : 14; break;
                    case Kind.Barracks:
                        priority = bot.complete[(int)Kind.Barracks] > 1 ? 78 : 0;
                        break;
                    case Kind.Yard:
                        // Preserve the last factory unless the fleet is gone
                        // and the core can commission a replacement unit.
                        int refund = Price(e.kind) * e.hp / e.maxHp / 2;
                        priority = bot.complete[(int)Kind.Yard] > 1 ? 84 :
                            escort && self.credits < Price(Kind.Guard) &&
                            self.credits + refund >= Price(Kind.Guard) ? 12 :
                            self.units == 0 && bot.complete[(int)Kind.Core] > 0 &&
                            self.credits + refund >= Price(UsesBarracks ? Kind.Harvester : Kind.Scout) ? 12 : 0;
                        break;
                    case Kind.Spire: priority = bot.complete[(int)Kind.Spire] > 1 ? 70 : 18; break;
                    case Kind.Turbine: priority = self.power - self.used >= Catalog.Get(Kind.Turbine,self.faction,UsesBarracks,UsesNations).power ? 74 : 0; break;
                    default: priority = 0; break;
                }
                if (priority <= score || self.units > 0 && e.hp < e.maxHp / 4) continue;
                score = priority;
                chosen = e;
            }
            return chosen;
        }

        // Sample a deterministic, bounded set of public coast cells. There is
        // no access to the authoritative deposit or enemy lists here.
        private int FindProspect(Bot bot, Snapshot view, int hx, int hz)
        {
            int candidate = Exploration(bot, view), best = int.MinValue;
            if (Tick - bot.lastOre < 1200) { hx = (int)bot.mineX; hz = (int)bot.mineZ; }
            for (int i = 0; i < bot.level * 18; ++i)
            {
                int x = 4 + bot.Pick(width - 8), z = 4 + bot.Pick(Map.height - 8);
                if (!Demolition.Walkable(Map, view, x, z)) continue;
                int k = z * width + x;
                if (view.fog[k] > 0) continue;
                int score = -Dist(hx - x, hz - z);
                for (int j = -4; j <= 4; j += 4)
                for (int l = -4; l <= 4; l += 4)
                    if (view.fog[k + j * width + l] == 0) score += 60;
                if (score > best) { best = score; candidate = k; }
            }
            return candidate;
        }

        private bool Expand(Bot bot, Snapshot view, EntityState mine)
        {
            int best = int.MaxValue;
            EntityState anchor = default;
            foreach (var b in bot.bases)
            {
                int k = Dist((int)b.x - (int)mine.x, (int)b.z - (int)mine.z);
                if ((b.kind == Kind.Depot || !UsesRefinerySlots && b.kind == Kind.Core) && k <= 10 * 10) return false;
                if (k < best) { best = k; anchor = b; }
            }
            if (anchor.id == 0) return false;
            int distance = Math.Max(1, (int)Math.Sqrt(best));
            Kind kind = best >= 11 * 11 ? Kind.Beacon : Kind.Depot;
            if (kind == Kind.Beacon && bot.owned[(int)Kind.Beacon] >= 4) return false;
            int reach = Math.Min(17, Math.Max(3, distance - 4));
            int x = (int)anchor.x + (int)(mine.x - anchor.x) * reach / distance;
            int z = (int)anchor.z + (int)(mine.z - anchor.z) * reach / distance;
            for (int trial = 0; trial < 28; trial++)
            {
                int dx = x + bot.Pick(9) - 4, dz = z + bot.Pick(9) - 4;
                if (Rules.CanBuild(Map,view,kind,dx,dz).Length != 0) continue;
                int penalty=PreferOpenLot(view, kind, x, z, 4, ref dx, ref dz);
                // A route to the new mine matters more than a short straight-line distance.
                if(penalty>0 && !config.tutorial && config.victory==1)
                {
                    if(buildLanes==null)buildLanes=new LanePreview(Map);
                    if(buildLanes.Cuts(view,kind,dx,dz) &&
                        !PreferConnectedLot(view,kind,x,z,ref dx,ref dz,4))return false;
                }
                return Act(bot, new Cmd { op = Op.Build, x = dx, z = dz, kind = kind }, "缩短采矿运输线");
            }
            return false;
        }

        private int Exploration(Bot bot, Snapshot view)
        {
            int best = -1, chosen = width / 2 * width + width / 2;
            for (int i = 0; i < Map.capacity; ++i)
            {
                int x = Map.spawnX[i], z = Map.spawnZ[i];
                if (x == homeX[bot.seat] && z == homeZ[bot.seat]) continue;
                int k = z * width + x;
                int score = (2 - view.fog[k]) * 100 + bot.Pick(80);
                if (score > best) { chosen = k; best = score; }
            }
            return chosen;
        }

        // Ordinary placement avoids the centre of a base. If the only
        // remaining factory is hemmed in, also examine that small inner ring.
        private bool RebuildDepot(Bot bot, Snapshot v, EntityState anchor)
        {
            int cx=Rules.Snap(anchor.x), cz=Rules.Snap(anchor.z);
            int best=int.MaxValue, x=0,z=0;
            for(int a=4;a>=3;a--)
            for(int d=-a;d<a;d++)
            for(int face=0;face<4;face++)
            {
                int tx=cx+(face==0?a:face==1?-a:face==2?d:-d);
                int tz=cz+(face==2?a:face==3?-a:face==0?-d:d);
                if(Rules.CanBuild(Map,v,Kind.Depot,tx,tz).Length!=0)continue;
                int score=LotPenalty(v,tx,tz,1);
                if(score>=best)continue;
                best=score;x=tx;z=tz;
            }
            return best!=int.MaxValue && Act(bot,new Cmd {op=Op.Build,kind=Kind.Depot,x=x,z=z},"恢复卸矿点");
        }

        // Return the crowding penalty of the best legal lot sampled.
        // A zero score leaves two cells on each side. This scan does not advance the
        // planner's random stream, nor can it query unseen units or buildings.
        private int PreferOpenLot(Snapshot v, Kind kind, int cx, int cz, int span, ref int x, ref int z)
        {
            if (!UsesManeuvers) return 0;
            int r = Catalog.Get(kind).size / 2;
            int best = LotPenalty(v, x, z, r);
            if (best == 0) return 0;
            int side = span * 2 + 1, total = side * side;
            int slot = (z - cz + span) * side + (x - cx + span);
            // 97 is coprime to all search squares. Walk different lots without allocation.
            int attempts = span == 4 ? 16 : 28;
            for (int i = 0; i < attempts; ++i)
            {
                slot = (slot + 97) % total;
                int dx = slot % side - span, dz = slot / side - span;
                if (span >= 11 && Math.Abs(dx) < 5 && Math.Abs(dz) < 5) continue;
                int tx = cx + dx, tz = cz + dz;
                if (Rules.CanBuild(Map, v, kind, tx, tz).Length != 0) continue;
                int penalty = LotPenalty(v, tx, tz, r);
                if (penalty >= best) continue;
                x = tx; z = tz; best = penalty;
                if (best == 0) return 0;
            }
            return best;
        }

        private int LotPenalty(Snapshot v, int x, int z, int r)
        {
            int penalty = 0;
            for (int i = 0; i < v.EntityCount; ++i)
            {
                var e = v.entities[i];
                var d = Catalog.Get(e.kind);
                if (!d.building && e.kind != Kind.Ore) continue;
                int dist = Math.Max(Math.Abs(x - Rules.Snap(e.x)), Math.Abs(z - Rules.Snap(e.z)));
                int gap = dist - r - d.size / 2 - 1;
                if (gap >= 2) continue;
                int weight = e.kind == Kind.Ore || e.kind == Kind.Core || e.kind == Kind.Depot ? 3 : 1;
                penalty += weight * (gap == 0 ? 4 : 2);
            }
            for (int a = r + 1; a <= r + 2; ++a)
            for (int j = -a; j < a; ++j)
                if (!Demolition.Walkable(Map,v,x+j,z-a) || !Demolition.Walkable(Map,v,x-j,z+a) ||
                    !Demolition.Walkable(Map,v,x-a,z-j) || !Demolition.Walkable(Map,v,x+a,z+j))
                    penalty += a == r + 1 ? 2 : 1;
            return penalty;
        }

        private LanePreview buildLanes;

        // A replacement at a different site can close the last exit.
        // Search a bounded set of alternative lots. A rebuild that would
        // seal a lane can be retried at the next normal planning interval.
        // No planner RNG, unexplored tiles or moving units are used as walls.
        private bool PreferConnectedLot(Snapshot v, Kind kind, int hx, int hz, ref int x, ref int z, int span=15)
        {
            int side=2*span+1;
            int cursor=(z-hz+span)*side+(x-hx+span), checks=0;
            int best=int.MaxValue, r=Catalog.Get(kind).size/2;
            // A replacement heavy factory has a larger footprint. If the
            // first ring is boxed in, allow one more bounded group of lots.
            int extra=kind==Kind.Yard && span>4 ? 144 : 0;
            for(int i=0;i<56+extra && checks<12;i++)
            {
                if(i==56 && best!=int.MaxValue)break;
                cursor=(cursor+97)%(side*side);
                int dx=cursor%side-span, dz=cursor/side-span;
                if(span>4 && i<56 && Math.Abs(dx)<5 && Math.Abs(dz)<5)continue;
                int tx=hx+dx, tz=hz+dz;
                if(Rules.CanBuild(Map,v,kind,tx,tz).Length!=0)continue;
                int cost=LotPenalty(v,tx,tz,r);
                if(cost>=best)continue;
                ++checks;
                if(buildLanes.Cuts(v,kind,tx,tz))continue;
                x=tx; z=tz; best=cost;
                if(best==0)break;
            }
            return best!=int.MaxValue;
        }
        private bool Place(Bot bot, Snapshot v, Kind kind, int hx, int hz)
        {
            for (int trial = 0; trial < 64; ++trial)
            {
                int x = hx + bot.Pick(23) - 11, z = hz + bot.Pick(23) - 11;
                if (Math.Abs(x - hx) < 5 && Math.Abs(z - hz) < 5) continue;
                if (Rules.CanBuild(Map, v, kind, x, z).Length != 0) continue;
                // A slow opening can fund a whole base before its first wave.
                // Search farther out for optional upgrades, leaving room for trucks.
                // Keep a compact search for the first production line, a depot or emergency power.
                bool expansion = UsesManeuvers && !config.tutorial && config.victory == 1 &&
                    bot.complete[(int)Kind.Yard] > 0 && kind != Kind.Barracks && kind != Kind.Depot &&
                    !(kind == Kind.Turbine && v.players[bot.seat].power < v.players[bot.seat].used);
                bool slowOpening = expansion && bot.level == 1;
                int penalty = PreferOpenLot(v, kind, hx, hz, slowOpening ? 15 : 11, ref x, ref z);
                // Tolerate a near miss on an ordinary wall, never a narrow
                // approach to a known mine, a core or a refinery (score >= 6).
                if (slowOpening && penalty > 2) return false;
                // A replacement barracks or relay can close an exit while a yard is under construction.
                bool keepBuilding = !expansion;
                if (keepBuilding && UsesManeuvers && !config.tutorial && config.victory == 1 && penalty > 0)
                {
                    if (buildLanes == null) buildLanes = new LanePreview(Map);
                    if (buildLanes.Cuts(v, kind, x, z) && !PreferConnectedLot(v, kind, hx, hz, ref x, ref z)) return false;
                }
                // Other non-essential structures can be deferred.
                else if (expansion && bot.level > 1 && penalty > 0)
                {
                    if (buildLanes == null) buildLanes = new LanePreview(Map);
                    if (buildLanes.Cuts(v, kind, x, z)) return false;
                }
                return Act(bot, new Cmd { op = Op.Build, kind = kind, x = x, z = z }, "据点需求");
            }
            return false;
        }
    }
}
