using Tide.Sim;
using UnityEngine;
using TMPro;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        static readonly Mark[] fieldTabs={Mark.Group,Mark.Flag,Mark.Tank,Mark.Wing,Mark.Eye,Mark.Truck};
        static readonly Kind[] groundIndex={
            Kind.Scout,Kind.Guard,Kind.Engineer,Kind.Missile,Kind.Sniper,Kind.Spy,Kind.Runner,
            Kind.Bastion,Kind.Lancer,Kind.Surge,Kind.Carrier,Kind.Modular,Kind.Medic};
        static readonly Kind[] supportIndex={
            Kind.Glider,Kind.Wisp,Kind.Tempest,Kind.Rotor,Kind.Jetpack,Kind.Drone,
            Kind.Weaver,Kind.Flak,Kind.Rook,Kind.Mender,Kind.Harvester};

        void FieldRoster(float x,float y,float right,bool ground)
        {
            var units=ground?groundIndex:supportIndex;
            int country=Game?.View?.UsesNations==true?Game.Me.faction:side;
            if((uint)country>=Nations.Count)country=0;
            ui.Icon(Mark.Flag,x,y+1,21,Mint);
            ui.Label(Catalog.Factions[country]+"  /  "+(ground?"步兵与战车":"航空与支援"),x+30,y,365,24,16,Text);
            ui.Label("点图检阅装备与前置条件",right+32,y,435,24,15,Muted,TextAlignmentOptions.MidlineRight);
            for(int i=0;i<units.Length;i++)
            {
                Kind kind=units[i];
                var d=Catalog.Get(kind,country);
                float left=i%2==0?x:right,top=y+35+i/2*(ground?64:75);
                bool available=AirOps.Available(country,kind,true);
                var row=ui.Button("",left,top,470,ground?61:71,()=>{compendiumPage=4;ChooseModel(kind,country);},Deck);
                row.name="Btn·图鉴·"+kind;
                var old=ui.In(row.GetComponent<RectTransform>());
                ui.Fill(2,2,105,ground?57:67,C(0x294959));
                ui.Fill(2,2,3,ground?57:67,available?Mint:Muted);
                var image=CardImage(kind,country,8,2,97,ground?57:67);
                if(!available)image.color=C(0x9da8ae,.73f);
                ui.Fill(6,ground?35:45,23,23,Fade(Ink,.87f));
                ui.Icon(kind==Kind.Guard?Mark.Helmet:MarkFor(kind),9,ground?38:48,17,available?Mint:Muted);
                ui.Label(d.name,117,3,177,32,18,available?Text:Muted,TextAlignmentOptions.MidlineLeft,true);
                if(available)
                {
                    ui.Icon(Mark.Quartz,303,10,18,Amber);
                    ui.Label(d.cost.ToString(),326,5,53,29,15,Amber);
                    ui.Icon(Mark.Guard,379,10,18,Mint);
                    ui.Label(d.hp.ToString(),404,5,54,29,15,Mint);
                }
                else ui.Label("本国未配备",305,5,145,29,15,Amber,TextAlignmentOptions.MidlineRight);
                string line=kind switch
                {
                    Kind.Spy=>"潜入敌方发电站、精炼厂或雷达站。侦察兵与通电雷达可以识破。",
                    Kind.Sniper=>"远射地面步兵，装填慢。需要前排保护。",
                    Kind.Drone=>"乌克兰专属。手动指定地面敌军，一次性撞击，防空火力可拦截。",
                    _=>d.description
                };
                if(CollisionRules.CanCrush(kind))
                {
                    var guard=Catalog.Get(Kind.Guard,country);
                    int impact=Catalog.DirectImpact(d,guard,true);
                    int hits=(guard.hp+impact-1)/impact;
                    line=(kind==Kind.Runner?"机动突击":"重甲攻坚")+"，可碾压敌兵。\n对满血装甲步兵 "+impact+" 点 / 炮，需 "+hits+" 炮。";
                }
                ui.Wrap(line,117,ground?26:29,340,ground?34:41,14,available?Text:Muted);
                ui.In(old);
            }
        }
    }
}
