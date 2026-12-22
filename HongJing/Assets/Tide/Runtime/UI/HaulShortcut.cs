using Tide.Sim;
using UnityEngine;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // All state comes from the player's own visible snapshot. This button
        // only changes selection and camera, never the truck's current order.
        int deliveryTick;
        Glyph haulIndicator;
        bool deliveryGap;
        void HaulShortcut(float x,float y,float w,float h)
        {
            haulIndicator=null;deliveryGap=false;
            if(Game.Spectating||!Game.View.UsesManeuvers)return;
            var tile=ui.Button("",x,y,w,h,LocateTruck,Fade(Deck,.09f));
            tile.name="Btn·轮选矿车";
            InspectOrder(tile,12);
            float size=Desktop?15:18;
            haulIndicator=ui.Icon(Mark.Truck,x+w-size-2,y+h-size-4,size,Muted);
        }

        void HaulStatus(Snapshot frame)
        {
            if(!haulIndicator)return;
            bool late=frame.tick-deliveryTick>=60*World.Hz||frame.UsesRefinerySlots&&!HasRefinery(frame);
            if(deliveryGap==late)return;
            deliveryGap=late;
            haulIndicator.Type=late?Mark.Alert:Mark.Truck;
            haulIndicator.color=late?Amber:Muted;
        }

        bool HasRefinery(Snapshot frame,int except=0)
        {
            foreach(var e in frame.Renderable())
                if(e.owner==Game.Self&&e.kind==Kind.Depot&&e.id!=except&&e.progress==1000)return true;
            return false;
        }

        void LocateTruck()
        {
            if(Game==null||Game.Spectating||Game.Over)return;
            if(Command.Blueprint!=Kind.None){Note("请先确认或取消建造");return;}
            var snap=Game.View;
            int cursor=Command.Focus.kind==Kind.Harvester?Command.Primary:0;
            int count=0,loaded=0;
            bool drop=false,core=false;
            EntityState first=default,next=default,priority=default;
            foreach(var e in snap.Renderable())
            {
                if(e.owner!=Game.Self)continue;
                if(e.kind==Kind.Core)core=true;
                if((e.kind==Kind.Depot||!snap.UsesRefinerySlots&&e.kind==Kind.Core)&&e.progress==1000)drop=true;
                if(e.kind!=Kind.Harvester)continue;
                count++;
                if(e.cargo>0)loaded++;
                if(first.id==0||e.id<first.id)first=e;
                if(e.id>cursor&&(next.id==0||e.id<next.id))next=e;
                if(e.idle||e.order==Op.Harvest&&e.lastAction>=0&&snap.tick-e.lastAction>=30*World.Hz)
                {
                    if(priority.id==0||e.idle&&!priority.idle||
                       e.idle==priority.idle&&e.lastAction<priority.lastAction)priority=e;
                }
            }
            if(count==0){Note(core?"暂无矿车，点指挥核心生产":"暂无矿车，指挥核心已失守");return;}
            var truck=cursor==0&&priority.id!=0?priority:next.id!=0?next:first;
            Command.Cancel();
            Command.Select(truck.id);
            construction=compact=false;
            category=0;
            Rig.Seek(new Vector2(truck.x,truck.z));
            if(!drop)Note("暂无可用精炼厂，请先建厂卸矿");
            else if(truck.idle)Note("矿车闲置，点自动采矿或指定矿");
            else if(deliveryGap)Note("已过 60 秒未交矿，检查路线和余矿");
            else Note("矿车 "+count+" 辆，载货 "+loaded+" 辆  ·  再点切换");
        }
    }
}
