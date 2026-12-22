using UnityEngine;
using Tide.Sim;
using System;

namespace Tide.Client
{
    // Artwork and the interactive handbook use the same physical pieces
    // and pivot locations. Coordinates in the assembly recipe are in metres.
    public static class FleetAssembly
    {
        static readonly string[] origins={"Union","Accord","Ridge","Bay","FR","DE","JP","IN","KR","SE","BR","TR"};
        // Render dispatch is keyed by the immutable seat country. Other items
        // share industrial tooling and never use a country as a two-way index.
        public static int Variant(Kind item,int id)
        {
            if(item>=Kind.Runner&&item!=Kind.Flak)return 0;
            if(item==Kind.Yard||item==Kind.Bastion)return id==Nations.Ukraine?Nations.Chassis(id):id;
            return Nations.Family(id);
        }
        public static string Group(Kind item,int id)=>FleetRenderer.AssaultAircraft(item)?"AssaultWing":
            item>=Kind.Runner&&item!=Kind.Flak?"Arc":origins[Variant(item,id)];
        public const int CardRows=10;
        public static string Head(Kind crew)=>crew switch {
            Kind.Scout=>"ArcModular_Scout",Kind.Missile=>"ArcModular_SAM",
            Kind.Medic=>"ArcModular_Repair",Kind.Engineer=>"ArcModular_Repair",Kind.Guard=>"ArcModular_Support",_=>"ArcModular_Gun"};
        public static int Card(Kind item,int nation)
        {
            if(item==Kind.Spy)return Card(Kind.Scout,nation);
            if(item==Kind.Sniper)return Card(Kind.Guard,nation);
            if(item==Kind.Drone)return Card(Kind.Wisp,nation);
            if(item==Kind.Medic)return 78;
            if(item==Kind.House)return 73;
            if(item==Kind.Rotor)return 74;
            if(item==Kind.Jetpack)return 75;
            if(item==Kind.Flak)return 76+Nations.Family(nation);
            if(item>=Kind.Runner&&item<=Kind.Missile)return 68+(int)item-(int)Kind.Runner;
            int id=Variant(item,nation);
            if(id<2)return 24*id+(int)item%24;
            return 48+(id-2)*2+(item==Kind.Yard?1:0);
        }
        public static bool SplitBarrel(Kind item,int id)=>item==Kind.Runner||item==Kind.Bastion&&Variant(item,id)>=2;
        public static string FactoryPrefix(int id)=>Variant(Kind.Yard,id)>=2?Group(Kind.Yard,id):"";
        internal static bool Personnel(string name)=>name.StartsWith("ArcMedic",StringComparison.Ordinal)||
            name.StartsWith("ArcSpy",StringComparison.Ordinal)||name.StartsWith("ArcSniper",StringComparison.Ordinal);
        public static string MeshPath(string asset)=>
            (FieldKit3D.Part(asset)?FieldKit3D.Folder:Personnel(asset)?"Tide/Modern/Personnel/":Tidemark27.Part(asset)?Tidemark27.Folder:WeaverRig.Part(asset)?WeaverRig.Folder:"Tide/Frost/")+asset;
        public static bool Fill(Kind item,int f,Action<string,Vector3,float> emit,Kind crew=Kind.None)
        {
            if(FieldKit3D.Match(item)){FieldKit3D.Show(item,crew,emit);return true;}
            if(Tidemark27.Matches(item,f)){Tidemark27.Exhibit(emit);return true;}
            if(FleetRenderer.AssembleAssault(item,emit))return true;
            void Part(string name, Vector3 at=default,float yaw=0)=>emit(name,at,yaw);
            switch(item)
            {
                case Kind.Carrier:
                    Part("ArcCarrier_Body");Part("ArcCarrier_Gate",new Vector3(0,.72f,-3.88f));
                    Part("ArcCarrier_Gun",new Vector3(0,2.26f,.84f),-14);
                    foreach(float z in new[]{-.345f,-.136f,.131f,.341f})Part("Armour_Axle",new Vector3(0,.629f,z*8));
                    return true;
                case Kind.Modular:
                    Part("ArcModular_Body");Part(Head(crew),new Vector3(0,1.98f,-.22f),-12);return true;
                case Kind.House:
                    Part("ArcHouseA");return true;
            }
            string family=Group(item,f);
            int side=Nations.Family(f);
            string structure=item switch {
                Kind.Core=>"Command",Kind.Depot=>"Oreworks",Kind.Turbine=>"Grid",Kind.Barracks=>"Billets",Kind.Yard=>"Forge",
                Kind.Hangar=>"Apron",Kind.Flak=>"Skyguard",Kind.Lab=>"Research",Kind.Workshop=>"Repair",Kind.Spire=>"Battery",
                Kind.Beacon=>"Outpost",Kind.Relay=>"Lookout",_=>null};
            Vector3 pivot=item switch
            {
                Kind.Runner=>new Vector3(0,1.46f,-.15f),
                Kind.Lancer=>new Vector3(7.89f,1.917f,-.276f),
                Kind.Mender=>new Vector3(7.195f,1.941f,-.723f),
                Kind.Weaver=>new Vector3(7.598f,1.996f,-.591f),
                Kind.Surge=>new Vector3(0,1.733f,-.808f),
                Kind.Bastion=>new Vector3(0,1.632f,-.027f),
                Kind.Rook=>new Vector3(0,1.718f,-.586f),
                _=>default
            };
            bool plane=item==Kind.Glider||item==Kind.Tempest||item==Kind.Wisp;
            if(!plane&&structure==null&&item!=Kind.Ore&&item!=Kind.Harvester&&pivot.y==0)return false;
            if(plane)Part(family+item);
            else if(pivot.y>0)
            {
                Part(family+item+"_Body");
                if(item==Kind.Weaver)
                {
                    var mount=new Vector3(0,pivot.y,pivot.z);
                    Part(family+"Weaver_Base",mount,-17);
                    Part(family+"Weaver_Pods",mount,-17);
                    Part(family+"Weaver_Radar",mount,-17);
                }
                else Part(family+item+"_Turret",new Vector3(0,pivot.y,pivot.z),-17);
                if(SplitBarrel(item,f))Part(family+item+"_Barrel",new Vector3(0,pivot.y,pivot.z),-17);
                if(pivot.x>0)foreach(float z in new[]{-.345f,-.136f,.131f,.341f})Part("Armour_Axle",new Vector3(0,.629f,z*pivot.x));
            }
            else if(item==Kind.Harvester)
            {
                Part(family+"Tipper");
                var rear=new Vector3(0,1.583f,-4.027f);
                Part("TipperBed",rear);Part("TipperLoad",rear);
                foreach(float z in side==0?new[]{3.28f,1.49f,-1.915f,-3.476f}:new[]{3.165f,1.612f,-2.015f,-3.426f})
                    Part("TipperAxle",new Vector3(0,.634f,z));
            }
            else if(item==Kind.Ore){Part("Quarry");Part("Quarry_Stock");}
            else
            {
                foreach(string stage in new[]{"Base","Frame","Wall","Gear"})Part(family+structure+"_"+stage);
                if(item==Kind.Core)Part("Command_Dish",new Vector3(side==1?-2.923f:-3.923f,11.298f,side==1?3.563f:3.143f),160);
                if(item==Kind.Yard)
                {
                    Part(FactoryPrefix(f)+"Forge_Shutter",new Vector3(-1.981f,.342f,-6.852f));
                    Part(FactoryPrefix(f)+"Forge_Trolley",new Vector3(1.064f,6.258f,-10.638f));
                }
                if(item==Kind.Turbine)Part("Grid_Fan",new Vector3(-2.077f,6.388f,.748f));
                if(item==Kind.Flak)
                {
                    Part(family+"Skyguard_Crown",Vector3.up*FleetRenderer.FlakRing,145);
                    Part("Skyguard_Twin",Vector3.up*FleetRenderer.FlakTrunnion,145);
                }
                if(item==Kind.Workshop)Part("Repair_Hook",new Vector3(.392f,5.366f,-2.313f));
                if(item==Kind.Relay)Part("Lookout_Array",new Vector3(0,10.163f,1.349f),-17);
                if(item==Kind.Spire)
                {
                    Part(family+"Battery_Crown",new Vector3(0,6.709f,0),153);
                    Part("Battery_Mount",new Vector3(.332f,8.342f,-.651f),153);
                }
            }
            return true;
        }
    }
}
