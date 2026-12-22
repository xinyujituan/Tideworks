using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class Battle
    {
        public bool Harbor {get;private set;}
        public bool Column {get;private set;}
        public bool District {get;private set;}
        public bool AirRaid=>District && Options?.seed==FrontierOpening.AirSeed;
        public static Battle StreetBattle(int player,int rival,int difficulty,bool raid=false)
        {
            var match=new Battle(FrontierOpening.Config(player,rival,raid));
            FrontierOpening.Play(match.Simulation,difficulty,raid);
            match.Simulation.FillNetworkView(0,match.View);
            match.seq=match.Me.lastSeq;
            match.District=true;
            return match;
        }
        public static Battle WinterColumn(int player=0,int rival=1,int difficulty=2)
        {
            var match=new Battle(ColumnOpening.Config(player,rival));
            ColumnOpening.Play(match.Simulation,difficulty);
            match.Simulation.FillNetworkView(0,match.View);
            match.seq=match.Me.lastSeq;
            match.Column=true;
            return match;
        }
        // A playable hot start. Both sides pay for and move everything with
        // normal orders. The resulting replay includes the entire opening.
        public static Battle SaltHarbor(int player=0,int rival=1,int difficulty=2)
        {
            var match=new Battle(HarborOpening.Config(player,rival));
            HarborOpening.Play(match.Simulation,difficulty);
            match.Simulation.FillNetworkView(0,match.View);
            match.seq=match.Me.lastSeq;
            match.Harbor=true;
            return match;
        }
    }
    public sealed partial class TideGame
    {
        bool stagingHarbor,stagingColumn,stagingDistrict,stagingRaid;
#if !TIDE_PUBLIC
        bool LaunchHarbor(string[] args)
        {
            if(Array.IndexOf(args,"-tideAirRaid")>=0){AirRaidStart();return true;}
            if(Array.IndexOf(args,"-tideDistrict")>=0){DistrictStart();return true;}
            if(Array.IndexOf(args,"-tideColumn")>=0){ColumnStart();return true;}
            if(Array.IndexOf(args,"-tideHarbor")<0)return false;
            HarborStart();
            return true;
        }
#endif
        void DistrictStart()=>OpenBrief(Brief.District);
        void AirRaidStart()=>OpenBrief(Brief.District,true);
        void HarborStart()=>OpenBrief(Brief.Harbor);
        void ColumnStart()=>OpenBrief(Brief.Winter);
        void StartOpening(bool column,int player,int rival,int difficulty,bool district=false,bool raid=false)
        {
            if(stagingHarbor||restoring!=null)return;
            stagingHarbor=true;
            stagingColumn=column;stagingDistrict=district;
            stagingRaid=district&&raid;
            localName=stagingRaid?"空中突袭":district?"街区突围":column?"雪镇突击":"盐港反击";
            Open(Page.Resuming);
            StartCoroutine(Muster(column,player,rival,difficulty,district,stagingRaid));
        }
        IEnumerator Muster(bool column,int player,int rival,int difficulty,bool district,bool raid)
        {
            var next=Task.Run(()=>district?Battle.StreetBattle(player,rival,difficulty,raid):column?Battle.WinterColumn(player,rival,difficulty):Battle.SaltHarbor(player,rival,difficulty));
            yield return null;
            while(!next.IsCompleted)yield return null;
            stagingHarbor=false;stagingColumn=false;stagingDistrict=false;stagingRaid=false;
            if(next.IsFaulted||next.IsCanceled)
            {
                Debug.LogError(localName+"开场未能完成 "+next.Exception?.GetBaseException().Message);
                if(Game!=null)Open(Game.Over?Page.Result:Page.Pause);
                else{Port();Note("开场准备失败，请尝试快速开战",true);}
                yield break;
            }
            if(Game!=null)RetireSave();
            Begin(next.Result);
            if(raid)
            {
                bool hasPacks=AirOps.FlightTroops(player);
                foreach(var e in Game.View.Renderable())
                {
                    if(e.owner!=Game.Self||Catalog.Get(e.kind).building||e.kind==Kind.Harvester)continue;
                    int group=e.kind switch
                    {
                        Kind.Rotor=>2,Kind.Tempest=>3,Kind.Wisp or Kind.Glider=>4,
                        Kind.Jetpack=>1,_=>!hasPacks&&FleetRenderer.IsInfantry(e.kind)?1:0
                    };
                    Command.Groups[group].Add(e.id);
                }
                Command.Group(hasPacks?1:3,false);
                Rig.DistrictLens(0,0,false,Options.mirror);
                if(!hasPacks)Rig.Seek(new Vector2(69.7f,72.3f),true);
                Note("1 车队    2 "+(hasPacks?"飞行兵":"步兵")+"    3 直升机    4 轰炸机    5 僚机");
                yield break;
            }
            if(district)
            {
                int carrier=0;
                foreach(var e in Game.View.Renderable())
                {
                    if(e.owner!=Game.Self||Catalog.Get(e.kind).building||e.kind==Kind.Harvester)continue;
                    if(e.kind==Kind.Carrier)carrier=e.id;
                    int group=e.kind==Kind.Carrier?1:e.kind==Kind.Modular?2:Catalog.Get(e.kind).air?3:
                        FleetRenderer.IsInfantry(e.kind)?4:0;
                    Command.Groups[group].Add(e.id);
                }
                Rig.DistrictLens(0,0,false,Options.mirror);
                Command.Select(carrier);
                Note(Desktop?"点全部下车   ·   1 装甲    2 运兵车    3 改装车    4 飞机    5 步兵":"点全部下车，再点黄标楼房驻防");
                yield break;
            }
            if(column)Rig.ColumnLens(0,false,Options.mirror);
            else Rig.HarborLens(0,false,Options.mirror);
            Command.Troops(false);
            Command.Groups[0].AddRange(Command.Selected);
            foreach (int id in Command.Selected)
            {
                var member=Game.View.Find(id);
                if(column)
                {
                    int team=member.kind==Kind.Bastion||member.kind==Kind.Surge?1:
                        FleetRenderer.IsInfantry(member.kind)?2:3;
                    Command.Groups[team].Add(id);
                }
                else if(member.kind==Kind.Scout)Command.Groups[2].Add(id);
                else if(member.z<12.72f)Command.Groups[1].Add(id);
            }
            Command.Cancel(true);
            if(column)Note(Desktop?"穿过街口  ·  1 全队    2 坦克    3 步兵    4 支援":"点编队调兵  ·  1 全队    2 坦克    3 步兵    4 支援");
            else Note(Desktop?"敌军抵港    ·    1 作战群      2 后援      3 侦察":"点编队调兵    ·    1 作战群      2 后援      3 侦察");
        }
    }
}
