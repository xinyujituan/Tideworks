using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        RectTransform facilityActions,repairHere,stopHere,sellHere;
        UnityEngine.UI.Button panelRepair;
        int facilityId;
        float facilityDeckTop;

        bool CanService(in EntityState b) =>
            b.id>0&&b.id==Command.Primary&&Command.Selected.Count==1&&b.owner==Game.Self&&
            b.kind!=Kind.House&&Catalog.Get(b.kind).building&&b.progress==1000&&b.hp>0&&
            ScreenPage==Page.Board&&!cleanView&&!Game.Spectating&&!Game.Over&&!Game.Me.eliminated;

        void ToggleRepair(int id,bool wasRepairing)
        {
            var b=Command.Focus;
            if(b.id==id&&CanService(b)&&b.hp<b.maxHp&&b.repairing==wasRepairing)
                Command.Facility(Op.Repair);
        }

        void CreateFacilityActions(int id,float width,float height)
        {
            // Bind to one selection. A press that began on an old building must
            // never finish on a different one after a selection or page change.
            BridgeUI.Drop(facilityActions);
            facilityId=id;
            facilityActions=BridgeUI.Rect(ui.Base,"FacilityActions",0,0,W,H);
            facilityActions.SetAsFirstSibling();
            var root=ui.In(facilityActions);
            RectTransform ActionButton(string title,Mark icon,Color color,System.Action action)
            {
                var button=ui.Button("",0,0,width,height,action,Navy);
                button.name="Btn·建筑"+title;
                var rect=(RectTransform)button.transform;
                var parent=ui.In(rect);
                float side=height*.5f;
                ui.Icon(icon,10,(height-side)*.5f,side,color);
                ui.Mid(title,side+12,0,width-side-18,height,Desktop?17:20,color,true);
                ui.Fill(0,height-3,width,3,color);
                ui.In(parent);
                return rect;
            }
            repairHere=ActionButton("维修",Mark.Repair,Mint,()=>ToggleRepair(id,false));
            stopHere=ActionButton("停修",Mark.Repair,Amber,()=>ToggleRepair(id,true));
            sellHere=ActionButton("出售",Mark.Bin,Danger,()=>{
                if(Command.Primary==id)ConfirmSale(Command.Focus);
            });
            ui.In(root);
        }

        // Called before the throttled text refresh, including frames where
        // the camera moves but the simulation has not advanced.
        void TrackFacilityActions(in EntityState b)
        {
            bool service=CanService(b);
            bool damaged=service&&b.hp<b.maxHp;
            if(panelRepair)panelRepair.gameObject.SetActive(damaged);
            bool sale=service&&b.kind!=Kind.Core;
            if((!damaged&&!sale)||Command.HasMode)
            {
                if(facilityActions)facilityActions.gameObject.SetActive(false);
                return;
            }
            var anchor=ui.ScreenToUI(Rig.Pixel(b.x,b.z,.8f));
            if(anchor.x<0||anchor.x>W||anchor.y<0||anchor.y>H)
            {
                if(facilityActions)facilityActions.gameObject.SetActive(false);
                return;
            }
            float w=Desktop?92:116,h=Desktop?44:56;
            if(!facilityActions||facilityActions.parent!=ui.Base||facilityId!=b.id)
                CreateFacilityActions(b.id,w,h);
            facilityActions.gameObject.SetActive(true);
            repairHere.gameObject.SetActive(damaged&&!b.repairing);
            stopHere.gameObject.SetActive(damaged&&b.repairing);
            sellHere.gameObject.SetActive(sale);

            // Work in safe-area coordinates, reserving the actual command deck,
            // folded screen gap, minimap and the bottom group/order strip.
            float top=tutorial||Game.Benchmark?(Desktop?182:213):Desktop?65:ui.Split?145:79;
            float bottom=H-(Desktop?145:231);
            float y=Mathf.Clamp(anchor.y-h*.5f,top,bottom-h);
            float stackTop=Mathf.Clamp(anchor.y-h-4,top,bottom-2*h-8);
            float low=damaged&&sale?stackTop+2*h+8:y+h;
            float left=12,right=W-12;
            if(low>H-(Desktop?231:286))
            {
                float map=Desktop?289:240;
                if(Options.mirror)right=W-map;else left=map;
            }
            if(low>facilityDeckTop-8)
            {
                if(Options.mirror)left=DeckX+344*DeckScale+8;else right=DeckX-8;
            }
            float gap=10+.66f*Catalog.Get(b.kind).size/(Rig.UnitsPerPixel*ui.Scale);
            float x1=Mathf.Clamp(anchor.x-gap-w,left,right-w);
            float x2=Mathf.Clamp(anchor.x+gap,left,right-w);
            if(ui.Split)
            {
                if(x1+w>ui.GapStart&&x1<ui.GapEnd)x1=ui.GapStart-w;
                if(x2+w>ui.GapStart&&x2<ui.GapEnd)x2=ui.GapEnd;
            }
            // At an edge keep the building itself tappable. Put both controls
            // on the clear side, stacked only when both actions are available.
            float y2=y;
            if((damaged&&x1+w>anchor.x-6)||(sale&&x2<anchor.x+6))
            {
                if(anchor.x<(left+right)*.5f)x1=x2;else x2=x1;
                if(damaged&&sale)
                {
                    y=stackTop;
                    y2=y+h+8;
                }
            }
            (b.repairing?stopHere:repairHere).anchoredPosition=new Vector2(x1,-y);
            sellHere.anchoredPosition=new Vector2(x2,-y2);
        }
    }
}
