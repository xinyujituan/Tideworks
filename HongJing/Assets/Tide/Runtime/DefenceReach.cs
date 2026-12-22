using Tide.Sim;

namespace Tide.Client
{
    // Local read-only display. In particular an enemy's hidden grid balance
    // must never be used to preview their response.
    internal readonly struct DefenceReach
    {
        internal readonly bool powered;
        internal readonly int sight;
        internal readonly float range;

        internal static bool Shows(Kind k)=>k==Kind.Spire||k==Kind.Flak||k==Kind.Relay;

        internal DefenceReach(Def d,PlayerState player,bool planned,bool towerRange,bool operations=false)
        {
            powered=player.outageUntil==0 && player.power+(planned?d.power:0)>=player.used;
            sight=Catalog.Sight(d,true,powered,towerRange,operations);
            range=!powered&&d.kind==Kind.Flak?0:
                Catalog.WeaponReach(d,true,powered,towerRange,operations)/(float)CollisionRules.Tile;
        }

        internal string Readout(Kind k,bool planned)
        {
            string status=k==Kind.Relay?powered?"共享侦察":"缺电缩减":
                k==Kind.Flak?powered?"仅对空":"缺电停火":
                powered?"对地 / 对空":range<=0?"断电停火":"应急慢射 · 仅对地";
            return (planned?"建成后  "+status+"\n":status)+
                (range>0?"   实线射程 "+range.ToString("0.##"):"")+"   虚线视野 "+sight;
        }
    }
}
