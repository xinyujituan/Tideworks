using System;
using System.IO;

namespace Tide.Sim
{
    public static partial class FrameCodec
    {
        // B4 is present only for victory 2 and is always preceded by B3,
        // including its explicit zero count. Topology comes from map and
        // seat order; dynamic state is sent in full on every frame.
        private const byte LineState = 0xB4;

        private static void Teams(Snapshot frame, out int first, out int second)
        {
            if (!TideLine.Supports(frame.map, frame.players.Length))
                throw new InvalidDataException("潮线地图与席位不匹配");
            first = frame.players[0].team;
            second = -1;
            int size = 0;
            for (int i = 0; i < frame.players.Length; i++)
            {
                int team = frame.players[i].team;
                if ((uint)team > 7) throw new InvalidDataException("潮线队号超出范围");
                if (team == first) size++;
                else if (second < 0) second = team;
                else if (second != team) throw new InvalidDataException("潮线队伍过多");
            }
            if (size * 2 != frame.players.Length) throw new InvalidDataException("潮线队伍不平衡");
        }

        private static void ValidateLine(Snapshot frame, int first, int second)
        {
            if (frame.nodes == null || frame.nodes.Length != TideLine.Count ||
                frame.scores == null || frame.scores.Length != 8)
                throw new InvalidDataException("潮线状态长度无效");
            for (int i = 0; i < frame.scores.Length; i++)
            {
                int score = frame.scores[i];
                if ((uint)score > TideLine.Goal || (score != 0 && i != first && i != second))
                    throw new InvalidDataException("潮线积分无效");
            }
            int linked = TideLine.Connected(frame.nodes, first) | TideLine.Connected(frame.nodes, second);
            for (int i = 0; i < frame.nodes.Length; i++)
            {
                var node = frame.nodes[i];
                var expected = TideLine.Site(frame.map, frame.players.Length, first, second, i, frame.UsesFrontline);
                if (node.id != i || node.beacon != expected.beacon || node.home != expected.home ||
                    node.x != expected.x || node.z != expected.z || node.links != expected.links ||
                    node.linked != ((linked & (1 << i)) != 0) ||
                    node.owner != -1 && node.owner != first && node.owner != second ||
                    node.captor != -1 && node.captor != first && node.captor != second ||
                    (uint)node.progress >= TideLine.CaptureTicks || (node.progress == 0) != (node.captor == -1) ||
                    node.captor >= 0 && node.captor == node.owner)
                    throw new InvalidDataException("潮线节点无效");
            }
        }

        private static void WriteLine(PacketWriter writer, Snapshot frame)
        {
            Teams(frame, out int a, out int b);
            ValidateLine(frame, a, b);
            writer.Write(LineState);
            Put(writer, frame.scores[a]);
            Put(writer, frame.scores[b]);
            for (int i = 0; i < TideLine.Count; i++)
            {
                var node = frame.nodes[i];
                writer.Write((byte)((node.owner + 1) | ((node.captor + 1) << 4)));
                writer.Write((byte)(node.progress | (node.contested ? 128 : 0)));
            }
        }

        private static void ReadLine(BinaryReader reader, Snapshot frame)
        {
            if (frame.victory != TideLine.Mode)
            {
                frame.nodes = Array.Empty<LineNode>();
                frame.scores = Array.Empty<int>();
                return;
            }
            if (reader.ReadByte() != LineState) throw new InvalidDataException("潮线状态缺失");
            Teams(frame, out int a, out int b);
            if (frame.nodes == null || frame.nodes.Length != TideLine.Count) frame.nodes = new LineNode[TideLine.Count];
            if (frame.scores == null || frame.scores.Length != 8) frame.scores = new int[8];
            else Array.Clear(frame.scores, 0, frame.scores.Length);
            frame.scores[a] = Count(reader, TideLine.Goal);
            frame.scores[b] = Count(reader, TideLine.Goal);
            for (int i = 0; i < TideLine.Count; i++)
            {
                int teams = reader.ReadByte(), flags = reader.ReadByte();
                var node = TideLine.Site(frame.map, frame.players.Length, a, b, i, frame.UsesFrontline);
                node.owner = (teams & 15) - 1;
                node.captor = (teams >> 4) - 1;
                node.progress = flags & 127;
                node.contested = (flags & 128) != 0;
                frame.nodes[i] = node;
            }
            int mask = TideLine.Connected(frame.nodes, a) | TideLine.Connected(frame.nodes, b);
            for (int i = 0; i < TideLine.Count; i++) frame.nodes[i].linked = (mask & (1 << i)) != 0;
            ValidateLine(frame, a, b);
        }
    }
}
