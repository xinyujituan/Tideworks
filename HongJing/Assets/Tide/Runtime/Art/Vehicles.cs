using Tide.Sim;
using UnityEngine;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal static partial class ModelYard
    {
        static void Vehicle(Hull h,Kind k,bool wind)
        {
            bool air=Catalog.Get(k).air, tank=k==Kind.Bastion||k==Kind.Rook;
            bool flat=h.Far;
            bool large=k==Kind.Harvester||tank||k==Kind.Tempest;
            h.Scale=large?1.17f:k==Kind.Scout?.91f:1;
            if(air)
            {
                float width=k==Kind.Wisp?.74f:k==Kind.Tempest?1.06f:.92f;
                for(int s=-1;s<=1;s+=2)
                {
                    h.Triangle(new V(0,.19f,.69f),new V(0,.18f,-.47f),new V(s*width,.05f,-.38f),Ceramic);
                    h.Triangle(new V(s*.43f,.15f,.25f),new V(s*.48f,.16f,-.41f),new V(width*s,.09f,-.38f),TeamPaint);
                    if(!flat)h.Rod(new V(.24f*s,.29f,-.25f),new V(.34f*s,.56f,-.57f),.12f,Orange,.5f);
                    if(k!=Kind.Glider)h.Drum(.61f*s,.06f,-.13f,.21f,.18f,.19f,Iron,7);
                    if(k==Kind.Wisp)h.Hoop(.61f*s,.26f,-.13f,.19f,.08f,Window,10);
                }
                h.Pod(0,.16f,.14f,.47f,.26f,1.53f,TeamPaint,.56f,.66f,0,-.16f);
                h.Pod(0,.39f,.26f,.25f,.1f,.52f,Glass,.64f,.61f);
                if(!flat) h.Pod(0,.18f,-.57f,.22f,.11f,.16f,Window);
                return;
            }
            float w=k==Kind.Scout?.58f:large?.99f:.88f;
            float d=k==Kind.Scout?1.23f:large?1.31f:1.11f;
            h.Pod(0,.08f,0,w,.24f,d,Tire,.89f,.46f);
            h.Pod(0,.28f,.03f,w*.87f,.21f,d*.9f,TeamPaint,.77f,wind?.72f:.38f,0,-.055f);
            for(int s=-1;s<=1;s+=2)
            {
                if(!flat)
                {
                    float b=w*.43f*s;
                    h.Pod(b,.085f,0,.185f,.26f,d*.84f,Iron,.87f,.39f,wind?8*s:0);
                    h.Pod(b,.345f,-.1f,.17f,.09f,d*.51f,Ceramic,.94f,.21f,wind?8*s:0);
                    h.Pod(.22f*w*s,.28f,.43f*d,.12f,.075f,.11f,Window);
                    if(tank)for(int j=0;j<5;j++)h.Pod(b,.12f,.38f-.19f*j,.246f,.11f,.076f,Rail);
                }
                if(wind && k!=Kind.Harvester)h.Triangle(new V(.29f*s,.31f,-.31f),new V(.41f*s,.67f,-.54f),new V(.43f*s,.26f,.19f),Orange);
            }
            switch(k)
            {
                case Kind.Harvester:
                    h.Pod(0,.45f,-.14f,.84f,.29f,.84f,Amber,1.02f,.29f);
                    h.Pod(0,.74f,-.14f,.67f,.03f,.63f,Iron);
                    h.Pod(0,.4f,.38f,.65f,.25f,.4f,Ceramic,.82f,.23f,0,-.08f);
                    h.Pod(0,.53f,.49f,.52f,.1f,.23f,Glass);
                    if(wind) h.Kite(new V(-.32f,.55f,-.31f),new V(-.32f,1.09f,-.31f),new V(.3f,.84f,-.53f),TeamPaint);
                    else h.Pod(0,.79f,-.17f,.54f,.05f,.17f,TeamPaint);
                    break;
                case Kind.Scout:
                    h.Pod(0,.47f,.1f,.29f,.16f,.71f,Ceramic,.48f,.62f);
                    h.Drum(0,.61f,-.06f,.14f,.11f,.11f,Window,6);
                    if(!flat)h.Rod(new V(.12f,.41f,-.37f),new V(.16f,.79f,-.59f),.039f,Orange);
                    break;
                case Kind.Mender:
                    h.Pod(0,.46f,0,.73f,.27f,.76f,Ceramic,.9f);
                    h.Pod(0,.74f,0,.14f,.035f,.51f,C(0x00AE82));
                    h.Pod(0,.74f,0,.51f,.035f,.14f,C(0x00AE82));
                    break;
                case Kind.Rook:
                    for(int j=-1;j<=1;j++) h.Rod(new V(j*.22f,.41f,-.44f),new V(j*.22f,.83f,.42f),.19f,j==0?TeamPaint:Ash,.86f);
                    break;
                case Kind.Bastion:
                    h.Pod(0,.43f,0,.83f,.25f,.91f,Ceramic,.84f,.6f);
                    h.Pod(0,.68f,0,.47f,.09f,.55f,TeamPaint,.91f,.48f);
                    for(int j=-1;j<=1;j+=2)h.Rod(new V(j*.155f,.61f,.3f),new V(j*.155f,.68f,.83f),.11f,Iron);
                    break;
                case Kind.Surge:
                    h.Drum(0,.45f,0,.4f,.14f,.35f,Iron,8);
                    h.Hoop(0,.63f,0,.37f,.09f,Amber);
                    h.Drum(0,.62f,0,.18f,.17f,.08f,Lamp,6);
                    break;
                case Kind.Weaver:
                    h.Drum(0,.45f,0,.29f,.26f,.19f,Iron,6);
                    for(int s=-1;s<=1;s+=2) h.Rod(new V(.16f*s,.53f,0),new V(.37f*s,.92f,.19f),.16f,Window,.54f);
                    break;
                default:
                    h.Drum(0,.43f,-.07f,.325f,.23f,.271f,Ceramic,8);
                    h.Pod(0,.66f,-.07f,.41f,.099f,.34f,TeamPaint,.84f,.34f);
                    float to=k==Kind.Lancer?1.01f:.69f;
                    h.Rod(new V(0,.58f,.16f),new V(0,.64f,to),k==Kind.Lancer?.094f:.152f,Iron,.76f);
                    if(!flat) h.Pod(0,.609f,to,.155f,.105f,.13f,k==Kind.Lancer?Window:Amber);
                    break;
            }
        }
    }
}
