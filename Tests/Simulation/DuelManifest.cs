using Tide.Sim;

internal static partial class Program
{
    // This observer runs only during validation playback. It cannot influence
    // live decisions. A training order, observed birth and action in the field
    // are separate events. The starting roster is deliberately excluded.
    private sealed class DuelManifest
    {
        internal const string Header="game,seat,faction,level,tech,unit,ordered,delivered,used,actions,firstBirth,firstUse,unseenBirths,verified";
        private const int Kinds=(int)Kind.Barracks+1;
        private readonly int[,] delivered=new int[2,Kinds], used=new int[2,Kinds], actions=new int[2,Kinds];
        private readonly int[,] firstBirth=new int[2,Kinds], firstUse=new int[2,Kinds];
        private readonly int[] produced=new int[2];
        private readonly List<World.Actor> roster=new();
        private readonly HashSet<int> seen=new();
        private int serial;

        internal DuelManifest(World w){serial=w.Spawned;}

        internal void Read(World w)
        {
            while(serial<w.Spawned)
            {
                var e=w.Get(++serial);
                if(e==null||!e.unit||e.owner<0)continue;
                int seat=e.owner,k=(int)e.kind;
                if(++delivered[seat,k]==1)firstBirth[seat,k]=w.Tick;
                ++produced[seat];
                roster.Add(e);
            }
            for(int i=roster.Count-1;i>=0;i--)
            {
                var e=roster[i];
                if(e.lastAction==w.Tick)
                {
                    int seat=e.owner,k=(int)e.kind;
                    if(++actions[seat,k]==1)firstUse[seat,k]=w.Tick;
                    if(seen.Add(e.id))++used[seat,k];
                }
                // Removal is after the action check. A unit can contribute
                // to a contact in the same step that it leaves the board.
                if(!e.alive)
                {
                    roster[i]=roster[^1];
                    roster.RemoveAt(roster.Count-1);
                }
            }
        }

        internal void Write(TextWriter writer,int game,int seat,PlayerState p,int[] ordered,bool verified)
        {
            Check(produced[seat]<=p.produced,"observer counted extra production");
            int unseen=verified?p.produced-produced[seat]:-1;
            foreach(var unit in Catalog.Units)
            {
                int k=(int)unit;
                int births=verified?delivered[seat,k]:-1;
                int active=verified?used[seat,k]:-1;
                int hits=verified?actions[seat,k]:-1;
                Check(!verified||ordered[k]>=births&&births>=active&&hits>=active,"invalid order to action sequence");
                int birth=verified&&births>0?firstBirth[seat,k]:-1;
                int first=verified&&active>0?firstUse[seat,k]:-1;
                Check(first<0||birth>0&&first>=birth,"action predates observed production");
                Check(ordered[k]==0||Catalog.Get(unit,p.faction).tech==0||Catalog.Get(unit,p.faction).tech==p.tech,
                    "exclusive unit without its declared route");
                writer.WriteLine($"{game},{seat},{p.faction},{p.ai},{p.tech},{unit},{ordered[k]},{births},{active},{hits},{birth},{first},{unseen},{verified}");
            }
        }
    }
}
