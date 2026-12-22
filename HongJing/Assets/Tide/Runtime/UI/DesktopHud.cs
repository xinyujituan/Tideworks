using UnityEngine;
using Tide.Sim;
using TMPro;
using static Tide.Client.Palette;
using RawImage=UnityEngine.UI.RawImage;
using Button=UnityEngine.UI.Button;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        Texture2D atlas;
        RectTransform readout,details;
        RawImage portrait;
        int portraitIndex=-1;
        TextMeshProUGUI modelName,modelCost,modelTips;
        HoverDetails currentHover;
        float hoverSince;
        bool cleanView;
        bool WantsTouch=>Application.isMobilePlatform||Options.touchDeck;
        bool Desktop=>!WantsTouch&&!ui.Split;
        float DeckScale=>Desktop?.86f:1;
        float StatusW=>Mathf.Min(483,W-613);
        ConsolePlate Plate(float x,float y,float w,float h,Color accent,bool flat=false,bool blocks=true)
        {
            var part=ui.Area("Instrument",x,y,w,h).gameObject.AddComponent<ConsolePlate>();
            part.Accent=accent;part.Flat=flat;part.raycastTarget=blocks;
            return part;
        }
        Rect Crop(int index)
        {
            const float rows=FleetAssembly.CardRows;
            var uv=new Rect(index%8*.125f,1-(index/8+1)/rows,.125f,1f/rows);
            // At 40–70 pixels a full-height rifleman loses the helmet, optics
            // and weapon. Crop the upper body inside the same baked tile.
            if(index is 13 or 14 or 37 or 38 or 71 or 72)
            {
                float portion=index==72?.735f:.631f;
                uv.x+=uv.width*(index==72?.084f:.154f);
                uv.y+=uv.height*(1-portion-.013f);
                uv.size*=portion;
            }
            return uv;
        }
        RawImage CardImage(Kind id,int faction,float x,float y,float w,float h)
        {
            var pic=ui.Picture(null,x,y,w,h);
            BindCard(pic,id,faction);pic.name=id.ToString();
            if(Operations.Special(id))
            {
                float badge=Mathf.Min(22,Mathf.Min(w,h)*.44f);
                ui.Fill(x+w-badge,y,badge,badge,Fade(Ink,.93f));
                ui.Icon(MarkFor(id),x+w-badge+1,y+1,badge-2,id==Kind.Spy?Mint:Amber);
            }
            return pic;
        }
        void BindCard(RawImage picture,Kind kind,int faction)
        {
            // Use the inspected model for the actual nation and crew roster.
            // The illustration sheets have just one generic portrait per kind.
            atlas??=Resources.Load<Texture2D>("Tide/Ensigns");
            if(!atlas){CommandArt.Portrait(picture,kind);return;}
            picture.texture=atlas;
            picture.uvRect=Crop(FleetAssembly.Card(kind,faction));
        }
        void ToggleHud()
        {
            cleanView=!cleanView;
            input.DisableUntilRelease();
            ui.Base.gameObject.SetActive(!cleanView);
            Fleet.HideSignals=cleanView;
            input.Visible=!cleanView;
        }
        void Helm()
        {
            dirty=true;portraitIndex=-1;
            Plate(14,12,356,45,Amber);
            if(!TeamWatchHeader(28,14,328,39))
            {
                HaulShortcut(15,13,125,43);
                ui.Badge(Mark.Quartz,24,23,23,Amber);
                income=ui.Label("",52,14,70,39,21,Amber,TextAlignmentOptions.MidlineLeft,true,"TideCrystals");
                ui.Fill(142,24,1,21,Steel);ui.Badge(Mark.Energy,153,24,21,Mint);
                energy=ui.Label("",182,14,98,39,17,Text,TextAlignmentOptions.MidlineLeft,true,"Grid");
                ui.Fill(267,24,1,21,Steel);ui.Badge(Mark.Units,280,24,21,Muted);
                army=ui.Label("",304,14,68,39,16,Text,TextAlignmentOptions.MidlineLeft,true,"Units");
            }

            float right=W-366;
            bool tidal=Game.View.tideTicks!=0;
            float trim=tidal?0:32;
            Plate(right+trim,12,352-trim,45,Mint);
            if(tidal)ui.Badge(Mark.Clock,right+11,25,18,Muted);
            clock=ui.Label("",right+(tidal?37:46),15,62,37,16,Text,TextAlignmentOptions.MidlineLeft,true);
            forecast=ui.Mid("",right+(tidal?96:105),15,tidal?77:71,37,14,Mint);
            ui.Button(Game.WatchingTeam?"定位队友":Game.View.story.NoBuild?"回小队  Home":"回基地  Home",right+180,17,120,35,()=>Command.Home(),Deck,Mint,null,15,true);
            ui.Button("",right+304,17,41,35,()=>Open(Page.Pause),Deck,Text,Mark.Menu);
            if(StoryBoard)MissionPanel();
            else if(tutorial)
            {
                Plate(14,65,381,109,Amber);
                panelTitle=ui.Label("",31,70,309,34,16,Amber,TextAlignmentOptions.MidlineLeft,true);
                helpText=ui.Wrap("",31,105,343,61,15,Text);
                ui.Button("",350,71,34,29,()=>{tutorial=false;Open(Page.Board);},Navy,Muted,Mark.Cross);
            }
            else if(Game.Benchmark)
            {
                Plate(14,66,408,105,Mint);
                benchStats=ui.Label("",29,70,385,94,15,Mint);
            }
            else if(Game.View.victory==TideLine.Mode)
            {
                float w=Mathf.Min(518,W-775);
                LinePanel((W+4-w)*.5f,12,w,45);
            }
            else
            {
                string objective=Demonstrating?"通关示范    /    "+Game.Map.name:Game.Player!=null?"记录回放     /     "+Game.Map.name:Objective;
                float w=Mathf.Clamp(68+objective.Length*16,246,Mathf.Min(416,W-775));
                objectiveBar=ui.Area("Objective",(W-w)*.5f,12,w,39);
                var parent=ui.In(objectiveBar);
                Plate(0,0,w,39,Amber,true,false);
                ui.Icon(Game.Player!=null?Mark.Play:Mark.Flag,13,10,19,Amber);
                ui.Mid(objective,31,1,w-39,36,15,Text);
                ui.In(parent);
            }

            bool reverse=Options.mirror;
            float map=reverse?W-202:14, bottom=H-14;
            Plate(map,bottom-209,188,209,Mint);
            input.Minimap=new Rect(map+7,bottom-181,174,174);
            ui.Picture(chart.Image,map+7,bottom-181,174,174,true);
            ui.Badge(Mark.Map,map+10,bottom-203,17,Mint);
            radarHeading=ui.Label(Game.Map.name,map+34,bottom-209,115,28,14,Text,TextAlignmentOptions.MidlineLeft,true);
            RadarPanel();
            ui.Fill(map+7,bottom-7,174,1,Line);
            for(int i=0;i<3;i++)ui.Fill(map+151+i*7,bottom-192-i*3,4,3+3*i,Mint);
            if(!Game.Spectating)
            {
                float column=reverse?map-79:map+189;
                Plate(column,bottom-183,78,183,Amber,true);
                void Tool(string title,Mark icon,int i,System.Action click)
                    =>ui.Button(title,column+5,bottom-178+i*44,68,40,click,Deck,Text,icon,13);
                Tool("全军",Mark.Units,0,()=>Command.Troops(false));
                Tool("闲置",Mark.Clock,1,()=>Command.Troops(true));
                Tool("框选",Mark.Group,2,()=>{Command.Box=!Command.Box;dirty=true;});
                Tool("标记",Mark.Outpost,3,()=>Command.SetMode(Op.Ping));
            }
            float left=(W-StatusW)*.5f;
            BuildGroupBar();
            float infoTop=bottom-77-(Game.Spectating?0:GroupHeight+16);
            readout=ui.Area("UnitInfo",left,infoTop,StatusW,77);
            var old=ui.In(readout);
            Plate(0,0,StatusW,77,Mint);
            portrait=CardImage(Kind.Core,0,4,4,88,66);
            focusText=ui.Label("",94,4,StatusW-104,30,16,Text,TextAlignmentOptions.MidlineLeft,true,"Selection");
            orderText=ui.Wrap("",94,35,StatusW-108,38,13.5f,Muted);
            hp=ui.Fill(7,72,0,3,Mint);
            ui.In(old);
            float tipX=reverse?DeckX+344*DeckScale+7:DeckX-306;
            details=ui.Area("Product",tipX,infoTop-163,299,153);
            old=ui.In(details);
            Plate(0,0,299,153,Amber,false,false);
            modelName=ui.Label("",14,8,265,30,17,Text,TextAlignmentOptions.MidlineLeft,true);
            modelCost=ui.Label("",14,41,271,26,14,Amber);
            ui.Fill(14,72,265,1,Line);
            modelTips=ui.Wrap("",14,82,271,64,14,Muted);
            ui.In(old);details.gameObject.SetActive(false);
            SelectionRectangle();
            RefreshHud();
        }
        void SelectionRectangle()
        {
            actions=null;
            // Outline duplicates the entire fill quad four times. Keep the
            // translucent centre independent from its four crisp borders.
            box=ui.Fill(0,0,0,0,Fade(Mint,.17f),false,"SelectionRect").rectTransform;
            var previous=ui.In(box);
            float size=Mathf.Max(1.5f,1.5f/ui.Scale);
            for(int i=0;i<4;i++)
            {
                bool horizontal=i<2;
                float edge=i&1;
                var band=ui.Fill(0,0,0,0,Fade(Mint,.95f),false,"SelectionEdge").rectTransform;
                band.anchorMin=horizontal?new Vector2(0,edge):new Vector2(edge,0);
                band.anchorMax=horizontal?new Vector2(1,edge):new Vector2(edge,1);
                band.pivot=horizontal?new Vector2(.5f,edge):new Vector2(edge,.5f);
                band.anchoredPosition=Vector2.zero;
                band.sizeDelta=horizontal?new Vector2(0,size):new Vector2(size,0);
            }
            ui.In(previous);
            box.gameObject.SetActive(false);
        }
        void Cockpit(EntityState b)
        {
            bool show=b.id>0||Command.HasMode||Game.Player!=null;
            if(readout.gameObject.activeSelf!=show)readout.gameObject.SetActive(show);
            if(show)
            {
                var k=Command.Blueprint!=Kind.None?Command.Blueprint:b.id==0?Kind.Core:b.kind;
                int team=Command.Blueprint!=Kind.None||b.id==0?Game.Me.faction:b.owner<0?0:Game.View.players[b.owner].faction;
                int i=FleetAssembly.Card(k,team);
                if(i!=portraitIndex){BindCard(portrait,k,team);portraitIndex=i;}
            }
        }
        void Inspect(Button button,Def d)
        {
            if(!Desktop)return;
            InspectOnHover(button,()=>
            {
                modelName.text=d.name;
                modelCost.text=d.cost+" 晶     "+RecipeSeconds(d,PlantBonus(d.producer)).ToString("0.#")+" 秒     "+
                    (d.building?"电力  "+(d.power>0?"+":"")+d.power:"耐久  "+d.hp);
                string gate=!d.building&&category>0?"生产设施  "+CurrentDef(d.producer).name:"";
                if(d.requires!=Kind.None)gate+=(gate.Length>0?"  ·  ":"")+"需要"+CurrentDef(d.requires).name;
                if(d.tech!=0)gate+=(gate.Length>0?"  ·  ":"")+"科技 "+Catalog.TechName(d.tech,Game.Me.faction);
                modelTips.text=d.description+(gate.Length>0?"\n"+gate:"");
            });
        }
        void InspectOnHover(Button button,System.Action describe)
        {
            var hover=button.gameObject.AddComponent<HoverDetails>();
            hover.Enter=()=>
            {
                currentHover=hover;hoverSince=Time.unscaledTime;
                if(details)details.gameObject.SetActive(false);
                describe();
            };
            hover.Exit=()=>
            {
                if(currentHover!=hover)return;
                currentHover=null;
                if(details)details.gameObject.SetActive(false);
            };
        }
        void HoverCard()
        {
            if(!currentHover||!details||details.gameObject.activeSelf||Time.unscaledTime-hoverSince<.16f)return;
            details.SetAsLastSibling();
            details.gameObject.SetActive(true);
        }
        void StudioIcon(Def d,Button button)
        {
            int faction=Game.Me.faction;
            bool structure=d.building;
            float w=structure?105:160,h=structure?85:58;
            ui.Fill(1,1,w-2,1,C(0x77939a,.44f));
            ui.Fill(0,h-2,w,2,C(0x071622,.75f));
            if(structure)
            {
                var shot=CardImage(d.kind,faction,2,2,101,72);
                ui.Fill(0,0,80,22,C(0x06131d,.905f));
                var cost=ui.Mid("",0,0,80,22,13.6f,Amber,true);
                AttachCost(d,shot,cost);
                ui.Fill(2,h-24,w-4,22,C(0x05131f,.96f));
                ui.Mid(d.name,1,h-23,w-2,22,14.4f,Text);
            }
            else
            {
                var shot=CardImage(d.kind,faction,2,3,69,52);
                var decoration=ui.Area("兵种标记",0,0,w,h);
                var parent=ui.In(decoration);
                ui.Fill(72,3,1,h-6,C(0x7395a8,.8f));
                if(CombinedArms.Infantry(d.kind))
                {
                    ui.Fill(1,36,19,19,Fade(Ink,.86f));
                    ui.Icon(d.kind==Kind.Guard?Mark.Guard:MarkFor(d.kind),2,37,17,Mint);
                }
                ui.In(parent);
                var title=ui.Label(d.kind==Kind.Drone?"回声无人机":d.name,76,4,82,26,14.5f,Text,TextAlignmentOptions.MidlineLeft,true);
                var cost=ui.Label("",76,29,82,23,13.6f,Amber);
                AttachCost(d,shot,cost);
                if(!Desktop)AttachUndo(d,title,decoration);
                if(Desktop&&category==0)
                {
                    int site=Command.Primary;
                    button.gameObject.AddComponent<CancelLast>().Action=()=>CancelLatest(site,d.kind);
                }
            }
            Inspect(button,d);
        }
    }
}
