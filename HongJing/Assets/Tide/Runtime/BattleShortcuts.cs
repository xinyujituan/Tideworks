using UnityEngine;
using Tide.Sim;
namespace Tide.Client
{
    public sealed partial class CommandPost
    {
        internal void Message(string text)=>Feedback?.Invoke(text,false);
        internal bool OnlyTrucks
        {
            get
            {
                if(!Frame.UsesManeuvers||!IsArmy||Selected.Count==0)return false;
                foreach(int id in Selected)
                {
                    var e=Frame.Find(id);
                    if(e.kind!=Kind.Harvester||e.owner!=Battle.Self)return false;
                }
                return true;
            }
        }
        internal void ResumeHarvest()
        {
            if(!OnlyTrucks)return;
            var ids=new int[Selected.Count];
            Selected.CopyTo(ids);
            if(!Submit(new Cmd{op=Op.Harvest,kind=Kind.Harvester,ids=ids}))return;
            Cancel();
            Message("恢复自动采矿，有货的矿车先交矿");
        }
        bool HasMiner()
        {
            if(!IsArmy)return false;
            foreach(int id in Selected)if(Frame.Find(id).kind==Kind.Harvester)return true;
            return false;
        }
        internal void DriveThrough(Vector2 point,int id,bool append)
        {
            var target=Frame.Find(id);
            if(CollisionRules.IsFoot(target.kind)&&target.owner>=0&&
                Frame.players[target.owner].team!=Battle.Me.team)
            {
                foreach(int unit in Selected)
                {
                    var tank=Frame.Find(unit);
                    if(!CollisionRules.CanCrush(tank.kind))continue;
                    // Continue past the clicked soldier. Only a physical
                    // contact resolved by the authority can cause damage.
                    point=new Vector2(target.x,target.z);
                    point+=(point-new Vector2(tank.x,tank.z)).normalized*2.4f;
                    point.x=Mathf.Clamp(point.x,0,Battle.Map.width-1);
                    point.y=Mathf.Clamp(point.y,0,Battle.Map.height-1);
                    break;
                }
            }
            Order(Op.Move,point,0,append);
        }
        bool OnScreen(EntityState e)
        {
            var p=Camera.Pixel(e.x,e.z,Catalog.Get(e.kind).air?FleetRenderer.Altitude(e):.32f);
            return p.x>=0&&p.x<Screen.width&&p.y>=0&&p.y<Screen.height;
        }
        internal void MatchSelection(bool map,bool add,bool army=false,bool hurt=false)
        {
            if(!army&&!IsArmy){Message("先选中要扩选的兵种");return;}
            ulong kinds=0;
            if(!army)foreach(int id in Selected)kinds|=1UL<<(int)Frame.Find(id).kind;
            bool any=false;
            foreach(var e in Frame.Renderable())
            {
                if(e.owner!=Battle.Self||Catalog.Get(e.kind).building||
                    (army?e.kind==Kind.Harvester:(kinds&(1UL<<(int)e.kind))==0)||
                    hurt&&e.hp>=e.maxHp&&e.weaponDamage==0||!map&&!OnScreen(e))continue;
                if(!any)
                {
                    boardingTarget=0;ramp=0;
                    if(!add||!IsArmy)Selected.Clear();
                    any=true;
                }
                Selected.Add(e.id);
            }
            if(any){Notify();Picked?.Invoke(Focus);}
            else Message(hurt?"画面内没有受损部队":map?"没有符合条件的部队":"画面内没有符合条件的部队，双击可选全图");
        }
        internal void NextUnit(bool reverse)
        {
            int best=0,wrap=0;
            foreach(var e in Frame.Renderable())
            {
                if(e.owner!=Battle.Self||Catalog.Get(e.kind).building)continue;
                if(wrap==0||(reverse?e.id>wrap:e.id<wrap))wrap=e.id;
                if((reverse?e.id<Primary:e.id>Primary)&&(best==0||(reverse?e.id>best:e.id<best)))best=e.id;
            }
            if(best==0)best=wrap;
            if(best==0){Message("没有可切换的单位");return;}
            Cancel();Select(best);Camera.Seek(Subject(Focus));
        }
    }
}
