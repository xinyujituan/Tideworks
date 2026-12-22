using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // The only strategic inputs here are a seat view and that seat's
        // own command history. No actor lookups or omniscient board reads.
        private sealed class LinePlan
        {
            internal readonly int[] committed = new int[TideLine.Count];
            internal readonly int[] nearby = new int[TideLine.Count];
            internal readonly int[] hostile = new int[TideLine.Count];
            internal readonly int[] ids = new int[6];
            internal readonly int[] prices = new int[6];
        }
        private LinePlan[] plans;

        private static int LineDistance(float x, float z, LineNode site)
        {
            int dx = Rules.Snap(x) - site.x, dz = Rules.Snap(z) - site.z;
            return dx * dx + dz * dz;
        }

        private static int Signals(int mask) => ((mask >> 2) & 1) + ((mask >> 3) & 1) + ((mask >> 4) & 1);

        private void DirectLine(Bot bot, Snapshot v)
        {
            if (plans == null) plans = new LinePlan[players.Length];
            var plan = plans[bot.seat] ?? (plans[bot.seat] = new LinePlan());
            int self = bot.seat, team = v.players[self].team;
            int enemy = team == v.nodes[0].home ? v.nodes[5].home : v.nodes[0].home;
            int ours = TideLine.Connected(v.nodes, team), theirs = TideLine.Connected(v.nodes, enemy);
            bot.lineAfter = Tick + (bot.level == 3 ? 20 : bot.level == 2 ? 30 : 70);
            Array.Clear(plan.committed, 0, TideLine.Count);
            Array.Clear(plan.nearby, 0, TideLine.Count);
            Array.Clear(plan.hostile, 0, TideLine.Count);
            for (int i = 0; i < v.EntityCount; i++)
            {
                var u = v.entities[i];
                if (u.owner < 0 || !TideLine.CanCapture(u.kind)) continue;
                bool friend = v.players[u.owner].team == team;
                foreach (var n in v.nodes)
                {
                    int d = LineDistance(u.x, u.z, n);
                    if (!friend) { if (d <= 36) plan.hostile[n.id]++; continue; }
                    if (d <= 9) plan.nearby[n.id]++;
                    if (d <= 9 || u.owner == self && (u.order == Op.Move || u.order == Op.AttackMove) &&
                        LineDistance(u.dx, u.dz, n) <= 1) plan.committed[n.id]++;
                }
            }
            int approach = bot.opening;
            int staged = ours;
            bool reverse = team != v.nodes[0].home;
            if (!before131)
            {
                foreach (var n in v.nodes)
                    if (n.home == team && n.owner < 0 && !n.contested && plan.committed[n.id] != 0)
                        staged |= 1 << n.id;
                if (bot.style == 0)
                {
                    // Public scores, link status and visible threats
                    // are enough to adapt without inspecting enemy orders.
                    if (staged == 0 && Tick >= 20 * Hz) approach = 1;
                    else if (v.scores[enemy] > v.scores[team] + 35) approach = 2;
                    else if (Signals(theirs) > 1) approach = 3;
                    else if (v.scores[team] > v.scores[enemy] + 35) approach = 1;
                }
            }
            int choice = -1, best = int.MinValue, size = 0;
            string action = "";
            foreach (var n in v.nodes)
            {
                int i = n.id, threat = plan.hostile[i], servicing = plan.committed[i];
                bool held = n.owner == team;
                bool defence = held && (n.contested || n.captor == enemy || threat != 0);
                if (held && !defence) continue;
                int gain = Signals(TideLine.Connected(v.nodes, team, i)) - Signals(ours);
                int cut = Signals(theirs) - Signals(TideLine.Connected(v.nodes, enemy, -1, i));
                bool local = n.home == team, route = (n.links & ours) != 0;
                if (!local && !route && !defence && !n.beacon) continue;
                int need = Math.Min(6, (n.beacon ? 3 : 2) + threat + (defence ? 1 : 0));
                if (!before131 && !defence && threat == 0 && !n.contested)
                {
                    // Fast openings spare a single garrison at each
                    // uncontested home pump. Control splits both flanks.
                    if (local && approach != 1) need = 1;
                    else if (n.beacon && approach == 3) need = 2;
                }
                if (servicing >= need || (servicing >= 1 && !defence && threat == 0 && !n.contested)) continue;
                int cost = LineDistance(homeX[self], homeZ[self], n);
                int score = defence ? 158 : local ? (ours == 0 ? 175 : 91) : n.beacon ? (route ? 116 : 56) : 63;
                score += gain * 61 + cut * (bot.level == 3 ? 78 : 45) + (n.contested ? 22 : 0);
                score -= cost / 105 + 9 * servicing;
                if (!before131)
                {
                    bool fed = (staged & n.links) != 0;
                    bool wing = n.beacon && i != 3;
                    if (approach == 1)
                    {
                        // Develop both pumps and defend the income line.
                        if (local) score += defence ? 110 : 96;
                        if (wing && fed && !defence) score += 28;
                    }
                    else if (approach == 2)
                    {
                        // Commit the first wave to the central crossing,
                        // then exploit a cut on the enemy shore.
                        if (i == 3 && fed) score += route ? 72 : 204;
                        if (n.home == enemy && cut > 0) score += 90;
                    }
                    else
                    {
                        // Alternate flank control and relay recovery.
                        if (wing && fed) score += route ? 63 : 180;
                        if (gain > 0 && local) score += 65;
                        if (defence && n.beacon) score += 70;
                    }
                }
                if (score < best || score == best && (before131 || !reverse)) continue;
                choice = i; best = score; size = Math.Min(need - servicing, bot.level + 2);
                action = defence ? "回防" : gain > 0 && !n.beacon ? "复连" :
                    !n.beacon && cut > 0 ? "切断补给" : n.beacon ? "抢占信标" : "接通泵站";
            }
            if (choice < 0) return;
            var target = v.nodes[choice];
            int count = 0;
            for (int i = 0; i < v.EntityCount; i++)
            {
                var u = v.entities[i];
                if (u.owner != self || !TideLine.CanCapture(u.kind) || u.order == Op.Retreat ||
                    u.order == Op.Attack || u.order == Op.Move || u.order == Op.AttackMove) continue;
                int price = LineDistance(u.x, u.z, target);
                if (price <= 9) continue;
                if (!before131 && u.kind == Kind.Scout && target.home == team && Tick < 30 * Hz &&
                    !target.contested && plan.hostile[choice] == 0) price += 96;
                bool hold = false;
                foreach (var n in v.nodes)
                {
                    if (LineDistance(u.x, u.z, n) > 9) continue;
                    if (n.owner != team || n.captor >= 0 || n.contested ||
                        (plan.nearby[n.id] == 1 && plan.hostile[n.id] != 0)) hold = true;
                    else price += 144;
                }
                if (hold) continue;
                int at = count;
                while (at > 0 && price < plan.prices[at - 1])
                {
                    if (at < size) { plan.ids[at] = plan.ids[at - 1]; plan.prices[at] = plan.prices[at - 1]; }
                    at--;
                }
                if (at >= size) continue;
                plan.ids[at] = u.id; plan.prices[at] = price;
                if (count < size) count++;
            }
            if (count == 0) return;
            var ids = new int[count];
            Array.Copy(plan.ids, ids, count);
            Act(bot, new Cmd { op = Op.AttackMove, ids = ids, x = target.x, z = target.z },
                action + " · " + TideLine.Name(choice));
        }
    }
}
