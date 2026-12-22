using System;

namespace Tide.Sim
{
    // Shared by placement ghosts, HUD, bots and the server. Orders are
    // validated again against the live units when they reach the ramp.
    public static class CombinedArms
    {
        public static bool Infantry(Kind k) =>
            k == Kind.Guard || k == Kind.Scout || k == Kind.Missile || k == Kind.Engineer || k == Kind.Medic || k == Kind.Spy || k == Kind.Sniper;
        public static int Capacity(Kind k) => k switch
        {
            Kind.Carrier or Kind.House => 4,
            Kind.Modular => 1,
            _ => 0
        };

        // Compact owner-only manifest. One nonzero nibble for each soldier.
        private static int Code(Kind k) => k switch
        {
            Kind.Guard => 1, Kind.Scout => 2, Kind.Engineer => 3, Kind.Missile => 4, Kind.Medic => 5, Kind.Spy => 6, Kind.Sniper => 7,
            _ => 0
        };
        public static Kind Passenger(int manifest,int index)
        {
            if((uint)index>=4) return Kind.None;
            return ((manifest>>(index*4))&15) switch
            {
                1=>Kind.Guard, 2=>Kind.Scout, 3=>Kind.Engineer, 4=>Kind.Missile, 5=>Kind.Medic, 6=>Kind.Spy, 7=>Kind.Sniper, _=>Kind.None
            };
        }
        internal static int Add(int manifest, Kind k, int index) => manifest | Code(k) << (index*4);
        public static int Count(int manifest)
        {
            int count=0;
            while(manifest>0) { ++count; manifest>>=4; }
            return count;
        }
        public static bool Fits(Kind host,int loaded,Kind passenger) =>
            Infantry(passenger) && (passenger != Kind.Spy || host == Kind.Carrier) &&
            (passenger != Kind.Sniper || host != Kind.Modular) && (uint)loaded < (uint)Capacity(host);
        public static bool CanEnter(in EntityState host, in EntityState passenger, int seat) =>
            (host.owner == seat || (host.owner < 0 && host.kind == Kind.House)) &&
            passenger.owner == seat && passenger.manifest == 0 && host.id != passenger.id &&
            Fits(host.kind, Count(host.manifest), passenger.kind);
        internal static bool ValidBay(in EntityState e, bool fieldDamage, bool operations = false)
        {
            if (!fieldDamage && e.module == Kind.Medic) return false;
            if (e.module != Kind.None && (e.kind != Kind.Modular || !Fits(Kind.Modular,0,e.module))) return false;
            int list = e.manifest;
            if (list == 0) return true;
            if (list < 0 || list > 0xffff || e.owner < 0 ||
                e.kind == Kind.Modular && e.module != Passenger(list,0)) return false;
            int used = 0;
            while (list != 0)
            {
                Kind rider = Passenger(list,0);
                if (!Fits(e.kind,used,rider) || !fieldDamage && rider == Kind.Medic || !operations && Operations.Special(rider)) return false;
                ++used;
                list >>= 4;
            }
            return true;
        }

        public static string ModuleName(Kind crew) => crew switch
        {
            Kind.Guard => "火力支援", Kind.Scout => "侦察观测",
            Kind.Missile => "导弹防空", Kind.Engineer => "工程抢修",
            Kind.Medic => "战地救护",
            _ => "基础机炮"
        };

        public static bool CanHit(Kind source, Kind module, Kind target, bool grounded=false)
        {
            if (source != Kind.Modular || module == Kind.None) return Catalog.CanHit(source,target,grounded);
            if (module == Kind.Engineer || module == Kind.Medic) return false;
            return module == Kind.Missile ? Catalog.CanHit(Kind.Missile,target,grounded) : Catalog.CanHit(source,target,grounded);
        }

        // A module changes the weapon and sensors, never the chassis,
        // purchase price, hit points or the training time. Fitting a new
        // module cannot cancel the current reload.
        public static Def Module(Kind crew, int country)
        {
            Def d = Catalog.Get(Kind.Modular,country);
            Def Variant(int sight, int damage, int interval, int reach) =>
                new Def(d.kind,d.name,d.description,d.cost,d.hp,1,0,d.ticks,sight,damage,interval,0,
                    false,d.step,reach * 32,d.producer,d.requires);
            return crew switch
            {
                Kind.Guard => Variant(11,23,14,21),
                Kind.Scout => Variant(18,11,16,17),
                Kind.Missile => Variant(14,35,21,32),
                Kind.Engineer => Variant(11,0,12,21),
                Kind.Medic => Variant(11,0,12,21),
                _ => d
            };
        }
    }
}
