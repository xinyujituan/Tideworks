using Tide.Net;
using Tide.Sim;
using static Tide.Lobby.RoomRecord;
using static Tide.Wire.Wire;

namespace Tide.Lobby;

internal sealed partial class Harbour
{
    private static bool AllianceAction(string op) =>
        op is "ally" or "allyAccept" or "allyDecline" or "allyWithdraw" or "allyLeave";

    private static void RequireNation(int country) =>
        Check((uint)country < Nations.Count, "FACTION", "请选择列表中的国家");

    // Compare against the very same staged record that receives the change.
    // Apply() serializes this decision, including the transition into the queue.
    private static void CheckRosterRequest(RoomRecord rec,string op,LobbyRequest q)
    {
        bool alliance=AllianceAction(op);
        bool modern=alliance || op=="nation";
        bool required=modern || rec.Room.freeAlliance;
        if (required || !string.IsNullOrEmpty(q.revision))
        {
            Check(q.room==rec.Room.id, "ROOM", "房间已变化，请刷新");
            Check(!string.IsNullOrEmpty(q.revision) && q.revision==rec.Room.revision,
                "STALE", "阵容已变化，请查看最新席位");
        }
        if (required)
        {
            // A prior generation can finish under a new lobby. Keep its immutable seats and
            // roster token until explicit departure or a new-rules rematch.
            bool previous=rec.Version==Online.Version && rec.Room.rules!=World.RulesVersion && NationRules(rec.Room.rules);
            bool release=previous && op=="leave" && (rec.Final() || rec.Room.phase=="reserved") &&
                (rec.Room.rules switch {
                    "1.14.0"=>OperationRules(q.rules),
                    "1.13.0"=>VeteranRules(q.rules),
                    "1.12.0" or "1.12.1"=>FieldRules(q.rules),
                    "1.11.0"=>FrontlineRules(q.rules),
                    "1.10.1"=>TowerRules(q.rules), "1.10.0"=>RefineryRules(q.rules),
                    "1.9.0"=>ManeuverRules(q.rules), "1.8.0"=>AirRules(q.rules), "1.7.0"=>TrafficRules(q.rules),
                    "1.6.0"=>CombinedRules(q.rules), _=>NationRules(q.rules)
                });
            bool rebind=previous && q.rules==World.RulesVersion &&
                ((op=="rematch" && rec.Final()) || (op=="cancel" && rec.Allocated()));
            Check(q.version==Online.Version && (release || rebind || q.rules==World.RulesVersion && CurrentRules(rec)),
                "VERSION", "房间或客户端版本已变化");
        }
        if (op!="ally") Check(q.target=="","INPUT","此操作不接受指定玩家");
        if (op is not ("allyAccept" or "allyDecline" or "allyWithdraw"))
            Check(q.allianceId=="","INPUT","此操作不接受邀请编号");
        if (!modern) return;
        Check(rec.Room.phase=="waiting" && !rec.Room.quick,"PHASE","仅可在自定义房间等待期间操作");
        Check(q.slot==0 && q.team==0 && q.ai==0 && q.style==0 && !q.closed && !q.ready &&
              (op=="nation" || q.faction==0), "INPUT", "请只提交本人选择或指定邀请");
        if (alliance) Check(rec.Room.freeAlliance && rec.Room.victory!=TideLine.Mode,
            "ALLIANCE", "此房间采用预设队伍");
    }

    private static void NextRoster(RoomRecord rec)
    {
        rec.Proposals=[];
        rec.Room.revision=Id();
    }

    private static int IndependentTeam(Room room)
    {
        for (int team=0;team<8;team++)
            if (!room.slots.Any(s=>Occupied(s) && s.team==team)) return team;
        throw new Refused("TEAM","暂无可用的独立队伍");
    }

    private static bool Independent(Room room,Slot seat) =>
        !room.slots.Any(s=>Occupied(s) && s.slot!=seat.slot && s.team==seat.team);

    private static AllianceOffer[] OffersFor(RoomRecord rec,string id,DateTimeOffset now)
    {
        if (!rec.Room.freeAlliance || rec.Room.phase!="waiting" || !rec.Contains(id)) return [];
        return rec.Proposals.Where(p=>p.Until>now && (p.From==id || p.To==id))
            .Select(p=>new AllianceOffer{id=p.Id,from=p.From,to=p.To}).ToArray();
    }

    private static void ChooseNation(RoomRecord rec,string id,int faction)
    {
        RequireNation(faction);
        var self=rec.Humans().Single(s=>s.id==id);
        if (self.faction==faction) return;
        self.faction=faction;
        ResetReady(rec);
    }

    // An invitation only permits the addressed, independent human to join
    // the sender's current team. Existing teams can never be merged by proxy.
    private static void AnswerAlliance(RoomRecord rec,string op,LobbyRequest q,string id,DateTimeOffset now)
    {
        var room=rec.Room;
        var self=rec.Humans().Single(s=>s.id==id);
        if (op=="allyLeave")
        {
            Check(!Independent(room,self),"ALLIANCE","你已是独立队伍");
            self.team=IndependentTeam(room);
            ResetReady(rec);
            return;
        }
        var current=rec.Proposals.Where(p=>p.Until>now).ToArray();
        if (op=="ally")
        {
            var target=rec.Humans().FirstOrDefault(s=>s.id==q.target);
            Check(target!=null && target.id!=id && target.team!=self.team && Independent(room,target),
                "ALLY_TARGET","请选择同一房间尚未结盟的其他真人");
            Check(!current.Any(p=>p.From==id && p.To==q.target || p.From==q.target && p.To==id),
                "ALLY_PENDING","双方已有待处理的邀请");
            rec.Proposals=[..current,new AllianceProposal(Id(),id,q.target,now.AddSeconds(90))];
            return;
        }
        // Never disclose whether an unrelated player's invitation exists.
        var proposal=current.FirstOrDefault(p=>p.Id==q.allianceId && (op=="allyWithdraw" ? p.From==id : p.To==id))
            ?? throw new Refused("ALLY_EXPIRED","邀请已失效，请刷新房间");
        if (op is "allyDecline" or "allyWithdraw")
        {
            rec.Proposals=current.Where(p=>p.Id!=proposal.Id).ToArray();
            return;
        }
        var sender=rec.Humans().FirstOrDefault(s=>s.id==proposal.From);
        Check(op=="allyAccept" && sender!=null && sender.team!=self.team && Independent(room,self),
            "ALLY_EXPIRED","邀请对应的席位已变化");
        self.team=sender!.team;
        ResetReady(rec);
    }
}
