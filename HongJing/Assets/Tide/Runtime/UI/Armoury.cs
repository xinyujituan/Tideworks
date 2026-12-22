using UnityEngine;
using Tide.Sim;
using TMPro;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        GalleryStage gallery;
        Kind galleryKind=Kind.Bastion;
        int gallerySide=-1,modulePage;
        static readonly Kind[] crewOptions={Kind.None,Kind.Guard,Kind.Scout,Kind.Missile,Kind.Engineer,Kind.Medic};
        static readonly string[] rackTabs={"作战单位","空中支援","基地建筑"};
        static readonly Kind[][] racks={
            new[]{Kind.Guard,Kind.Scout,Kind.Engineer,Kind.Missile,Kind.Medic,Kind.Spy,Kind.Sniper,Kind.Carrier,Kind.Modular,
                  Kind.Runner,Kind.Bastion,Kind.Lancer,Kind.Surge,Kind.Weaver,Kind.Rook,Kind.Mender},
            new[]{Kind.Glider,Kind.Wisp,Kind.Tempest,Kind.Rotor,Kind.Jetpack,Kind.Drone,Kind.Harvester},
            new[]{Kind.Core,Kind.Turbine,Kind.Depot,Kind.Barracks,Kind.Yard,Kind.Hangar,Kind.Lab,
                  Kind.Relay,Kind.Beacon,Kind.Workshop,Kind.Spire,Kind.Flak,Kind.House}
        };
        TextMeshProUGUI galleryState;
        string galleryCaption;
        static readonly string[] stances={"待命","行军","瞄准","开火","重伤跛行"};
        static readonly string[] erection={"铺设地基","架设骨架","安装外墙","装配设备","已竣工"};
        void ReleaseGallery()
        {
            gallery?.Dispose();gallery=null;galleryState=null;galleryCaption=null;
        }
        void ChooseModel(Kind id,int faction)
        {
            modulePage=0;galleryKind=id;gallerySide=faction;
            Open(Page.FieldGuide);
        }
        void ShowGallery(float dt)
        {
            gallery.Step(dt);
            string caption=galleryKind==Kind.Modular?CombinedArms.ModuleName(gallery.Crew):
                galleryKind==Kind.House?"驻军据点":galleryKind==Kind.Carrier&&gallery.Action==1?"后舱启闭":
                gallery.Building?erection[gallery.Stage]:galleryKind==Kind.Medic&&(gallery.Action==2||gallery.Action==3)?"战地救治":gallery.Infantry?stances[gallery.Action]:
                gallery.Action==0?"待命":Catalog.Get(galleryKind).air?"侧倾":galleryKind==Kind.Harvester?"卸矿":"炮塔巡转";
            if(galleryCaption==caption)return;
            galleryCaption=caption;galleryState.text=caption;
        }
        void Armoury(float x,float y,float rightX)
        {
            if((uint)gallerySide>=Nations.Count)gallerySide=Game?.View?.UsesNations==true?Game.Me.faction:side;
            gallery??=new GalleryStage(Options.quality==0);
            var crew=galleryKind==Kind.Modular?crewOptions[modulePage]:Kind.None;
            gallery.Load(galleryKind,gallerySide,crew);
            var d=Catalog.Get(galleryKind,gallerySide);
            Color accent=Nations.Family(gallerySide)==0?Mint:Amber;
            ui.Panel(x,y,504,403,C(0x15232e));
            for(int i=0;i<11;i++)
                ui.Fill(x+22+46*i,y+24,1,351,Fade(Steel,.19f));
            for(int i=0;i<8;i++)
                ui.Fill(x+18,y+40+46*i,468,1,Fade(Steel,.19f));
            for(int i=0;i<4;i++)
            {
                bool right=(i&1)!=0,bottom=(i&2)!=0;
                float a=right?481:21,b=bottom?376:23;
                ui.Fill(x+a-(right?13:0),y+b,15,2,accent);
                ui.Fill(x+a,y+b-(bottom?13:0),2,15,accent);
            }
            var viewport=ui.Picture(gallery.Plate,x,y+17,504,360,true);
            viewport.name="检阅窗";
            viewport.gameObject.AddComponent<GalleryGesture>().Move=delta=>gallery?.Drag(delta/ui.Scale);
            galleryState=ui.Label("",x+35,y+30,122,25,15,accent,TextAlignmentOptions.MidlineLeft,true);
            galleryCaption=null;ShowGallery(0);
            ui.Mid("拖动旋转视角",x+127,y+362,250,30,15,Muted);
            ui.Button("自动旋转",x,y+415,120,52,()=>gallery.Toggle(),Deck,Text,Mark.Loop,16);
            ui.Button("放大",x+128,y+415,96,52,()=>gallery.Magnify(),Deck,Text,Mark.Expand,16);
            ui.Button("复位",x+232,y+415,96,52,()=>gallery.Home(),Deck,Text,Mark.Back,16);
            string effect=galleryKind==Kind.House?"环视楼房":galleryKind==Kind.Modular?"切换乘员":galleryKind==Kind.Carrier?"开合舱门":d.building?"演示建造":gallery.Infantry?"切换动作":d.air?"模拟飞行":galleryKind==Kind.Harvester?"演示卸矿":"转动炮塔";
            ui.Button(effect,x+336,y+415,168,52,()=>
            {
                if(galleryKind==Kind.Modular){modulePage=(modulePage+1)%crewOptions.Length;Open(Page.FieldGuide);}
                else if(galleryKind==Kind.House)gallery.Toggle();
                else gallery.Next();
            },accent,Ink,d.building?Mark.Build:d.air?Mark.Wing:Mark.Play,17,true);
            x=rightX;
            CountryButton(gallerySide,x,y,215,48,()=>PickCountry(gallerySide,"各国装备",f=>ChooseModel(galleryKind,f),"检阅该国",true));
            ui.Button("切换国家",x+222,y,216,48,()=>PickCountry(gallerySide,"各国装备",f=>ChooseModel(galleryKind,f),"检阅该国",true),Deck,Mint,Mark.Flag,17,true);
            int rack=d.building?2:d.air||d.kind==Kind.Harvester?1:0;
            for(int m=0;m<racks.Length;m++)
            {
                int page=m;
                float left=x+page*148;
                bool active=rack==page;
                ui.Button(rackTabs[m],left,y+56,142,44,()=>ChooseModel(active?galleryKind:racks[page][0],gallerySide),
                    active?Steel:Deck,active?Text:Muted,page==0?Mark.Tank:page==1?Mark.Wing:Mark.Build,16);
                if(active)ui.Fill(left+36,y+98,70,2,accent);
            }
            for(int i=0;i<racks[rack].Length;i++)
            {
                Kind kind=racks[rack][i];
                int columns=rack==0?8:7;
                float span=441f/columns, a=x+i%columns*span,b=y+113+i/columns*62;
                bool on=kind==galleryKind;
                ui.Button("",a,b,span-5,55,()=>ChooseModel(kind,gallerySide),on?accent:Deck).name="Btn·检阅·"+kind;
                CardImage(kind,gallerySide,a+2,b+5,span-9,45);
                if(on)ui.Fill(a+3,b+51,span-11,3,accent);
            }
            if(d.air)ui.Wrap(galleryKind switch{
                Kind.Drone=>"乌克兰机场专属。点选地面敌人后单次撞击，可被防空火力拦截，无需机位。",
                Kind.Jetpack=>"美国、法国、韩国可训练。建成战车工厂后点兵营，空中移动时可持续射击。",
                Kind.Rotor=>"武装直升机可以悬停射击，不占机场机位。防空车、高射炮和导弹兵都能拦截。",
                Kind.Tempest=>"占同一机场两个机位。每架次发射一枚重型导弹，波及附近地面目标，随后返航补给。",
                _=>"占一个机位。指定目标起飞，弹尽或到达航程上限时返航。巡逻会在补给后重新起飞。"
            },x,y+178,434,60,16,Muted);
            var detail=crew==Kind.None?d:CombinedArms.Module(crew,gallerySide);
            ui.Label(d.name,x,y+242,296,39,23,accent,TextAlignmentOptions.MidlineLeft,true);
            ui.Label(d.kind==Kind.House?"地图据点":d.kind==Kind.Core?"初始建筑":d.cost+" 潮晶",x+286,y+242,152,39,19,Amber,TextAlignmentOptions.MidlineRight,true);
            string desc=galleryKind==Kind.Modular?crew switch {
                Kind.None=>"空车使用机炮。点「切换乘员」检阅五种改装。",
                Kind.Guard=>"装甲步兵登车，双联炮压制地面目标。",
                Kind.Scout=>"侦察兵登车，展开观测设备，扩大视野。",
                Kind.Missile=>"导弹兵登车，升起双联发射器，专门拦截飞机。",
                Kind.Medic=>"医疗兵登车，自动救治附近受伤步兵。",
                _=>"工程兵登车，自动维修友军载具与损坏的武器。"}:d.description;
            if(CollisionRules.CanCrush(galleryKind))
                desc="对步兵每炮 "+Catalog.DirectImpact(d,Catalog.Get(Kind.Guard),true)+" 点基础伤害。\n强行移动可碾压敌方步兵。";
            ui.Wrap(desc,x,y+284,438,53,17,Text);
            ui.Fill(x,y+339,438,1,Steel);
            void Stat(int col,int row,string key,string value)
            {
                float a=x+col*147,b=y+346+row*35;
                ui.Label(key,a,b,55,29,15,Muted);
                ui.Label(value,a+55,b,85,29,17,Text,TextAlignmentOptions.MidlineLeft,true);
            }
            Stat(0,0,"耐久",d.hp.ToString());
            Stat(1,0,"视野",Catalog.Sight(detail,true).ToString());
            Stat(2,0,d.building?"建造":"生产",galleryKind==Kind.House?"驻扎":galleryKind==Kind.Core?"初始":(d.ticks/(float)World.Hz).ToString("0.#")+" 秒");
            Stat(0,1,d.building?"供能":"移速",d.building?d.power.ToString("+0;-0;0"):d.speed.ToString("0.##"));
            Stat(1,1,d.building?"占地":"火力",d.building?d.size+" × "+d.size:detail.damage>0?detail.damage.ToString():"无");
            float reach=Catalog.WeaponReach(detail,true)/(float)CollisionRules.Tile;
            string rangeName=galleryKind==Kind.Medic||crew==Kind.Medic?"救护":
                galleryKind is Kind.Engineer or Kind.Mender||crew==Kind.Engineer?"维修":"射程";
            Stat(2,1,rangeName,reach>0?reach.ToString("0.##"):"无");
            string need=galleryKind==Kind.House?"选步兵，点有驻军标志的空楼":d.building?"":Catalog.Get(d.producer,gallerySide).name;
            if(crew!=Kind.None)need+=" + "+SoldierName(crew);
            if(d.requires!=Kind.None)need+=(need.Length==0?"":" + ")+Catalog.Get(d.requires,gallerySide).name;
            if(d.tech!=0)need+=" + "+Catalog.TechName(d.tech,gallerySide);
            ui.Fill(x,y+418,438,1,Steel);
            ui.Label("前置",x,y+428,55,34,15,Muted);
            bool available=AirOps.Available(gallerySide,galleryKind,true)&&AirOps.Available(gallerySide,crew,true);
            ui.Label(available?(need.Length==0?"无":need):Catalog.Factions[gallerySide]+"未配备    ·    仅供检阅",x+55,y+428,383,34,16,available?accent:Amber);
        }
    }
}
