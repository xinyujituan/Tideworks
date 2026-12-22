using System;
using System.Collections.Generic;
using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;

namespace Tide.Client
{
    // Never keep a reference to a simulated Actor. Only screen-visible, filtered entities are pickable.
    public sealed partial class CommandPost
    {
        public readonly Battle Battle;
        public readonly CommandCamera Camera;
        public readonly HashSet<int> Selected=new HashSet<int>();
        public readonly List<int>[] Groups=new List<int>[10];
        public readonly List<int> Nearby=new List<int>();
        readonly FleetRenderer scene;
        public event Action<string,bool> Feedback;
        public event Action Changed;
        internal event Action<int> GroupUsed;
        public event Action<EntityState> Picked;
        public Op Mode{get;private set;}
        public Kind Blueprint{get;private set;}
        internal int PlanNumber{get;private set;}
        public Vector2 Site{get;private set;}
        public string Problem {get;private set;}="";
        public bool NarrowLane {get;private set;}
        public bool CutsLane {get;private set;}
        public int MineGap {get;private set;}=4;
        int previewGap=4;
        LanePreview vehicleLanes;
        int previewTick=-1,previewCount;
        Kind previewKind;
        Vector2 previewSite;
        bool previewCuts;
        public int Primary {get;private set;}
        public bool Multi,Remove,Box,Chain;
        public Snapshot Frame=>Battle.View;
        public EntityState Focus=>Frame.Find(Primary);
        public bool IsBuilding=>Primary!=0&&Catalog.Get(Focus.kind).building;
        internal bool CanSetRally
        {
            get
            {
                var b=Focus;
                return b.id!=0&&b.owner==Battle.Self&&b.progress==1000&&
                    (b.kind==Kind.Core||b.kind==Kind.Barracks||b.kind==Kind.Yard||
                     b.kind==Kind.Workshop||b.kind==Kind.Hangar);
            }
        }
        public bool IsArmy=>Primary!=0&&Focus.owner==Battle.Self&&!Catalog.Get(Focus.kind).building&&Focus.kind!=Kind.Ore;
        public bool HasMode=>Blueprint!=Kind.None||Mode!=Op.None||Box||Multi||Remove||Chain;
        int lastGroup=-1;
        float recallTime;
        readonly Predicate<int> gone;
        public CommandPost(Battle match,CommandCamera rig,FleetRenderer renderer)
        {
            Battle=match;Camera=rig;scene=renderer;
            gone=Gone;
            for(int i=0;i<10;i++)Groups[i]=new List<int>();
        }
        bool Gone(int id)=>Frame.Find(id).id==0;
        // IDs from disk are hints. Use only living, owned entries in the freshly
        // accepted frame. No target, blueprint, pending input or queue is restored here.
        internal void RestoreSelection(int lead,int[] selected,Detachment[] groups)
        {
            Cancel(true);
            var seen=new HashSet<int>();
            for(int j=0;j<Groups.Length;j++)
            {
                var group=Groups[j];group.Clear();seen.Clear();
                foreach(int id in groups[j].members)
                {
                    var e=Frame.Find(id);
                    if(e.id>0&&e.owner==Battle.Self&&!Catalog.Get(e.kind).building&&seen.Add(id))group.Add(id);
                }
            }
            foreach(int id in selected)
            {
                var e=Frame.Find(id);
                if(e.id==0||e.owner!=Battle.Self)continue;
                if(Catalog.Get(e.kind).building)
                {
                    if(selected.Length==1)Selected.Add(id);
                    continue;
                }
                Selected.Add(id);
            }
            Primary=Selected.Contains(lead)?lead:0;
            Notify();
        }
        public void Refresh()
        {
            ReselectSquad();
            if((Selected.RemoveWhere(gone)|Nearby.RemoveAll(gone))>0)
            {
                if(Selected.Count==0&&boardingTarget!=0)
                {
                    var carrier=Frame.Find(boardingTarget);
                    if(carrier.owner==Battle.Self&&carrier.manifest!=0) Selected.Add(carrier.id);
                    boardingTarget=0;
                }
                Notify();
            }
            for(int i=0;i<Groups.Length;i++)Groups[i].RemoveAll(gone);
            if(Blueprint!=Kind.None) Preview(Site);
        }
        public void Notify()
        {
            if(!Selected.Contains(Primary)){Primary=0;foreach(int id in Selected){Primary=id;break;}}
            Changed?.Invoke();
        }
        public void Cancel(bool clear=false)
        {
            Mode=Op.None;Blueprint=Kind.None;Box=Multi=Remove=Chain=false;Problem="";NarrowLane=CutsLane=false;MineGap=4;
            Nearby.Clear();
            if(clear){Selected.Clear();boardingTarget=0;ramp=0;}
            Notify();
        }
        public void SetMode(Op op)
        {
            if(!IsArmy && op!=Op.Ping && op!=Op.Rally){Feedback?.Invoke("请先选择己方部队",true);return;}
            Blueprint=Kind.None; NarrowLane=CutsLane=false;MineGap=4; Box=false;
            if(op==Op.Board){Remove=Multi=Chain=false;}
            Mode=Mode==op?Op.None:op;
            Notify();
        }
        internal Kind SpecialSelection
        {
            get
            {
                if(!IsArmy||!Operations.Special(Focus.kind))return Kind.None;
                Kind k=Focus.kind;
                foreach(int id in Selected)if(Frame.Find(id).kind!=k)return Kind.None;
                return k;
            }
        }
        internal Op PrimaryOrder=>SpecialSelection switch
        {
            Kind.Spy=>Op.Infiltrate, Kind.Drone=>Op.Attack, _=>Op.AttackMove
        };
        public void Plan(Kind kind)
        {
            if(Battle.Spectating)return;
            if(Frame.story.NoBuild){Feedback?.Invoke("小队行动，无法建造",false);return;}
            Cancel();
            ++PlanNumber;
            Blueprint=kind;
            var p=Camera.Center;
            // Prefer a clear approach near the centre, but keep the first
            // legal choice in tight quarters. Manual sites remain unrestricted.
            var placement=Battle.Placement;
            int fallbackAt=-1,tests=0;
            var fallback=p;
            for(int j=0;j<12 && (fallbackAt<0||j<=fallbackAt+3);j++)
            {
                // A vacant site near the viewport centre is a useful initial touch target.
                for(int z=-j;z<=j;z++)
                for(int x=-j;x<=j;x++)
                {
                    if(Math.Abs(x)!=j&&Math.Abs(z)!=j)continue;
                    if(Rules.CanBuild(Battle.Map,placement,kind,p.x+x,p.y+z)!="")continue;
                    var tx=Rules.Snap(p.x+x);
                    var tz=Rules.Snap(p.y+z);
                    bool cramped=CrowdsLane(placement,kind,tx,tz);
                    if(!cramped&&placement.UsesManeuvers)
                    {
                        // Bound the work on a crowded map even when every legal
                        // candidate would sever a road.
                        if(++tests>12){Preview(fallback);Notify();return;}
                        vehicleLanes??=new LanePreview(Battle.Map);
                        cramped=vehicleLanes.Cuts(placement,kind,tx,tz);
                    }
                    if(cramped)
                    {
                        if(fallbackAt<0){fallback=p+new Vector2(x,z);fallbackAt=j;}
                        continue;
                    }
                    p+=new Vector2(x,z);Preview(p);Notify();return;
                }
            }
            Preview(fallback);Notify();
        }
        static bool ServicePoint(Kind k)=>k==Kind.Core||k==Kind.Ore||k==Kind.Depot||
            k==Kind.Yard||k==Kind.Workshop||k==Kind.Barracks;
        // Measure the actual empty cells between facing walls. A diagonal
        // corner alone isn't a road, and no extra hidden tile is queried.
        internal static bool CrowdsLane(Snapshot frame,Kind kind,int x,int z)=>LaneGap(frame,kind,x,z)<2;
        internal static int LaneGap(Snapshot frame,Kind kind,int x,int z)
        {
            if(!frame.UsesManeuvers||kind==Kind.None)return 4;
            bool factory=ServicePoint(kind);
            int r=Catalog.Get(kind).size/2;
            int best=4;
            for(int i=0;i<frame.EntityCount;i++)
            {
                ref readonly var e=ref frame.entities[i];
                if(e.kind!=Kind.Ore && !Catalog.Get(e.kind).building)continue;
                if(!factory&&!ServicePoint(e.kind))continue;
                int gap=r+Catalog.Get(e.kind).size/2;
                int h=Math.Abs(Rules.Snap(e.x)-x)-gap;
                int v=Math.Abs(Rules.Snap(e.z)-z)-gap;
                if(h>0&&v>0)continue;
                int width=Math.Max(h,v)-1;
                if(width<0||width>=best)continue;
                // A 2-3 tile road works in one direction. Only flag passing
                // space at a working entrance, not along every factory wall.
                if(width<2 || kind==Kind.Depot || e.kind==Kind.Depot || e.kind==Kind.Ore)
                    best=width;
                if(best==0)return 0;
            }
            return best;
        }
        public void Preview(Vector2 point)
        {
            Site=new Vector2(Rules.Snap(point.x),Rules.Snap(point.y));
            var placement=Battle.Placement;
            Problem=Rules.CanBuild(Battle.Map,placement,Blueprint,Site.x,Site.y);
            NarrowLane=CutsLane=false;MineGap=4;
            if(Problem.Length==0&&placement.UsesManeuvers)
            {
                if(previewSite!=Site||previewKind!=Blueprint||previewTick!=placement.tick||previewCount!=placement.EntityCount)
                {
                    vehicleLanes??=new LanePreview(Battle.Map);
                    previewCuts=vehicleLanes.Cuts(placement,Blueprint,(int)Site.x,(int)Site.y);
                    previewGap=LaneGap(placement,Blueprint,(int)Site.x,(int)Site.y);
                    previewTick=placement.tick;previewCount=placement.EntityCount;
                    previewSite=Site;previewKind=Blueprint;
                }
                CutsLane=previewCuts;
                NarrowLane=CutsLane||previewGap<2;
                if(!NarrowLane)MineGap=previewGap;
            }
        }
        public bool Confirm()
        {
            if(Blueprint==Kind.None)return false;
            if(Problem.Length!=0){Feedback?.Invoke(Problem,true);return false;}
            var sent=Submit(new Cmd{op=Op.Build,kind=Blueprint,x=Site.x,z=Site.y});
            if(sent)Cancel();
            return sent;
        }
        public bool Submit(Cmd cmd)
        {
            string reason=Battle.Submit(cmd);
            if(!string.IsNullOrEmpty(reason)){Feedback?.Invoke(reason,true);return false;}
            scene.MarkOrder(cmd);
            if(cmd.op==Op.Move||cmd.op==Op.AttackMove||cmd.op==Op.Patrol||cmd.op==Op.Rally||cmd.op==Op.Build||(cmd.op==Op.Harvest&&cmd.target>0)||cmd.op==Op.Attack||cmd.op==Op.Infiltrate||cmd.op==Op.ForceFire)
                scene.Pulse(cmd.x,cmd.z,cmd.op==Op.Attack||cmd.op==Op.AttackMove||cmd.op==Op.ForceFire?Danger:Mint);
            if(cmd.op==Op.Sell||cmd.op==Op.Research)Notify();
            return true;
        }
        public bool Facility(Op op,Kind recipe=Kind.None,int index=0) =>
            Submit(new Cmd{ids=new[]{Primary},op=op,kind=recipe,index=index});
        public void Order(Op op,Vector2 point=default,int id=0,bool append=false)
        {
            if(!IsArmy&&op!=Op.Ping&&op!=Op.Rally){Feedback?.Invoke("请先选择部队",true);return;}
            var ids=new int[Selected.Count]; Selected.CopyTo(ids);
            bool success=Submit(new Cmd{op=op,ids=ids,target=id,x=point.x,z=point.y,append=append||Chain});
            if(success&&!append&&!Chain&&Mode!=Op.None){Mode=Op.None;Notify();}
        }
        public void Dispatch(Vector2 p,int id=0,bool append=false)
        {
            var hit=Frame.Find(id);
            Op op=Mode;
            if(op==Op.Move){DriveThrough(p,id,append);return;}
            if(op==Op.Board||op==Op.None&&BoardTarget(hit)){Embark(hit,append);return;}
            if(op==Op.None&&hit.kind==Kind.House&&hit.owner<0)
            {Feedback?.Invoke("选中步兵后，指向空楼驻扎",true);return;}
            if(op==Op.None&&Focus.kind==Kind.House&&Focus.owner==Battle.Self)
            {Feedback?.Invoke("点撤出驻军，让士兵离开楼房",false);return;}
            if(op==Op.None)
            {
                if(IsBuilding&&Focus.owner==Battle.Self) op=Op.Rally;
                else if(hit.kind==Kind.Ore)
                {
                    op=HasMiner()&&!hit.blocked?Op.Harvest:Op.Move;
                    if(op==Op.Move&&IsArmy&&Frame.UsesManeuvers&&!Catalog.Get(Focus.kind).air)
                    {
                        // Aim for the near verge, away from the solid pit and
                        // the truck berths. The room still owns final clearance.
                        var at=new Vector2(hit.x,hit.z);
                        var from=new Vector2(Focus.x,Focus.z)-at;
                        float wide=Mathf.Max(Mathf.Abs(from.x),Mathf.Abs(from.y));
                        if(wide>0)p=at+from*(Mathf.Min(4,wide)/wide);
                    }
                }
                else if(id>0 && hit.owner>=0 && Frame.players[hit.owner].team!=Battle.Me.team)
                    op=SpecialSelection==Kind.Spy?Op.Infiltrate:Op.Attack;
                else if(id>0 && !Selected.Contains(id))op=Op.Follow;
                else op=Op.Move;
            }
            if(op==Op.Harvest&&(hit.kind!=Kind.Ore||hit.blocked))
            {
                Feedback?.Invoke(hit.kind==Kind.Ore?"这座矿已采尽，选择其他矿床":"请点选矿床中心",false);
                return;
            }
            if(op==Op.Infiltrate&&(!Operations.Entry(hit.kind)||hit.owner<0||Frame.players[hit.owner].team==Battle.Me.team))
            { Feedback?.Invoke(Operations.Effect(Kind.None),true);return; }
            if(op==Op.Attack&&SpecialSelection==Kind.Sniper&&!CombinedArms.Infantry(hit.kind))
            { Feedback?.Invoke("狙击手只能攻击地面步兵",true);return; }
            if(op==Op.Attack&&SpecialSelection==Kind.Drone&&Catalog.Get(hit.kind).air&&!AirOps.OnRunway(hit.kind,hit.altitude))
            { Feedback?.Invoke("无人机只能突击可见的地面目标",true);return; }
            if(op==Op.Attack||op==Op.Infiltrate||op==Op.Follow||op==Op.Harvest)
            {
                if(id==0){Feedback?.Invoke("请指向可见目标",true);return;}
                p=new Vector2(hit.x,hit.z);
            }
            else if(op!=Op.Rally||hit.kind!=Kind.Ore) id=0;
            Order(op,p,id,append);
        }

        float InfantryCenter=>Mathf.Clamp(1.083f+Camera.Size*.12f,1.28f,2.68f)*.159f;
        public int Pick(Vector2 screen,bool touch,float radius=1)
        {
            Nearby.Clear();
            float best=float.MaxValue;
            int winner=0;
            bool mine=HasMiner()||IsBuilding&&Focus.kind==Kind.Core;
            foreach(var e in Frame.Renderable())
            {
                var def=Catalog.Get(e.kind);
                bool large=e.kind==Kind.Ore||def.building;
                bool wind=e.owner>=0&&Nations.Family(Frame.players[e.owner].faction)==1;
                bool foot=FleetRenderer.IsInfantry(e.kind);
                float y=foot?InfantryCenter:def.air?FleetRenderer.Altitude(e):large?.72f:.33f;
                Vector2 center=Camera.Pixel(e.x,e.z,y);
                float tol=Mathf.Max(touch?Mathf.Min(33,Screen.height*.043f)*radius:10,(large?def.size*.58f:def.air?(e.kind==Kind.Tempest||e.kind==Kind.Rotor?1.167f:e.kind==Kind.Jetpack?.365f:.813f):foot?Mathf.Clamp(InfantryCenter*1.37f,.26f,.475f):.62f)/Camera.UnitsPerPixel);
                // Ore is terrain for a combat group. Keep the central
                // outcrop pickable for inspection and explicit mining orders.
                if(e.kind==Kind.Ore)
                {
                    tol=Mathf.Max(touch?18*radius:6,tol*(mine?.72f:.46f));
                }
                float s=(center-screen).sqrMagnitude/(tol*tol);
                if(def.building&&screen.y>center.y)
                {
                    bool far=(scene!=null&&scene.Low)||Camera.UnitsPerPixel>.064f;
                    float roof=ModelYard.Roof(e.kind,wind,far)*e.progress*.001f;
                    float top=Camera.Pixel(e.x,e.z,roof-.22f).y;
                    float extent=e.kind!=Kind.Core?.98f:wind?1.57f:1.09f;
                    float r=Mathf.Max(extent/Camera.UnitsPerPixel,touch?26*radius:9);
                    if(screen.y>top-.51f/Camera.UnitsPerPixel)r*=.79f;
                    var delta=screen-new Vector2(center.x,Mathf.Min(top,screen.y));
                    s=Mathf.Min(s,delta.sqrMagnitude/(r*r)+.083f);
                }
                if(s>1)continue;
                if(e.kind==Kind.Ore)s+=1.2f;
                else if(large)s+=.12f;
                if(Mode==Op.Board&&BoardTarget(e))s-=.47f;
                if(e.owner==Battle.Self && !IsArmy)s-=.08f;
                if(touch&&e.owner==Battle.Self)Nearby.Add(e.id);
                if(s<best) {best=s;winner=e.id;}
            }
            return winner;
        }
        public void Select(int id,bool add=false,bool subtract=false,bool same=false)
        {
            var e=Frame.Find(id);
            boardingTarget=0;ramp=0;
            if(e.id==0){if(!add&&!subtract)Selected.Clear();Notify();return;}
            bool team=e.owner==Battle.Self;
            bool troops=team && !Catalog.Get(e.kind).building;
            if(!subtract&&(!add||!troops||!IsArmy))Selected.Clear();
            if(same&&troops)
            {
                foreach(var other in Frame.Renderable())
                {
                    if(other.owner!=e.owner||other.kind!=e.kind)continue;
                    var p=Camera.Pixel(other.x,other.z,Catalog.Get(other.kind).air?FleetRenderer.Altitude(other):0);
                    if(p.x<0||p.x>Screen.width||p.y<0||p.y>Screen.height)continue;
                    if(subtract)Selected.Remove(other.id);else Selected.Add(other.id);
                }
            }
            else if(subtract) Selected.Remove(id);
            else Selected.Add(id);
            Primary=id; Notify();
            if(!subtract&&troops)Picked?.Invoke(Focus);
        }
        public void Rectangle(Vector2 from,Vector2 to,bool add,bool subtract)
        {
            boardingTarget=0;ramp=0;
            if(!subtract&&(!add||!IsArmy))Selected.Clear();
            var min=Vector2.Min(from,to);var max=Vector2.Max(from,to);
            bool found=false;
            foreach(var e in Frame.Renderable())
            {
                if(e.owner!=Battle.Self||Catalog.Get(e.kind).building)continue;
                var p=Camera.Pixel(e.x,e.z,FleetRenderer.IsInfantry(e.kind)?InfantryCenter:Catalog.Get(e.kind).air?FleetRenderer.Altitude(e):.34f);
                if(p.x>=min.x&&p.x<=max.x&&p.y>=min.y&&p.y<=max.y)
                    if(subtract)Selected.Remove(e.id);else {Selected.Add(e.id);found=true;}
            }
            Box=false;Nearby.Clear();Notify();
            if(found)Picked?.Invoke(Focus);
        }
        int lastAlly=-1;
        void LocateAlly()
        {
            // In a team game the regular base key can cycle through surviving
            // allies. Prefer their core, including under an alternate win rule.
            var players=Frame.players;
            int start=(lastAlly+1)%players.Length,best=players.Length;
            EntityState chosen=default;
            foreach(var e in Frame.Renderable())
            {
                if((uint)e.owner>=players.Length||e.owner==Battle.Self||
                    players[e.owner].team!=Battle.Me.team||players[e.owner].eliminated)continue;
                int distance=(e.owner-start+players.Length)%players.Length;
                if(distance>best||distance==best&&e.kind!=Kind.Core)continue;
                best=distance;chosen=e;
                if(distance==0&&e.kind==Kind.Core)break;
            }
            if(chosen.id==0){Feedback?.Invoke("当前场上没有可定位的队友",false);return;}
            lastAlly=chosen.owner;
            Camera.Seek(new Vector2(chosen.x,chosen.z),true);
        }
        public void Home(bool select=false)
        {
            if(Battle.WatchingTeam){LocateAlly();return;}
            foreach(var e in Frame.Renderable())
                if(e.owner==Battle.Self&&e.kind==Kind.Core)
                {
                    Camera.Seek(new Vector2(e.x,e.z),true);if(select)Select(e.id);return;
                }
            if(Frame.story.NoBuild)
            {
                foreach(var e in Frame.Renderable())
                    if(e.owner==Battle.Self&&(!Catalog.Get(e.kind).building||e.kind==Kind.House))
                    {Camera.Seek(Subject(e),true);if(select)Select(e.id);return;}
            }
            Feedback?.Invoke("指挥核心已失守",true);
        }
        Vector2 Subject(EntityState e) => Catalog.Get(e.kind).air
            ?Camera.Above(e.x,e.z,FleetRenderer.Altitude(e)):new Vector2(e.x,e.z);
        public void Troops(bool idle)
        {
            Selected.Clear();
            foreach(var e in Frame.Renderable())
                if(e.owner==Battle.Self&&!Catalog.Get(e.kind).building&&(idle?e.idle:e.kind!=Kind.Harvester))Selected.Add(e.id);
            Notify();
            if(Selected.Count==0)Feedback?.Invoke(idle?"没有闲置单位":"没有可调动的战斗编队",false);
            else if(idle)Camera.Seek(Subject(Focus));
            if(Selected.Count!=0)Picked?.Invoke(Focus);
        }
        internal void TouchGroup(int n,bool held,float repeat)
        {
            if(Battle.Spectating)return;
            var ids=Groups[n];
            if(ids.Count==0)
            {
                if(!IsArmy){Feedback?.Invoke("先选己方部队，再点空队号保存",false);return;}
                lastGroup=-1;
                Group(n,true);
                return;
            }
            if(!held)
            {
                if(HasMode)Cancel();
                Group(n,false,repeat);
                return;
            }
            // Detach the shortcut only. Keep the units, selection and orders.
            ids.Clear();lastGroup=-1;
            Feedback?.Invoke("已清除编队 "+(n+1)%10,false);
            Notify();
        }
        public void Group(int n,bool save,float repeat=.36f,bool add=false,bool focus=false)
        {
            var ids=Groups[n];
            if(save)
            {
                if(!IsArmy){Feedback?.Invoke("先选中己方部队再保存编队",true);return;}
                if(!add)ids.Clear();foreach(int id in Selected)if(!ids.Contains(id))ids.Add(id);
                Feedback?.Invoke("已保存编队 "+(n+1)%10+"  ·  "+ids.Count+" 个单位",false);
            }
            else
            {
                if(ids.Count==0){Feedback?.Invoke("长按或用 Ctrl + 数字保存当前编队",false);return;}
                boardingTarget=0;ramp=0;
                if(!add||!IsArmy)Selected.Clear();
                Vector2 center=Vector2.zero;
                int grouped=0;
                foreach(int id in ids){var e=Frame.Find(id);if(e.owner!=Battle.Self||e.id==0)continue; Selected.Add(id);center+=Subject(e);grouped++;}
                if((focus||lastGroup==n&&Time.unscaledTime-recallTime<repeat)&&grouped>0)Camera.Seek(center/grouped);
                lastGroup=n;recallTime=Time.unscaledTime;
            }
            Notify();
            GroupUsed?.Invoke(n);
            if(!save&&Selected.Count!=0)Picked?.Invoke(Focus);
        }
    }
}
