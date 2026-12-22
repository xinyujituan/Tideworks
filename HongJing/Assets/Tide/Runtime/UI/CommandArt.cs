using Tide.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace Tide.Client
{
    // The full-colour controls share four sheets, and all combat portraits share two.
    // UV indices are local presentation data. Nothing is serialized into a match.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class CommandArt
    {
        static readonly string[] Paths={
            "Tide/Dispatch/Command","Tide/Dispatch/Logistics","Tide/Dispatch/Ops","Tide/Dispatch/Switch",
            "Tide/Dispatch/Armour","Tide/Dispatch/Base","Tide/Dispatch/Scenes","Tide/Dispatch/Metal"
        };
        static readonly Texture2D[] Sheets=new Texture2D[Paths.Length];
        static Material stencil;
        static Sprite metal;
        // The lobby and the battle share the skin across scene loads. Explicitly
        // clear the runtime objects when entering play with domain reload disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetArt()
        {
            if(stencil)Object.Destroy(stencil);
            if(metal)Object.Destroy(metal);
            stencil=null;metal=null;
            System.Array.Clear(Sheets,0,Sheets.Length);
        }
        static Texture2D Sheet(int page)
        {
            if(!Sheets[page])
            {
                Sheets[page]=Resources.Load<Texture2D>(Paths[page]);
                // Sharpen the small stationary art without affecting moving map textures.
                if(Sheets[page]&&page!=7)Sheets[page].mipMapBias=-.58f;
            }
            return Sheets[page];
        }
        // Keep the hit surface and transition on the original Image. Nine-slicing
        // preserves the brushed edge on small keys and on wide action buttons.
        internal static void Plate(Image back)
        {
            if(!metal)
            {
                var t=Sheet(7);
                if(!t)return;
                float edge=t.width*.0085f;
                metal=Sprite.Create(t,new Rect(0,0,t.width,t.height),Vector2.one*.5f,184,0,
                    SpriteMeshType.FullRect,Vector4.one*edge,false);
                metal.name="Dispatch steel";
            }
            back.sprite=metal;back.type=Image.Type.Sliced;back.fillCenter=true;
        }
        static Rect Tile(int cell,float inset)
        {
            float offset=.25f*inset;
            return new Rect((cell%4)*.25f+offset,(3-cell/4)*.25f+offset,.25f-2*offset,.25f-2*offset);
        }
        internal static RawImage Icon(RectTransform parent,int index,float x,float y,float size,bool disabled=false)
        {
            var r=BridgeUI.Rect(parent,"Insignia",x,y,size,size).gameObject.AddComponent<RawImage>();
            r.raycastTarget=false;
            if((uint)index>=64||!(r.texture=Sheet(index/16))){r.enabled=false;return r;}
            r.uvRect=Tile(index%16,.014f);
            if(!stencil)
            {
                var shader=Resources.Load<Shader>("Tide/Dispatch/Ink");
                if(shader)stencil=new Material(shader){name="Dispatch enamel",hideFlags=HideFlags.HideAndDontSave};
            }
            if(stencil)r.material=stencil;
            if(disabled)r.color=new Color(.70f,.76f,.79f,.60f);
            return r;
        }
        internal static int Symbol(Mark mark)=>mark switch
        {
            Mark.Aim=>0, Mark.Stop=>1, Mark.Guard=>2, Mark.Patrol or Mark.Loop=>3,
            Mark.Tail=>4, Mark.RallyHome=>5, Mark.AddSquad=>6, Mark.RemoveSquad=>7,
            Mark.Chain=>8, Mark.Force=>9, Mark.Thrust=>10, Mark.Scatter or Mark.Expand=>11,
            Mark.Helmet=>12, Mark.Tank=>13, Mark.Wing=>14, Mark.Supply=>15,
            Mark.Build=>16, Mark.Home or Mark.Core=>17, Mark.Eye=>18, Mark.Map=>19,
            Mark.Foundry=>20, Mark.Repair=>21, Mark.Settings or Mark.Gear=>22, Mark.Tech=>23,
            Mark.Quartz=>24, Mark.Energy or Mark.Turbine=>25, Mark.Truck=>26,
            Mark.Launch or Mark.HangarSlot=>27, Mark.Relay=>28, Mark.Storage=>20,Mark.Signal=>38,
            Mark.Play=>32, Mark.Pause=>33, Mark.Clock=>34, Mark.Replay=>35,
            Mark.Book=>36, Mark.Network=>39, Mark.Radar=>42, Mark.Flag or Mark.Outpost=>44,
            Mark.Lock=>45, Mark.Exit=>46, Mark.Alert=>47, Mark.Check=>48, Mark.Cross=>49,
            Mark.Plus=>50,Mark.Minus=>51,Mark.Back or Mark.Previous=>52,Mark.Arrow or Mark.Next=>53,
            Mark.Menu=>54, Mark.Up=>55, Mark.Bin=>56, Mark.Anchor=>57, Mark.Group=>59,
            Mark.Hospital=>60,Mark.Units or Mark.Fleet=>61,_=>-1
        };
        // Explicit combat tiles are the only labelled controls with a pictogram.
        internal static int OrderSymbol(string text,Mark mark)=>text switch
        {
            "进攻"=>0,"停止"=>1,"驻守"=>2,"巡逻"=>3,"撤回" or "返航"=>5,
            "强攻"=>9,"强移"=>10,"自动采矿"=>26,_=>Symbol(mark)
        };
        internal static int PortraitId(Kind k)=>k switch
        {
            Kind.Spy=>0,Kind.Sniper=>1,Kind.Drone=>17,Kind.Scout=>0,Kind.Guard=>1,Kind.Engineer=>2,Kind.Missile=>3,
            Kind.Lancer=>4,Kind.Runner=>5,Kind.Bastion=>6,Kind.Surge=>7,
            Kind.Carrier=>8,Kind.Modular=>9,Kind.Harvester=>10,Kind.Mender=>11,
            Kind.Weaver=>12,Kind.Rook=>13,Kind.Jetpack=>14,Kind.Rotor=>15,
            Kind.Glider=>16,Kind.Wisp=>17,Kind.Tempest=>18,Kind.House=>19,
            Kind.Core=>20,Kind.Turbine=>21,Kind.Depot=>22,Kind.Barracks=>23,
            Kind.Yard=>24,Kind.Hangar=>25,Kind.Lab=>26,Kind.Relay=>27,
            Kind.Beacon=>28,Kind.Workshop=>29,Kind.Spire=>30,Kind.Flak=>31,_=>-1
        };
        internal static bool Portrait(RawImage target,Kind kind)
        {
            int cell=PortraitId(kind);
            if(cell<0)return false;
            var sheet=Sheet(4+cell/16);
            if(!sheet)return false;
            target.texture=sheet;target.uvRect=Tile(cell%16,.034f);return true;
        }
        internal static RawImage Scene(BridgeUI ui,int index,float x,float y,float w,float h)
        {
            var shot=ui.Picture(Sheet(6),x,y,w,h);
            shot.name="Operation";
            float crop=Mathf.Min(.48f,.24f*w/h);
            shot.uvRect=new Rect((index%2)*.5f+.25f-crop*.5f,(3-index/2)*.25f+.005f,crop,.24f);
            return shot;
        }
    }
}
