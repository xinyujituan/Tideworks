using System;
using Tide.Net;
using Tide.Sim;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // This is the default for NEW games. Browsing and joining an existing
        // room always uses the room's own rules, even after a policy update.
        int netNewVictory=1;
        string NetRuleCaption => "匹配 · "+VictoryName(netNewVictory);
        static bool NetKnownMap(int map) => (uint)map<(uint)MapData.Names.Length &&
            (uint)map<(uint)MapData.Capacities.Length;
        static string NetMapName(int map) => NetKnownMap(map) ? MapData.Names[map] : "其他版本地图";
        static bool NetFrozen(Room r) => r?.maps!=null && r.maps.Length!=0;
        int[] NetRoomMaps(Room r) => NetFrozen(r) ? r.maps : link.Policy.maps ?? Array.Empty<int>();
        int NetAiLimit(Room r) => NetFrozen(r) ? r.maxAi : link.Policy.maxAi;

        int NetDefaultMap()
        {
            foreach(int id in NetRoomMaps(null))
                if(NetKnownMap(id)&&(netNewVictory!=TideLine.Mode||TideLine.Supports(id,2)))return id;
            return -1;
        }

        int NetMaxSeats(int map,int victory,Room room)
        {
            if(!NetKnownMap(map)) return 0;
            int seats=NetFrozen(room)?room.maxSeats:link.Policy.maxSeats;
            int capacity=Math.Min(MapData.Capacities[map],seats>=2?seats:8);
            if(victory!=TideLine.Mode) return capacity;
            while(capacity>=2 && !TideLine.Supports(map,capacity)) --capacity;
            return capacity>=2 ? capacity : 0;
        }

        static int NetNextSeats(int limit,int max,int victory)
        {
            if(limit>=max) return 0;
            if(limit<2) return 2;
            return victory==TideLine.Mode ? limit*2 : limit+1;
        }

        // A stale browse filter remains visible instead of silently creating
        // on another map. Global policy never overrides a room's stored pool.
        bool NetCheckMap(int map,int victory,Room room)
        {
            if(!NetKnownMap(map) || Array.IndexOf(NetRoomMaps(room),map)<0)
            {
                NetNotice("该地图未开放，请重新选择地图",true);
                return false;
            }
            if(victory==TideLine.Mode && !TideLine.Supports(map,2))
            {
                NetNotice("该地图不支持潮线争夺，请换图或切换目标",true);
                return false;
            }
            return true;
        }

        bool NetNewGameMap(out int map)
        {
            map=netMapFilter<0 ? NetDefaultMap() : netMapFilter;
            if(map>=0) return NetCheckMap(map,netNewVictory,null);
            NetNotice(netNewVictory==TideLine.Mode ? "暂无潮线争夺地图，请切换匹配目标" : "暂无可用地图，请刷新大厅",true);
            return false;
        }

        void NetQuick()
        {
            if(NetNewGameMap(out _))
                NetSend("quick",new LobbyRequest{map=netMapFilter,faction=netFaction,victory=netNewVictory});
        }

        // Teams are indexed by their original number (including sparse IDs).
        // Verify membership before rendering scores. A result such as an
        // early surrender can legitimately differ from the points leader.
        static string NetRecordScore(History h)
        {
            if(h.victory!=TideLine.Mode || h.teams==null || h.teams.Length!=2) return "";
            int mine=h.team;
            int other=h.teams[0]==mine ? h.teams[1] : h.teams[1]==mine ? h.teams[0] : -1;
            return NetScoreText(h.scores,mine,other);
        }

        static string NetScoreText(int[] scores,int mine,int other)
        {
            if(scores==null || (uint)mine>7 || (uint)other>7 || mine==other ||
                mine>=scores.Length || other>=scores.Length) return "";
            return LineScore(scores,mine,other);
        }

        string NetFinalScore(Room r)
        {
            if(r.victory!=TideLine.Mode || r.phase!="finished" || MySlot==null) return "";
            int mine=MySlot.team;
            Slot other=Array.Find(r.slots,s=>Taken(s) && s.team!=mine);
            return other==null ? "" : NetScoreText(r.scores,mine,other.team);
        }

        static bool NetLineTeams(Room r)
        {
            int first=-1,second=-1,members=0,total=0;
            foreach(Slot slot in r.slots)
            {
                if(!Taken(slot)) continue;
                if((uint)slot.team>7) return false;
                total++;
                if(first<0) first=slot.team;
                if(slot.team==first) members++;
                else if(second<0) second=slot.team;
                else if(slot.team!=second) return false;
            }
            return members*2==total && TideLine.Supports(r.map,total);
        }
    }
}
