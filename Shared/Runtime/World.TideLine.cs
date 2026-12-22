using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        private LineNode[] stations;
        private int[] teamScores;
        private int teamA, teamB;

        public int[] CopyTeamScores() => teamScores == null ? Array.Empty<int>() : (int[])teamScores.Clone();

        private void SetUpLine()
        {
            teamA = players[0].team;
            for (int i = 1; i < players.Length; i++)
                if (players[i].team != teamA) { teamB = players[i].team; break; }
            stations = new LineNode[TideLine.Count];
            teamScores = new int[8];
            for (int i = 0; i < stations.Length; i++)
                stations[i] = TideLine.Site(config.map, players.Length, teamA, teamB, i, UsesFrontline);
        }

        private void CopyLine(Snapshot view)
        {
            if (stations == null)
            {
                view.nodes = Array.Empty<LineNode>();
                view.scores = Array.Empty<int>();
                return;
            }
            if (view.nodes == null || view.nodes.Length != TideLine.Count) view.nodes = new LineNode[TideLine.Count];
            if (view.scores == null || view.scores.Length != 8) view.scores = new int[8];
            Array.Copy(stations, view.nodes, stations.Length);
            Array.Copy(teamScores, view.scores, teamScores.Length);
        }

        private void LineEvent(EventKind kind, LineNode point)
        {
            int seat = -1;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i].team != point.owner) continue;
                seat = i;
                if (!players[i].eliminated) break;
            }
            AddEvent(new SimEvent { kind = kind, owner = seat, entity = 0, target = point.id,
                x = point.x, z = point.z }, -1);
        }

        // Only living armed ground units within the true fixed-point disc.
        // The return value carries team presence, never unit counts or IDs.
        private int LinePresence(LineNode point)
        {
            int found = -1;
            const int r = TideLine.Radius, reach = r * U;
            for (int z = point.z - r; z <= point.z + r; z++)
            for (int x = point.x - r; x <= point.x + r; x++)
            for (int id = grid[z * width + x]; id != 0; id = byId[id].next)
            {
                var unit = byId[id];
                if (!unit.alive || !unit.unit || !unit.ready || unit.d.air || unit.d.damage <= 0 ||
                    unit.kind == Kind.Harvester || players[unit.owner].eliminated ||
                    Dist(unit.x - point.x * U, unit.z - point.z * U) > reach * reach) continue;
                int team = players[unit.owner].team;
                if (found >= 0 && found != team) return -2;
                found = team;
            }
            return found;
        }

        // Called once per completed movement and combat step. CheckEnd may
        // also run between ticks for sell/surrender, which must never score.
        private void AdvanceLine()
        {
            int changed = 0;
            for (int i = 0; i < stations.Length; i++)
            {
                ref var site = ref stations[i];
                int claimant = LinePresence(site);
                site.contested = claimant == -2;
                if (site.contested) continue;
                if (claimant < 0 || claimant == site.owner)
                {
                    if (site.progress > 0)
                    {
                        site.progress = Math.Max(0, site.progress - (claimant < 0 ? 1 : 2));
                        if (site.progress == 0) site.captor = -1;
                    }
                    continue;
                }
                if (site.captor != claimant)
                {
                    if (site.progress > 0)
                    {
                        if (--site.progress == 0) site.captor = -1;
                        continue;
                    }
                    site.captor = claimant;
                }
                if (++site.progress < TideLine.CaptureTicks) continue;
                site.owner = claimant;
                site.captor = -1;
                site.progress = 0;
                changed |= 1 << i;
            }

            // Simultaneous captures share one final connectivity computation.
            if (changed != 0)
            {
                int links = TideLine.Connected(stations, teamA) | TideLine.Connected(stations, teamB);
                for (int i = 0; i < stations.Length; i++)
                {
                    ref var site = ref stations[i];
                    bool old = site.linked;
                    site.linked = (links & 1 << i) != 0;
                    if ((changed & 1 << i) != 0) LineEvent(EventKind.LineCaptured, site);
                    else if (site.linked != old)
                        LineEvent(site.linked ? EventKind.LineRestored : EventKind.LineCut, site);
                }
            }
            if (Tick % TideLine.PulseTicks != 0) return;
            for (int i = 0; i < stations.Length; i++)
            {
                var site = stations[i];
                if (!site.linked || site.contested || site.owner < 0) continue;
                if (site.beacon)
                    teamScores[site.owner] = Math.Min(TideLine.Goal, teamScores[site.owner] + 1);
                else
                {
                    for (int seat = 0; seat < players.Length; seat++)
                    {
                        ref var p = ref players[seat];
                        if (p.team != site.owner || p.eliminated) continue;
                        p.credits += TideLine.PumpCredits;
                        p.gathered += TideLine.PumpCredits;
                    }
                    lastEconomyChange = Tick;
                }
            }
        }

        private int LineWinner()
        {
            int a = teamScores[teamA], b = teamScores[teamB];
            if (a < TideLine.Goal && b < TideLine.Goal && Tick < config.timeLimit * Hz) return -2;
            return a == b ? -1 : a > b ? teamA : teamB;
        }
    }
}
