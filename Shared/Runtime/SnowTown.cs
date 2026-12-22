namespace Tide.Sim
{
    // Each lot is a half-open rectangle in simulation cells. The opposite
    // harbour is a half turn, including back yards and unobstructed streets.
    // Only permanent, impassable footprints go into this table.
    public static class SnowTown
    {
        public const int Id=6, Size=65;
        public enum Site : byte { Cottage, Workshop, Depot, Watch, Grove, Wall, Boat }
        public readonly struct Lot
        {
            public readonly int x,z,w,d;
            public readonly Site site;
            public readonly bool reversed;
            public Lot(int x,int z,int w,int d,Site site,bool reversed=false)
            {
                this.x=x;this.z=z;this.w=w;this.d=d;this.site=site;this.reversed=reversed;
            }
            public Lot Turn()=>new Lot(Size-x-w,Size-z-d,w,d,site,!reversed);
        }
        static readonly Lot[] south =
        {
            // Customs sheds at the western freight quay.
            new Lot(4,22,4,3,Site.Depot),
            new Lot(9,22,3,2,Site.Cottage),
            new Lot(6,27,2,3,Site.Boat),
            new Lot(11,26,3,2,Site.Workshop),
            new Lot(10,29,4,1,Site.Wall),
            new Lot(8,25,2,1,Site.Grove),
            // Boarding houses behind the southern rail yard.
            new Lot(23,6,3,3,Site.Workshop),
            new Lot(23,10,2,3,Site.Cottage),
            new Lot(27,9,3,2,Site.Cottage),
            new Lot(28,13,2,1,Site.Grove),
            new Lot(27,4,2,2,Site.Grove),
            // Open square at 32,32, with four entrances.
            new Lot(19,20,3,2,Site.Cottage),
            new Lot(19,25,2,3,Site.Cottage),
            new Lot(22,28,4,2,Site.Workshop),
            new Lot(27,19,3,2,Site.Grove),
            new Lot(28,23,2,3,Site.Cottage),
            new Lot(28,28,2,2,Site.Watch),
            new Lot(34,21,3,2,Site.Cottage),
            new Lot(34,25,1,4,Site.Wall),
            new Lot(39,29,4,1,Site.Wall),
            new Lot(43,25,3,2,Site.Workshop),
            new Lot(45,28,1,2,Site.Grove),
            // Eastern outpost and shore road.
            new Lot(36,18,3,2,Site.Cottage),
            new Lot(35,11,4,3,Site.Depot),
            new Lot(41,12,3,2,Site.Cottage),
            new Lot(39,7,2,2,Site.Grove),
            new Lot(44,6,2,4,Site.Grove),
            new Lot(50,7,3,3,Site.Grove),
            new Lot(54,12,3,2,Site.Cottage),
            new Lot(55,20,4,2,Site.Depot),
            new Lot(50,19,2,2,Site.Grove),
            new Lot(51,24,3,2,Site.Cottage),
            new Lot(50,28,2,2,Site.Grove),
            new Lot(55,27,2,3,Site.Boat),
            new Lot(58,15,2,3,Site.Grove),
        };
        public static int Count=>south.Length*2;
        public static Lot At(int i)=>i<south.Length?south[i]:south[i-south.Length].Turn();
        static readonly bool[] blocked=Footprints();
        static bool[] Footprints()
        {
            var grid=new bool[Size*Size];
            for(int i=0;i<Count;i++)
            {
                Lot l=At(i);
                for(int z=l.z;z<l.z+l.d;z++)
                for(int x=l.x;x<l.x+l.w;x++) grid[z*Size+x]=true;
            }
            return grid;
        }
        public static TerrainKind Cell(int x,int z,TerrainKind original)
        {
            if(blocked[z*Size+x])return TerrainKind.Cliff;
            int xx=x<32?x:64-x;
            int zz=z<32?z:64-z;
            if((zz==2 && xx>=31)||(zz==23 && xx<=3))return TerrainKind.Water;
            // Ice-free berths either side of the town. Two ramps at each
            // end, no disconnected terrain behind the warehouses.
            if(zz>=24 && xx<(zz<26?4:zz>=30?6:5))return TerrainKind.Water;
            if(zz<=7 && xx>=25 && xx<=30 && zz<=4)return TerrainKind.Water;
            return original;
        }
    }
}
