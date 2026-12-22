using UnityEngine;
using TMPro;
using Tide.Sim;
using static Tide.Client.Palette;
using Image=UnityEngine.UI.Image;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Scores are indexed by team id, not by seat. In a replay the
        // labels follow the current point of view, including nonzero ids.
        readonly TextMeshProUGUI[] lineDigits=new TextMeshProUGUI[2],lineCaption=new TextMeshProUGUI[2],
            lineTitle=new TextMeshProUGUI[3],lineState=new TextMeshProUGUI[3];
        readonly Image[] lineTracks=new Image[2],lineBars=new Image[3],lineRims=new Image[3];
        readonly int[] nextPump=new int[2];
        static readonly string[] lineLetters={"西线","中央","东线"};
        float scoreSpan,stationSpan;

        int Rival(Snapshot s)
        {
            int mine=Game.Me.team;
            foreach(var p in s.players)if(p.team!=mine)return p.team;
            return -1;
        }
        string FinalLine(Snapshot s)
        {
            int mine=Game.Me.team,other=Rival(s);
            return s.victory!=TideLine.Mode||other<0?"":
                "   /   潮线   "+(mine+1)+" 队   "+LineScore(s.scores,mine,other)+"   "+(other+1)+" 队";
        }
        void LinePanel(float x,float y,float w,float h)
        {
            var panel=ui.Area("TideLine",x,y,w,h);
            var root=ui.In(panel);
            ui.Fill(0,0,w,h,Fade(Ink,.94f),true,"Line");
            float flank=Mathf.Clamp(w*.209f,57,115);
            scoreSpan=flank-12;
            float step=(w-2*flank)/3;
            stationSpan=step-5;
            for(int i=0;i<2;i++)
            {
                int side=i;
                float pos=i==0?0:w-flank;
                var tab=ui.Button("",pos,0,flank,h,()=>FindPump(side),Navy);
                tab.name=side==0?"Btn·己岸泵站":"Btn·敌岸泵站";
                lineDigits[i]=ui.Mid("",pos,0,flank,h*.59f,20,Text,true);
                lineCaption[i]=ui.Mid("",pos,h*.52f,flank,h*.43f,12,Muted);
                ui.Fill(pos+6,h-3,scoreSpan,2,Steel);
                lineTracks[i]=ui.Fill(pos+6,h-3,0,2,Text);
            }
            for(int i=0;i<3;i++)
            {
                int station=i+2;
                float pos=flank+step*i;
                var tab=ui.Button("",pos+1,1,step-2,h-2,()=>LocateStation(station),Deck);
                tab.name="Btn·"+TideLine.Name(station);
                lineRims[i]=ui.Fill(pos+2,0,stationSpan,2,Muted);
                lineTitle[i]=ui.Mid(lineLetters[i],pos,1,step,h*.54f,15,Text,true);
                lineState[i]=ui.Mid("",pos,h*.5f,step,h*.42f,12,Muted);
                lineBars[i]=ui.Fill(pos+2,h-3,0,3,Amber);
            }
            ui.In(root);
            UpdateLine(Game.View);
        }
        void FindPump(int side)
        {
            var s=Game.View;
            if(s.nodes==null||s.nodes.Length!=TideLine.Count)return;
            int team=side==0?Game.Me.team:Rival(s);
            int start=s.nodes[0].home==team?0:5;
            LocateStation(start+nextPump[side]);
            nextPump[side]^=1;
        }
        void LocateStation(int index)
        {
            var s=Game.View;
            if(s.nodes==null||(uint)index>=s.nodes.Length)return;
            var n=s.nodes[index];
            Rig.Seek(new Vector2(n.x,n.z));
            Fleet.Pulse(n.x,n.z,LineTint(n.owner,Game.Me.team,Options.accessible),TideLine.Radius,.8f);
            string intro=n.contested?"交战中，暂停产出":n.owner<0?"地面作战单位驻守 6 秒占领":
                !n.linked?"断供，需连通己岸泵站":n.beacon?"连通中，每秒 1 分":"连通中，每人每秒 "+TideLine.PumpCredits+" 潮晶";
            Note(TideLine.Name(index)+"   /   "+intro);
        }
        void UpdateLine(Snapshot s)
        {
            if(s.victory!=TideLine.Mode||!lineDigits[0]||s.nodes==null||
                s.nodes.Length!=TideLine.Count||s.scores==null)return;
            int mine=Game.Me.team,other=Rival(s);
            for(int i=0;i<2;i++)
            {
                int team=i==0?mine:other;
                if((uint)team>=s.scores.Length)continue;
                int points=s.scores[team];
                Color tint=LineTint(team,mine,Options.accessible);
                lineDigits[i].SetText("{0}",(float)points);
                lineDigits[i].color=lineTracks[i].color=tint;
                lineTracks[i].rectTransform.sizeDelta=new Vector2(scoreSpan*points/TideLine.Goal,2);
                lineCaption[i].SetText("{0}队 / {1}",(float)team+1,(float)TideLine.Goal);
            }
            for(int i=0;i<3;i++)
            {
                var node=s.nodes[2+i];
                var tint=LineTint(node.owner,mine,Options.accessible);
                lineRims[i].color=lineTitle[i].color=tint;
                lineState[i].color=node.contested?Amber:node.captor>=0?LineTint(node.captor,mine,Options.accessible):tint;
                if(node.contested)lineState[i].text="交战";
                else if(node.progress>0)lineState[i].SetText(node.captor==mine?"我 {0}%":"敌 {0}%",(float)(100*node.progress/TideLine.CaptureTicks));
                else lineState[i].text=node.owner<0?"空置":node.linked?(node.owner==mine?"我 +1":"敌 +1"):(node.owner==mine?"我断供":"敌断供");
                lineBars[i].color=lineState[i].color;
                lineBars[i].rectTransform.sizeDelta=new Vector2(stationSpan*node.progress/TideLine.CaptureTicks,3);
            }
        }
        void LineAlert(Snapshot s,SimEvent e)
        {
            if((uint)e.owner>=s.players.Length||(uint)e.target>=TideLine.Count)return;
            int team=s.players[e.owner].team;
            bool own=team==Game.Me.team;
            bool cut=e.kind==EventKind.LineCut;
            if(!own&&e.kind!=EventKind.LineCaptured)return;
            if(own)sound.Radio.Report(cut?"Alert_Supply":e.kind==EventKind.LineRestored?"SupplyBack":"Field_Capture");
            Fleet.Pulse(e.x,e.z,cut?Amber:LineTint(team,Game.Me.team,Options.accessible),TideLine.Radius,.85f);
            string label=TideLine.Name(e.target);
            if(cut)Note(label+"断供，夺回己岸泵站",true);
            else if(e.kind==EventKind.LineRestored)Note(label+"恢复供给");
            else
            {
                if(own)sound.Play(Cue.Beacon);
                Note((own?"我方占领":"敌方占领")+label);
            }
        }
    }
}
