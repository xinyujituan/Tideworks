using Tide.Sim;
using UnityEngine;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal static partial class ModelYard
    {
        static readonly Color Iron=C(0x425967,SteelFinish), Ash=C(0x9CAFAF), Foam=C(0xFFF3CB);
        static readonly Color Tire=C(0x172C38,RubberFinish), Quartz=C(0xFFAE32);
        public static Mesh Make(Kind kind,bool wind,bool far)
        {
            var h = new Hull {Far=far};
            if(kind==Kind.Ore) Crystal(h);
            else if(IsWalker(kind,wind))Strider(h,kind==Kind.Bastion,true);
            else if(wind&&kind==Kind.Wisp)WindSeeker(h);
            else if(Catalog.Get(kind).air)FlightDeck(h,kind,wind);
            else if(wind&&(kind==Kind.Harvester||kind==Kind.Scout||kind==Kind.Mender))Skiff(h,kind);
            else if(wind&&kind==Kind.Lancer)Slipstream(h);
            else if(wind&&kind==Kind.Core)SailHarbour(h);
            else if(!far&&kind==Kind.Core)Lighthouse(h,false);
            else if(wind&&kind==Kind.Depot)WindStation(h);
            else if(wind&&kind==Kind.Yard)WingMill(h);
            else if(!far&&kind==Kind.Depot)Refinery(h,false);
            else if(!far&&!Catalog.Get(kind).building&&!Catalog.Get(kind).air) MotorPool(h,kind,wind);
            else if(!far&&Catalog.Get(kind).building)Facility(h,kind,wind);
            else if(Catalog.Get(kind).building) Building(h,kind,wind);
            else Vehicle(h,kind,wind);
            return h.Finish((wind?"逐风·":"灰堤·")+Catalog.Get(kind,wind?1:0).name + (far?" LOD1":" LOD0"));
        }
        public static float Roof(Kind k,bool wind,bool far)=>k switch
        {
            Kind.Core=>2.751f,
            Kind.Depot=>2.566f,
            Kind.Yard=>2.528f,
            Kind.Barracks=>1.574f,
            Kind.Beacon=>2.711f,
            Kind.Hangar=>2.531f,
            Kind.Workshop=>1.411f,
            Kind.Spire=>1.903f,
            Kind.Lab=>2.292f,
            Kind.Turbine=>2.288f,
            Kind.Relay=>2.552f,
            _=>2.81f
        };
        static void Crystal(Hull h)
        {
            var r=new System.Random(951);
            float Pick()=>(float)r.NextDouble();
            int n=h.Far?11:31;
            for(int j=0;j<n;j++)
            {
                float t=j*2.39996f,d=Mathf.Sqrt(j/(float)n)*1.29f;
                float x=Mathf.Sin(t)*d,z=Mathf.Cos(t)*d,s=.19f+Pick()*.32f;
                float height=s*(.925f-d*.38f)*1.475f;
                h.Crag(x,-.052f,z,s*1.13f,height,s*1.21f,-.36f,t,C(j%3==0?0x776b54u:0x594e43u,.84f));
                if(j%4==3)continue;
                h.Crag(x+.037f,height*.16f,z-.138f,s*.556f,height*1.383f,s*.492f,.163f,t,j%2==0?Gold:RustCrystal,5);
                h.Crag(x-.057f,height*.22f,z-.144f,s*.205f,height*1.228f,s*.238f,.14f,t,C(0xf88218,0),5);
                if(!h.Far)h.Crag(x-.115f,height*.31f,z-.162f,s*.13f,height*.686f,s*.289f,.31f,t,Gold,5);
            }
        }
        static Color RustCrystal=>C(0xd16619);
        static void Spar(Hull h,float x,float y,float z,float height,bool wind)
        {
            h.Drum(x,y,z,.075f,height,.026f,Iron,6);
            h.Drum(x,y+height,z,.065f,.09f,.05f,Lamp,6);
            h.Kite(new V(x,y+height*.34f,z),new V(x,y+height*.91f,z),new V(x+height*(wind?.88f:.66f),y+height*.6f,z-.15f),wind?TeamPaint:Orange);
        }

        static void Building(Hull h,Kind k,bool wind)
        {
            float span=Catalog.Get(k).size;
            float r=span*.5f;
            bool far=h.Far;
            h.Pod(0,0,0,span*.98f,.19f,span*.98f,Tire,.94f,wind?.5f:.28f);
            h.Pod(0,.19f,0,span*.9f,.085f,span*.9f,Iron,.99f,wind?.5f:.29f);
            if(!far)
            {
                h.Hoop(0,.283f,0,r*.81f,.028f,Ash,36);
                for(int i=0;i<4;i++)
                {
                    float x=(i%2==0?-1:1)*r*.71f,z=(i<2?-1:1)*r*.71f;
                    h.Pod(x,.19f,z,.37f,.13f,.37f,Seam,.87f,.38f);
                    h.Pod(x,.32f,z,.17f,.04f,.17f,Lamp);
                }
                for(int i=-2;i<=2;i++)h.Pod(i*.24f,.278f,-r*.82f,.12f,.02f,.175f,Amber,1,.05f,-24);
            }
            switch(k)
            {
                case Kind.Core:
                    h.Drum(0,.23f,.16f,1.88f,.57f,1.71f,Ash,16);
                    h.Drum(0,.80f,.16f,1.73f,.19f,1.71f,TeamPaint,16);
                    h.Drum(0,.99f,.16f,1.61f,.35f,1.34f,Ceramic,16);
                    h.Drum(0,1.34f,.16f,1.26f,.08f,1.2f,Iron,16);
                    h.Drum(-.34f,1.36f,.26f,.92f,1.31f,.61f,Ceramic,12);
                    h.Drum(-.34f,1.87f,.26f,.835f,.39f,.75f,TeamPaint,12);
                    h.Drum(-.34f,2.61f,.26f,.71f,.09f,.81f,Seam,12);
                    h.Drum(-.34f,2.70f,.26f,.78f,.27f,.74f,Glass,12);
                    h.Drum(-.34f,2.8f,.26f,.79f,.065f,.79f,Window);
                    h.Drum(-.34f,2.97f,.26f,.84f,.17f,.69f,TeamPaint);
                    h.Drum(-.34f,3.14f,.26f,.62f,.21f,.43f,Foam);
                    h.Drum(-.34f,3.35f,.26f,.29f,.22f,.14f,Lamp);
                    Spar(h,-.34f,3.47f,.26f,1.08f,wind);
                    h.Pod(0,.24f,-1.35f,1.58f,.85f,1.51f,Ceramic,.85f,.22f);
                    h.Pod(0,.24f,-1.89f,1.24f,.6f,.61f,Seam,.8f);
                    h.Pod(0,.85f,-1.91f,1.25f,.13f,.5f,TeamPaint);
                    for(int s=-1;s<=1;s+=2)
                    {
                        h.Pod(1.67f*s,.22f,-.36f,.84f,1.04f,1.98f,Ceramic,.79f,.42f);
                        h.Pod(1.67f*s,1.26f,-.36f,.64f,.16f,1.44f,TeamPaint,.91f,.33f);
                        if(!far)
                        {
                            for(int j=0;j<4;j++) h.Pod(1.67f*s,1.42f,-.76f+j*.21f,.44f,.06f,.116f,Seam);
                            h.Pod(1.67f*s,.63f,-1.26f,.48f,.25f,.16f,TeamPaint);
                            h.Pod(1.67f*s,.91f,-1.22f,.31f,.1f,.1f,Window);
                            h.Drum(.94f*s,1.12f,1,.32f,.83f,.3f,Iron,8);
                            h.Drum(.94f*s,1.93f,1,.34f,.14f,.32f,Orange,8);
                        }
                    }
                    h.Kite(new V(.38f,1.38f,.45f),new V(.38f,2.83f,.45f),new V(1.98f,2.05f,.23f),wind?TeamPaint:Orange);
                    if(wind) h.Kite(new V(-1.15f,1.29f,.45f),new V(-1.15f,3.29f,.45f),new V(-2.22f,1.96f,.3f),Orange);
                    break;
                case Kind.Turbine:
                    h.Drum(0,.27f,0,1.14f,.51f,.88f,Ceramic);
                    h.Drum(0,.78f,0,.92f,.18f,.93f,TeamPaint);
                    h.Drum(0,.96f,0,.74f,.1f,.62f,Iron);
                    h.Drum(0,1.06f,0,.39f,1.56f,.15f,TeamPaint,8);
                    h.Drum(0,2.59f,0,.25f,.24f,.18f,Lamp,8);
                    break;
                case Kind.Depot:
                    h.Pod(.22f,.26f,.46f,1.94f,.94f,1.38f,Ceramic,.84f);
                    h.Pod(.22f,1.2f,.46f,1.59f,.12f,1.1f,TeamPaint);
                    h.Drum(-.79f,.22f,.03f,.46f,1.23f,.45f,Iron,10);
                    h.Drum(-.79f,.5f,.03f,.47f,.63f,.47f,Quartz,10);
                    h.Drum(-.79f,1.45f,.03f,.44f,.16f,.32f,TeamPaint,10);
                    for(int i=0;i<3;i++)
                    {
                        float x=-.22f+i*.47f;
                        h.Pod(x,.28f,-.71f,.38f,.46f,.9f,i==1?TeamPaint:Orange);
                        if(!far) h.Pod(x,.74f,-.71f,.2f,.04f,.53f,Lamp);
                    }
                    h.Rod(new V(.88f,1.16f,.82f),new V(.61f,1.83f,.43f),.16f,Ash);
                    h.Rod(new V(.61f,1.83f,.43f),new V(.42f,1.74f,-.86f),.12f,Amber);
                    break;
                case Kind.Yard:
                    h.Pod(0,.24f,.6f,4.23f,1.15f,2.5f,Seam,.88f);
                    h.Pod(0,1.39f,.6f,3.64f,.3f,2.1f,Ceramic,.92f,.27f);
                    h.Pod(0,1.68f,.61f,2.54f,.21f,1.32f,TeamPaint);
                    h.Pod(0,.28f,-1.45f,1.79f,.03f,1.6f,Tire);
                    for(int s=-1;s<=1;s+=2)
                    {
                        h.Pod(1.48f*s,.26f,0,1.23f,1.32f,3.93f,Ceramic,.83f,.32f);
                        h.Pod(1.48f*s,.56f,-1.75f,.81f,.69f,.39f,TeamPaint);
                        h.Pod(1.48f*s,1.58f,-.35f,.87f,.14f,2.23f,TeamPaint);
                        h.Drum(1.48f*s,1.64f,1.06f,.39f,.71f,.29f,Iron,8);
                        h.Drum(1.48f*s,2.18f,1.06f,.34f,.12f,.34f,Orange,8);
                        if(!far)
                        {
                            for(int i=0;i<7;i++) h.Pod(.6f*s,.33f,-.86f-.17f*i,.16f,.03f,.08f,Amber,1,.1f,-16*s);
                            h.Pod(1.48f*s,1.22f,-1.76f,.49f,.11f,.33f,Window);
                            h.Rod(new V(1.48f*s,1.38f,-1.32f),new V(1.48f*s,2.14f,-1.05f),.14f,Iron);
                        }
                    }
                    h.Pod(0,1.97f,-1.06f,3.27f,.26f,.42f,Orange,.96f,.2f);
                    h.Pod(0,.97f,-.71f,1.82f,.14f,.38f,Window);
                    break;
                case Kind.Hangar:
                    h.Drum(0,.25f,0,2.14f,.36f,2.04f,Iron,16);
                    h.Hoop(0,.62f,0,1.81f,.17f,TeamPaint);
                    h.Hoop(0,.63f,0,1.41f,.041f,Ash);
                    for(int s=-1;s<=1;s+=2)
                    {
                        h.Rod(new V(s*.48f,.65f,-.68f),new V(0,.65f,.75f),.12f,Foam);
                        h.Pod(s*1.64f,.23f,1.2f,.98f,1.34f,1.77f,Ceramic,.76f);
                        h.Pod(s*1.64f,1.56f,1.2f,.84f,.24f,1.59f,TeamPaint);
                        h.Pod(s*1.64f,1.8f,.89f,.59f,.07f,.87f,Window);
                    }
                    Spar(h,1.6f,1.86f,1.51f,1.03f,wind);
                    break;
                case Kind.Lab:
                    h.Drum(0,.25f,0,1.21f,.61f,1.07f,Ceramic);
                    h.Drum(0,.86f,0,1.09f,.21f,1.06f,TeamPaint);
                    h.Drum(0,1.08f,0,.82f,.52f,.63f,Glass,10);
                    h.Drum(0,1.6f,0,.63f,.28f,.3f,Window,10);
                    h.Hoop(0,1.76f,0,1.02f,.1f,Amber);
                    for(int s=-1;s<=1;s+=2) h.Rod(new V(1.14f*s,.32f,0),new V(s*.81f,2.21f,.2f),.28f,Ceramic,.42f);
                    break;
                case Kind.Workshop:
                    h.Pod(0,.24f,0,2.4f,1.09f,2.4f,Ceramic,.83f,.36f);
                    h.Pod(0,.66f,0,2.34f,.29f,2.34f,TeamPaint,.97f,.36f);
                    h.Pod(0,1.33f,0,1.71f,.22f,1.73f,Seam);
                    h.Pod(0,1.55f,0,.4f,.04f,1.36f,Window);
                    h.Pod(0,1.55f,0,1.36f,.04f,.4f,Window);
                    break;
                default:
                    h.Drum(0,.24f,0,1.21f,.47f,.91f,Ceramic,8);
                    h.Drum(0,.71f,0,.97f,.28f,.86f,TeamPaint,8);
                    h.Drum(0,.99f,0,.71f,.84f,.48f,Iron,8);
                    if(k==Kind.Relay)
                    {
                        h.Drum(0,1.83f,0,.34f,.33f,1.09f,Ash);
                        h.Drum(0,2.16f,0,1.09f,.08f,.98f,TeamPaint);
                        h.Drum(0,2.24f,0,.77f,.06f,.57f,Glass);
                        h.Drum(0,2.27f,0,.083f,.68f,.05f,Lamp);
                    }
                    else if(k==Kind.Beacon)
                    {
                        Spar(h,0,1.79f,0,1.7f,wind);
                        h.Hoop(0,1.83f,0,.68f,.12f,Lamp);
                    }
                    else
                    {
                        h.Drum(0,1.8f,0,.78f,.39f,.68f,Ceramic,8);
                        h.Drum(0,2.19f,0,.51f,.5f,.14f,Window,5);
                        for(int s=-1;s<=1;s+=2) h.Rod(new V(s*.65f,1.36f,0),new V(.5f*s,2.81f,0),.27f,TeamPaint,.5f);
                    }
                    break;
            }
            if(wind && k!=Kind.Core)
                h.Kite(new V(-r*.68f,.46f,r*.59f),new V(-r*.55f,2.39f,r*.53f),new V(.53f,1.87f,r*.61f),Orange);
        }

        public static Mesh Rotor(bool wind)
        {
            var h=new Hull();
            for(int j=0;j<3;j++)
            {
                h.Rotation=Quaternion.Euler(0,j*120,0);
                h.Kite(new V(.3f,-.7f,.15f),new V(.31f,.99f,.05f),new V(1.09f,-.08f,-.39f),wind?Orange:Ceramic);
                h.Rod(new V(0,.65f,0),new V(.31f,.93f,.05f),.066f,Iron);
                h.Rod(new V(0,-.7f,0),new V(.3f,-.7f,.15f),.068f,Iron);
                h.Triangle(new V(.32f,.7f,.055f),new V(.32f,.94f,.055f),new V(.74f,.34f,-.19f),TeamPaint);
            }
            return h.Finish("潮差轮叶");
        }
    }
}
