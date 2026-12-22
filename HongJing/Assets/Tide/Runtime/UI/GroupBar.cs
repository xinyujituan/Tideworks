using UnityEngine;
using TMPro;
using Tide.Sim;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        const float GroupHeight=47;
        sealed class GroupSlot
        {
            public readonly GroupRoster roster=new GroupRoster();
            public UnityEngine.UI.Image plate;
            public TextMeshProUGUI number,total,more;
            public RectTransform art,badge;
            public bool ready,save;
        }

        readonly GroupSlot[] groupBar=new GroupSlot[10];
        readonly Kind[] previewKinds=new Kind[Catalog.Units.Length];
        readonly TextMeshProUGUI[] previewAmounts=new TextMeshProUGUI[Catalog.Units.Length];
        TextMeshProUGUI previewTitle;
        int previewTypes;
        bool previewDirty;
        RectTransform groupPanel;
        int hoverGroup=-1,previewGroup=-1,shownGroup=-1;
        float hoverGroupAt,previewUntil;
        float groupLeft,groupWidth;

        void PreviewGroup(int index)
        {
            previewGroup=index;
            previewUntil=Time.unscaledTime+3;
        }

        void BuildGroupBar()
        {
            groupPanel=null;
            previewTitle=null;
            System.Array.Clear(previewAmounts,0,previewAmounts.Length);
            hoverGroup=previewGroup=shownGroup=-1;
            bool desk=Desktop;
            groupWidth=desk?Mathf.Min(729,W-644):InfoW;
            groupLeft=desk?(W-groupWidth)*.5f:InfoX;
            int slots=Game.Spectating?0:desk?10:Mathf.Clamp((int)((InfoW-3)/63),4,10);
            if(desk&&slots!=0)Plate(groupLeft,H-26-GroupHeight,groupWidth,GroupHeight+12,Mint,true);
            float pitch=desk?(groupWidth-9)/10:Mathf.Min(73,(groupWidth+5)/Mathf.Max(1,slots));
            for(int i=0;i<groupBar.Length;i++)
            {
                groupBar[i]=null;input.GroupSlots[i]=default;
                if(i>=slots)continue;
                int index=i;
                float w=pitch-(desk?3:5);
                var r=new Rect(groupLeft+(desk?6:0)+pitch*i,H-(desk?20:18)-GroupHeight,w,GroupHeight);
                input.GroupSlots[i]=r;
                var slot=groupBar[i]=new GroupSlot();
                slot.plate=ui.Fill(r.x,r.y,w,r.height,Navy,true,"编队"+(i+1));
                var parent=ui.In(slot.plate.rectTransform);
                slot.number=ui.Mid(((i+1)%10).ToString(),1,0,12,18,14,Muted,true);
                slot.total=ui.Label("",16,0,w-19,18,15,Mint,TextAlignmentOptions.MidlineRight,true);
                slot.art=ui.Area("GroupIcons",0,17,w,30);
                slot.badge=ui.Fill(0,0,24,15,Fade(Ink,.94f)).rectTransform;
                ui.In(slot.badge);
                slot.more=ui.Mid("",0,0,24,15,12,Amber,true);
                slot.badge.gameObject.SetActive(false);
                ui.In(parent);
                if(!desk)continue;
                var hover=slot.plate.gameObject.AddComponent<HoverDetails>();
                hover.Enter=()=>{hoverGroup=index;hoverGroupAt=Time.unscaledTime+.15f;};
                hover.Exit=()=>{if(hoverGroup==index)hoverGroup=-1;};
            }
        }

        void RefreshGroups(Snapshot view)
        {
            if(Game.Spectating)return;
            bool save=!Desktop&&Command.IsArmy;
            for(int i=0;i<groupBar.Length;i++)
            {
                var slot=groupBar[i];
                if(slot==null)continue;
                var roster=slot.roster;
                var members=Command.Groups[i];
                var first=roster[0];var second=roster[1];
                bool changed=roster.Read(view,Game.Self,members);
                bool selected=roster.Matches(Command.Selected,members);
                slot.plate.color=selected?Steel:roster.Total==0?Fade(Navy,.94f):Deck;
                slot.number.color=selected?Amber:roster.Total==0?Muted:Text;
                if(!changed&&slot.ready&&(roster.Total!=0||slot.save==save))continue;
                slot.ready=true;
                slot.save=save;
                float width=input.GroupSlots[i].width;
                var tile=new GroupTile(width,roster.Total,roster.Types);
                if(roster.Total==0)
                {
                    slot.total.text=save?"+":"–";
                    BridgeUI.Layout(slot.total.rectTransform,3,12,width-6,30);
                    slot.total.alignment=TextAlignmentOptions.Midline;
                }
                else
                {
                    BridgeUI.Layout(slot.total.rectTransform,width-tile.digits-2,0,tile.digits,18);
                    slot.total.alignment=TextAlignmentOptions.MidlineRight;
                    slot.total.SetText("{0}",(float)roster.Total);
                }
                slot.badge.gameObject.SetActive(roster.Types>2);
                if(roster.Types>2)
                {
                    BridgeUI.Layout(slot.badge,tile.extraX,tile.extraY,tile.extraWidth,15);
                    BridgeUI.Layout(slot.more.rectTransform,0,0,tile.extraWidth,15);
                    slot.more.SetText("+{0}",(float)(roster.Types-2));
                }
                if(shownGroup==i)previewDirty=true;
                if(first==roster[0]&&second==roster[1])continue;
                BridgeUI.Drop(slot.art);
                var old=ui.In(slot.plate.rectTransform);
                slot.art=ui.Area("GroupIcons",0,17,width,30);
                ui.In(slot.art);
                bool mixed=roster.Types>1;
                float size=tile.portrait;
                if(mixed)GroupCard(roster[1],width-size,0,size);
                if(roster.Total>0)GroupCard(roster[0],mixed?0:(width-size)/2,30-size*.75f,size);
                slot.badge.SetAsLastSibling();
                ui.In(old);
            }
        }

        void GroupCard(Kind kind,float x,float y,float width)
        {
            var pic=CardImage(kind,Game.Me.faction,x,y,width,width*.75f);
            // Scouts and guards have similar silhouettes at this scale.
            if(kind!=Kind.Scout&&kind!=Kind.Guard&&pic.texture)return;
            float size=pic.texture?Mathf.Min(13,width*.39f):width*.65f;
            ui.Fill(x,y,size,size,Fade(Ink,.94f));
            ui.Icon(kind==Kind.Guard?Mark.Guard:MarkFor(kind),x,y,size,Mint);
        }

        // All preview graphics ignore raycasts. The original slot is the only input target.
        void UpdateGroupPreview()
        {
            int index=hoverGroup>=0&&Time.unscaledTime>=hoverGroupAt?hoverGroup:
                Time.unscaledTime<previewUntil?previewGroup:-1;
            var roster=index>=0?groupBar[index]?.roster:null;
            if(roster==null||roster.Total==0||Game.Spectating||Command.Blueprint!=Kind.None)
            {
                if(groupPanel&&groupPanel.gameObject.activeSelf)groupPanel.gameObject.SetActive(false);
                return;
            }
            bool reuse=shownGroup==index&&previewTypes==roster.Types;
            if(reuse&&previewDirty)
                for(int j=0;j<roster.Types;j++)if(previewKinds[j]!=roster[j]){reuse=false;break;}
            if(reuse)
            {
                if(previewDirty)UpdateGroupCounts(index,roster);
                if(!groupPanel.gameObject.activeSelf)groupPanel.gameObject.SetActive(true);
                return;
            }
            shownGroup=index;
            if(previewTypes>roster.Types)
                System.Array.Clear(previewAmounts,roster.Types,previewTypes-roster.Types);
            previewTypes=roster.Types;
            BridgeUI.Drop(groupPanel);
            int cols=Mathf.Min(roster.Types,Mathf.Clamp((int)(groupWidth/164),2,4));
            float width=Mathf.Min(groupWidth,cols*185+16);
            float height=36+32*((roster.Types+cols-1)/cols);
            float left=Mathf.Clamp(input.GroupSlots[index].center.x-width*.5f,groupLeft,groupLeft+groupWidth-width);
            groupPanel=ui.Area("GroupRoster",left,H-(Desktop?GroupHeight+115:231)-height,width,height);
            var old=ui.In(groupPanel);
            ui.Fill(0,0,width,height,Fade(Ink,.97f));
            ui.Fill(0,0,3,height,Mint);
            previewTitle=ui.Label("",10,1,width-18,28,14,Mint,TextAlignmentOptions.MidlineLeft,true);
            float cell=(width-12)/cols;
            for(int j=0;j<roster.Types;j++)
            {
                var k=roster[j];
                previewKinds[j]=k;
                float x=8+j%cols*cell,y=29+j/cols*32;
                GroupCard(k,x,y+3,32);
                ui.Label(CurrentDef(k).name,x+35,y,cell-75,30,14,Text).fontSizeMin=10.5f;
                previewAmounts[j]=ui.Label("",x+cell-41,y,28,30,15,Amber,TextAlignmentOptions.MidlineRight,true);
            }
            UpdateGroupCounts(index,roster);
            ui.In(old);
        }
        void UpdateGroupCounts(int index,GroupRoster roster)
        {
            previewDirty=false;
            previewTitle.SetText("编队 {0}    /    {1} 种    ·    {2} 个单位",(float)((index+1)%10),roster.Types,roster.Total);
            for(int j=0;j<roster.Types;j++)previewAmounts[j].SetText("{0}",(float)roster.Count(roster[j]));
        }
    }
}
