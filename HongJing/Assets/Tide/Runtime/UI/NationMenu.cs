using System;
using TMPro;
using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;

namespace Tide.Client
{
    // A country selection is a draft. Previewing a model never writes a seat,
    // changes a saved game, or sends a lobby request.
    public sealed partial class TideGame
    {
        static readonly string[] FlagCodes={"cn","us","ru","gb","fr","de","jp","in","kr","se","br","tr","ua"};
        readonly Texture2D[] flags=new Texture2D[FlagCodes.Length];
        static readonly string[] NationalThemes={
            "工程建设","航空补给","重炮支援","预警协同","轮式机动","重型装甲",
            "电网抢修","前沿补给","工业转产","分散防御","生物能源","无人巡查","蜂群突击"
        };

        // Same art order as FlagCodes. The specialty belongs to the country,
        // independent of the player's team colour or the current gallery model.
        static readonly int[] NationalArt={21,27,9,42,10,13,25,17,22,30,26,18,16};

        sealed class CountryPreview
        {
            internal int choice;
            internal string title,ok,room,revision;
            internal bool inspect;
            internal Page parent;
            internal Kind kind;
            internal Action<int> accept;
        }
        CountryPreview previewCountry;
        bool NetChoosing=>ScreenPage==Page.Country && previewCountry!=null &&
            (previewCountry.parent==Page.Room||previewCountry.parent==Page.Lobby);

        static string CountryName(int id,bool national)=>Catalog.FactionName(id,national);
        void Flag(int id,float x,float y,float width,float height)
        {
            if((uint)id>=(uint)FlagCodes.Length)return;
            var image=flags[id];
            if(!image&&id==Nations.Ukraine)
            {
                var flag=flags[id]=image=new Texture2D(96,64,TextureFormat.RGBA32,false){name="国旗·ua",wrapMode=TextureWrapMode.Clamp};
                var pixels=new Color32[96*64];
                for(int i=0;i<pixels.Length;i++)pixels[i]=i<96*32?new Color32(255,215,0,255):new Color32(0,87,183,255);
                flag.SetPixels32(pixels);flag.Apply(false,true);
            }
            if(!image)image=flags[id]=Resources.Load<Texture2D>("Tide/Flags/"+FlagCodes[id]);
            if(!image)return;
            float scale=Mathf.Min(width/image.width,height/image.height);
            float w=scale*image.width,h=scale*image.height;
            float a=x+(width-w)*.5f,b=y+(height-h)*.5f;
            ui.Fill(a-1,b-1,w+2,h+2,Fade(White,.24f));
            ui.Picture(image,a,b,w,h).name="国旗·"+FlagCodes[id];
        }

        void CountryButton(int id,float x,float y,float w,float h,Action click,string prefix="")
        {
            string label=prefix+Catalog.Factions[id];
            var b=ui.Button("",x,y,w,h,click,Deck);
            b.name="Btn·"+label;
            var parent=ui.In(b.GetComponent<RectTransform>());
            Flag(id,9,6,42,h-12);
            ui.Mid(label,55,0,w>300?89:w-87,h,17,click==null?Muted:Text,true);
            ui.Icon(click!=null?Mark.Arrow:Mark.Lock,w-27,(h-19)/2,19,click!=null?Mint:Muted);
            ui.In(parent);
        }

        void PickCountry(int id,string title,Action<int> accept,string ok="确认选择",bool inspect=false)
        {
            if((Session&&!inspect)||ScreenPage==Page.Country||(uint)id>=Nations.Count)return;
            if(ScreenPage==Page.Room&&link?.Room?.phase!="waiting")return;
            previewCountry=new CountryPreview{choice=id,title=title,inspect=inspect,ok=ok,kind=Kind.Bastion,
                parent=ScreenPage,room=ScreenPage==Page.Room?link.Room.id:"",
                revision=ScreenPage==Page.Room?link.Room.revision:"",accept=accept};
            Open(Page.Country);
        }

        bool SelectionValid()
        {
            var p=previewCountry;
            if(p==null)return false;
            if(p.parent==Page.Lobby)return link?.Player!=null&&link.Room==null;
            if(p.parent!=Page.Room)return true;
            return link?.Player!=null&&link.Room?.phase=="waiting"&&link.Room.id==p.room&&
                   link.Room.revision==p.revision&&!link.RulesBlocked;
        }

        void CancelCountry()
        {
            if(!SelectionValid()){NetHome();return;}
            Open(previewCountry.parent);
        }

        void CommitCountry()
        {
            if(!SelectionValid()){NetHome();NetNotice("房间已变化，请重新选择",true);return;}
            var p=previewCountry;
            if((uint)p.choice>=Nations.Count||Session&&!p.inspect)return;
            if(NetChoosing&&link.Busy){Note("正在更新房间，请稍后确认");return;}
            p.accept(p.choice);
        }

        void CountryMenu()
        {
            var p=previewCountry;
            var v=Sheet(p.title,p.inspect?"仅供检阅    /    不改动出战选择":"开战后锁定国家与盟友    /    禁用核武器",1080,702,CancelCountry);
            float x=v.x+29,y=v.y+102;
            int id=p.choice;
            for(int i=0;i<Nations.Count;i++)
            {
                int country=i;
                float a=x+(i%2)*213,b=y+(i/2)*70;
                bool on=id==country;
                var button=ui.Button("",a,b,205,64,()=>{
                    if(p.choice==country)return;
                    if(p.kind==Kind.Drone&&country!=Nations.Ukraine)p.kind=Kind.Bastion;
                    p.choice=country;Open(Page.Country);
                },on?C(0x1d5059):Deck);
                button.name="Btn·"+Catalog.Factions[i];
                if(on)
                {
                    ui.Fill(a,b,4,64,Mint);
                    ui.Icon(Mark.Check,a+176,b+41,18,Mint);
                }
                Flag(i,a+12,b+10,57,44);
                CommandArt.Icon(ui.Pane,NationalArt[i],a+165,b+(on?4:16),32);
                ui.Label(Catalog.Factions[i],a+79,b+5,93,29,19,on?Mint:Text,TextAlignmentOptions.MidlineLeft,true);
                ui.Label(NationalThemes[i],a+79,b+33,88,26,15,on?Text:Muted);
            }
            ui.Fill(x+437,y,1,478,Steel);
            x+=459;
            ui.Label(Catalog.Factions[id],x,y-6,156,46,29,Text,TextAlignmentOptions.MidlineLeft,true);
            ui.Label(Nations.Ability(id),x+160,y-4,399,43,21,Amber,TextAlignmentOptions.MidlineRight,true);
            bool plant=p.kind==Kind.Yard,drone=p.kind==Kind.Drone;
            var d=Catalog.Get(p.kind,id);
            gallery??=new GalleryStage(Options.quality==0);
            gallery.Load(p.kind,id);
            float top=y+49;
            ui.Panel(x,top,346,248,C(0x15232e));
            var model=ui.Picture(gallery.Plate,x,top,346,248,true);
            model.name="国家装备预览";
            model.gameObject.AddComponent<GalleryGesture>().Move=delta=>gallery?.Drag(delta/ui.Scale);
            ui.Label("拖动旋转",x+11,top+215,105,27,14,Muted);
            float stats=x+360;
            ui.Label(d.name,stats,top,202,43,20,Mint,TextAlignmentOptions.MidlineLeft,true);
            void Stat(int n,int badge,string key,string val)
            {
                float b=top+46+n*40;
                CommandArt.Icon(ui.Pane,badge,stats,b+3,29);
                ui.Label(key,stats+33,b,72,35,16,Muted);
                ui.Label(val,stats+105,b,97,35,17,Text,TextAlignmentOptions.MidlineRight,true);
                ui.Fill(stats,b+36,202,1,Steel);
            }
            Stat(0,24,"造价",d.cost+" 潮晶");
            Stat(1,2,"耐久",d.hp.ToString());
            Stat(2,plant?25:20,plant?"耗电":"单次火力",(plant?-d.power:d.damage).ToString());
            Stat(3,plant?34:10,plant?"建造时间":"移动速度",plant?((float)d.ticks/World.Hz).ToString("0.#")+" 秒":d.speed.ToString("0.##")+" 格/秒");
            Stat(4,plant?13:drone?14:0,plant?"生产类型":drone?"机位":"射程",plant?"地面载具":drone?"不占用":d.range.ToString("0.##")+" 格");
            void Pick(Kind kind){p.kind=kind;Open(Page.Country);}
            float tab=id==Nations.Ukraine?110:169;
            ui.Button("专属坦克",x,top+259,tab,47,()=>Pick(Kind.Bastion),plant||drone?Deck:Mint,plant||drone?Text:Ink,Mark.Tank,17,true);
            ui.Button("战车工厂",x+tab+8,top+259,tab,47,()=>Pick(Kind.Yard),plant?Mint:Deck,plant?Ink:Text,Mark.Foundry,17,true);
            if(id==Nations.Ukraine)
                ui.Button("自爆无人机",x+236,top+259,110,47,()=>Pick(Kind.Drone),drone?Mint:Deck,drone?Ink:Text,Mark.Drone,16,true);
            ui.Button(plant?"施工演示":drone?"飞行演示":"炮塔演示",stats,top+259,202,47,()=>gallery.Next(),Steel,Text,plant?Mark.Build:drone?Mark.Wing:Mark.Aim,17);
            void Point(int n,string key,string val,Color c)
            {
                float b=top+319+n*38;
                ui.Label(key,x,b,74,35,17,c,TextAlignmentOptions.MidlineLeft,true);
                ui.Label(val,x+78,b,484,35,17,Text);
            }
            Point(0,"优势",Nations.Strength(id),Mint);
            Point(1,"代价",Nations.Weakness(id),Amber);
            Point(2,"应对",Nations.Counter(id),Muted);
            ui.Fill(v.x+29,v.y+604,1022,1,Steel);
            ui.Button("取消",v.x+29,v.y+621,186,56,CancelCountry,Deck,Text,Mark.Back);
            ui.Mid(AirOps.InfantryAA(id)?"肩射导弹兵    /    防空车":AirOps.FlightTroops(id)?
                "喷气突击兵    /    双联高射炮    /    防空车":Catalog.Get(Kind.Flak,id).name+"    /    防空车",
                v.x+226,v.y+613,513,33,17,Mint,true);
            ui.Mid(AirOps.Specialty(id),v.x+226,v.y+645,513,31,15,Muted);
            ui.Primary(p.ok,v.x+756,v.y+621,295,56,CommitCountry,Mark.Check);
        }
    }
}
