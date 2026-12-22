namespace Tide.Sim
{
    public enum FlightStage : byte { None, Ready, Takeoff, Sortie, Returning, Landing, Rearming, Diverting }

    public static class AirOps
    {
        public const int Bays = 2;
        public static bool FixedWing(Kind k) => k == Kind.Wisp || k == Kind.Glider || k == Kind.Tempest;
        // Fixed-wing aircraft use the runway layer until lift-off. A parked
        // plane remains exposed to ground fire, including area damage.
        public static bool OnRunway(Kind k,int altitude) => altitude==0 && FixedWing(k);
        public static bool NewKind(Kind k) => k == Kind.Jetpack || k == Kind.Rotor || k == Kind.Flak;
        public static int Slots(Kind k) => k == Kind.Tempest ? 2 : FixedWing(k) ? 1 : 0;
        public static int Rounds(Kind k) => k switch
        {
            Kind.Tempest => 1, Kind.Glider => 3, Kind.Wisp => 5, Kind.Jetpack => 8, _ => 0
        };
        public static int ReloadTicks(Kind k) => k switch
        {
            Kind.Tempest => 7*World.Hz, Kind.Wisp => 4*World.Hz, Kind.Glider => 5*World.Hz, Kind.Jetpack => 3*World.Hz, _ => 0
        };
        public static bool InfantryAA(int id) => id is 0 or 2 or 3 or 7 or 10 or 11;
        public static bool FlightTroops(int id) => id is 1 or 4 or 8;
        public static bool Available(int nation,Kind k,bool airOps)
        {
            if(!airOps)return !NewKind(k) && !Operations.Special(k);
            if((uint)nation>=Nations.Count)return false;
            return k switch {
                Kind.Drone=>nation==Nations.Ukraine,
                Kind.Jetpack=>FlightTroops(nation),
                Kind.Flak=>!InfantryAA(nation),
                Kind.Missile=>InfantryAA(nation),
                _=>true
            };
        }
        public static int Assigned(Snapshot s,int airfield)
        {
            int used=0;
            for(int i=0;i<s.EntityCount;++i)
            {
                var e=s.entities[i];
                if(e.owner!=s.seat) continue;
                if(e.airfield==airfield && FixedWing(e.kind)) used+=Slots(e.kind);
                if(e.id==airfield && e.queue!=null)
                    foreach(var k in e.queue) used+=Slots(k);
            }
            return used;
        }
        public static string Specialty(int id) => id switch
        {
            0=>"防空兵随队，维修厂掩护车队",
            1=>"喷气兵快训，机场快速补员",
            2=>"防空兵掩护重炮伏击",
            3=>"步兵驻楼防空，侦察引导装甲",
            4=>"喷气兵侧击，轮式防空车快速转场",
            5=>"装甲高炮掩护重坦集结",
            6=>"速建高炮，应急供电",
            7=>"防空兵进驻前哨周边楼房",
            8=>"喷气兵突击，战车换型补防",
            9=>"远距高炮与分散哨塔交叉防守",
            10=>"防空兵伴随矿线，不耗电",
            Nations.Ukraine=>"自爆无人机点选敌军突击，高炮守场",
            _=>"无人截击机侦察，防空兵伏击"
        };
    }
}
