#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using Tide.Sim;
namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Exercise seat visibility, real inputs, bank switching, formation pickup
        // and the complete objective win/replay on the shipping Windows player.
        IEnumerator LineChecks()
        {
            var cfg=new MatchConfig{map=SnowTown.Id,victory=TideLine.Mode,seed=42019,credits=1800,
                seats=new[]{new Seat{name="白榆",team=2},new Seat{name="灰塔",team=7,faction=1}}};
            var b=new Battle(cfg);
            var w=b.Simulation;
            Begin(b);b.Paused=true;
            var s=b.View;
            var charts=s.nodes;
            Check(charts.Length==7&&charts[0].home==2&&charts[6].home==7&&
                lineDigits[0].text=="0"&&lineDigits[1].text=="0","line sparse team ids and HUD");
            var scout=s.Renderable().First(e=>e.owner==0&&e.kind==Kind.Scout);
            var squad=s.Renderable().Where(e=>e.owner==0&&e.kind==Kind.Guard).Select(e=>e.id).ToArray();
            Check(squad.Length>=1&&!s.Renderable().Any(e=>e.owner==1),"initial line seat hides enemy forces");
            Rig.SetSize(2.4f,true);Rig.Seek(new Vector2(scout.x,scout.z),true);
            yield return null;
            Vector2 click=Rig.Pixel(scout.x,scout.z,.212f);
            Check(Command.Pick(click,false)==scout.id&&Command.Pick(click,true)==scout.id,"select scout by body from both input modes");
            void Move(int[] ids,int node)
            {
                string problem=w.Submit(0,new Cmd{tick=w.Tick,op=Op.Move,ids=ids,x=charts[node].x,z=charts[node].z});
                Check(string.IsNullOrEmpty(problem),"move to "+TideLine.Name(node)+" "+problem);
            }
            void Advance(int tick)
            {
                while(!w.Ended&&w.Tick<tick)w.Step();
                w.FillNetworkView(0,s);
            }
            Move(new[]{scout.id},0);Move(squad,3);
            Rig.SetSize(4.5f,true);
            int commands=Game.Commands;
            for(int pass=0;pass<2;pass++)
            {
                if(pass==1)
                {
                    Options.touchDeck=true;Options.mirror=true;
                    Open(Page.Board);b.Paused=true;
                }
                foreach(int node in new[]{0,1,5,6,2,3,4})
                {
                    string tab=node<2?"己岸泵站":node>=5?"敌岸泵站":TideLine.Name(node);
                    yield return PressUI(tab);
                    var n=s.nodes[node];
                    Check((Rig.Desired-new Vector2(n.x,n.z)).sqrMagnitude<.002f&&Game.Commands==commands,
                        "objective tab "+tab+" "+node+" "+(pass==0?"mouse":"touch layout"));
                }
                Advance(pass==0?140:465);
                var at=s.nodes[pass==0?0:3];
                Rig.Seek(new Vector2(at.x,at.z),true);Rig.SetSize(pass==0?2.8f:5.3f,true);
                yield return null;
                yield return Picture(pass==0?"line-pump":"line-owned",.29f);
            }
            Check(s.nodes[0].linked&&s.nodes[3].linked&&s.nodes[3].owner==2&&s.scores[2]>0&&s.scores[7]==0,
                "connected beacon earns points for correct side");
            Check(lineDigits[0].text==s.scores[2].ToString()&&lineDigits[1].text=="0"&&lineState[1].text=="我 +1",
                "touch HUD agrees with simulated score");
            Options.touchDeck=false;Options.mirror=false;Open(Page.Board);b.Paused=true;
            Check(lineDigits[0].text==s.scores[2].ToString(),"desktop HUD retains score after layout rebuild");
            for(int phase=0;phase<80&&!w.Ended;phase++)
            {
                Advance(w.Tick+100);
                if((phase&3)==3)yield return null;
            }
            yield return null;
            Check(s.ended&&s.winner==2&&s.scores[2]==TideLine.Goal&&ScreenPage==Page.Result,
                "objective victory at exactly 300 with both cores intact");
            yield return Picture("line-result",.15f);
            if(s.ended)
            {
                var replay=new ReplayPlayer(JsonUtility.FromJson<ReplayData>(JsonUtility.ToJson(w.Replay())));
                int k=0;
                while(replay.Step())if((++k%512)==0)yield return null;
                Check(replay.Verified&&replay.World.CopyTeamScores().SequenceEqual(s.scores),"line replay team scores and hash");
                Restart();
                yield return null;
                Check(Game.View.victory==TideLine.Mode&&Game.View.scores.All(x=>x==0)&&Game.View.nodes.All(n=>n.owner<0),
                    "line rematch has no old score or owner");
            }
            RetireSave();Port();yield return null;
        }
    }
}
#endif
