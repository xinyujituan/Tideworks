using System;
using Tide.Net;
using Tide.Sim;
using UnityEngine;

namespace Tide.Client
{
    // A terminal room message may arrive after the node's last packet was
    // lost. Only a player already viewing that exact seat can ask for a result.
    // The lobby restricts replay reads to participants of committed matches.
    internal sealed partial class SessionLink
    {
        [Serializable] sealed class ResultKeys
        {
            public int version=0,tick=0,hash=0;
            public string simulation="";
            public MatchConfig config=null;
            public ReplayKey[] keys=null;
        }

        Room boundRoom;
        string boundPlayer="",receiptMatch="";
        int receiptReads;
        double nextReceipt;
        internal bool ReadingResult=>receiptMatch!=""&&Frame!=null&&!Frame.ended;
        internal bool RestoredResult {get;private set;}
        internal int CheckedEntries {get;private set;}
        internal int CheckedReceipts=>receiptReads;

        void ResetReceipt()
        {
            boundRoom=null;
            boundPlayer=receiptMatch="";
            receiptReads=0;nextReceipt=0;RestoredResult=false;
        }
        void BindReceiptSeat()
        {
            if(IsCheck)CheckedEntries++;
            if(boundRoom!=null)return;
            boundRoom=Room;
            boundPlayer=Player.id;
        }

        internal bool SameResult(Room r,string match,int position,Snapshot view)
        {
            if(!SignedIn||!Presented||boundRoom==null||boundPlayer==""||Player.id!=boundPlayer||
               r==null||r.phase!="finished"||string.IsNullOrEmpty(match)||match!=MatchId||match!=r.matchId||
               boundRoom.matchId!=match||string.IsNullOrEmpty(r.id)||r.id!=boundRoom.id||
               r.rules!=World.RulesVersion||r.rules!=boundRoom.rules||r.seed!=boundRoom.seed||
               r.map!=boundRoom.map||r.victory!=boundRoom.victory||position!=seat||seat<0||
               view==null||view.ended||view!=Frame||view!=Displayed?.Invoke()||view.seat!=seat||
               view.map!=r.map||view.seed!=r.seed||view.victory!=r.victory||r.ticks<view.tick||
               r.ticks>7200*World.Hz||r.winner< -1||r.winner>7||view.players==null||
               view.players.Length<=seat||r.slots==null)return false;
            var mine=Array.Find(r.slots,s=>s!=null&&s.ai==0&&s.id==boundPlayer);
            return mine!=null&&mine.seat==seat&&mine.team==view.players[seat].team&&
                   mine.faction==view.players[seat].faction;
        }

        internal bool AwaitResult(string match,int position,Snapshot view)
        {
            if(!SameResult(Room,match,position,view))return false;
            receiptMatch=match;
            return true;
        }

        bool ReadMissingResult()
        {
            if(receiptMatch=="")return false;
            if(!SameResult(Room,receiptMatch,seat,Frame))
            {
                receiptMatch="";
                return false;
            }
            // Let an existing live exchange deliver its own terminal frame.
            // Do not issue another play request, lease or command after finish.
            if(play!=null||current!=null||Now<nextReceipt)return true;
            receiptReads++;
            Read("replay",new LobbyRequest{matchId=receiptMatch});
            current.receipt=true;
            return true;
        }

        void ReceiveReceipt(LobbyReply reply)
        {
            if(!SameResult(Room,receiptMatch,seat,Frame))
            {
                receiptMatch="";
                return;
            }
            if(!reply.ok&&receiptReads<3&&(reply.code=="TEMP"||reply.code=="RATE"||reply.code=="BUSY"||
                reply.code=="NO_REPLAY"))
            {
                nextReceipt=Now+receiptReads*1.25;
                return;
            }
            Snapshot result=null;
            if(reply.ok&&reply.me?.id==boundPlayer&&!string.IsNullOrEmpty(reply.replay))
            {
                try{result=VerifiedResult(reply.replay);}
                catch(Exception){result=null;}
            }
            receiptMatch="";
            if(result==null)
            {
                Reply?.Invoke("receipt",Failure("RESULT","战报与本局不匹配或暂时不可用"),true);
                return;
            }
            Player=reply.me;
            Stage="finished";Frame=result;
            control=ticket="";
            pending.Clear();faults=failures=0;recheck=false;
            nextRoom=nextIdentity=Now+1;lastGood=Now;
            AppliedView();
            RestoredResult=true;
            Received?.Invoke(result);
        }

        Snapshot VerifiedResult(string text)
        {
            // Read only the header and bounded key list. Never run the replay,
            // leave the room, or take ownership of an opponent's camera.
            var record=JsonUtility.FromJson<ResultKeys>(text);
            var config=record?.config;
            if(record==null||record.version!=1||record.simulation!=Room.rules||record.tick!=Room.ticks||
               record.keys==null||record.keys.Length<1||record.keys.Length>24||config==null||
               config.Validate()!=""||config.tutorial||config.seed!=Room.seed||config.map!=Room.map||
               config.timeLimit!=boundRoom.timeLimit||config.credits!=boundRoom.credits||
               config.victory!=Room.victory||config.seats.Length!=Frame.players.Length)return null;
            var last=record.keys[record.keys.Length-1];
            if(last.hash!=record.hash||last.tick!=record.tick||string.IsNullOrEmpty(last.full))return null;
            var end=FrameCodec.Decode(Convert.FromBase64String(last.full));
            if(!end.ended||end.seat!=-1||end.map!=Room.map||end.seed!=Room.seed||end.tick!=Room.ticks||
               end.winner!=Room.winner||end.victory!=Room.victory||end.players.Length!=config.seats.Length)return null;
            for(int i=0;i<config.seats.Length;i++)
            {
                var info=config.seats[i];
                var atStart=Array.Find(boundRoom.slots,s=>s!=null&&s.seat==i);
                if(atStart==null||atStart.team!=info.team||atStart.faction!=info.faction||
                   atStart.ai!=info.ai||atStart.name!=info.name||Frame.players[i].team!=info.team||
                   end.players[i].team!=info.team||end.players[i].faction!=info.faction)return null;
            }
            if(end.victory==TideLine.Mode)
            {
                if(Room.scores?.Length!=8||end.scores?.Length!=8||end.nodes?.Length!=TideLine.Count)return null;
                for(int i=0;i<8;i++)
                    if(Room.scores[i]!=end.scores[i]||(uint)end.scores[i]>TideLine.Goal)return null;
            }
            else if(end.nodes.Length>0||end.scores.Length>0)return null;

            // Terminal statistics and public scores come from the server. Keep
            // the last already-visible terrain and units for the backdrop. Never
            // expose entities, visibility, occupancy or attacks from the full key.
            end.seat=seat;
            end.entities=new EntityState[Frame.EntityCount];
            if(end.entities.Length>0)Array.Copy(Frame.entities,end.entities,end.entities.Length);
            end.fog=Frame.fog;
            end.blockedCells=Frame.blockedCells;
            end.events=Array.FindAll(end.events??Array.Empty<SimEvent>(),e=>e.kind==EventKind.EconomyDraw);
            return end;
        }
    }
}
