using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal static partial class ModelYard
    {
        static void ExhaustColumn(Hull h,float x,float z,float y,float scale)
        {
            h.Drum(x,y,z,scale*.39f,.29f*scale,scale*.38f,Body,12);
            h.Drum(x,y+.29f*scale,z,.38f*scale,.21f*scale,.31f*scale,TeamPaint,12);
            h.Drum(x,y+.5f*scale,z,scale*.286f,.89f*scale,.207f*scale,Iron,12);
            h.Drum(x,y+1.21f*scale,z,scale*.241f,.09f*scale,.239f*scale,Orange,12);
            h.Drum(x,y+1.37f*scale,z,scale*.24f,.079f*scale,.239f*scale,Rim,12);
            h.Drum(x,y+1.45f*scale,z,scale*.181f,.009f*scale,.18f*scale,Black,12);
        }
        static void Factory(Hull h,bool wind)
        {
            Pier(h,5,wind);
            h.Plated(0,.17f,.86f,4.31f,1.33f,2.63f,Concrete,.064f,.982f,.13f);
            h.Plated(0,1.496f,.84f,4.237f,.28f,2.46f,Pearl,.062f,.94f,.22f);
            h.Pod(0,1.77f,.853f,3.667f,.124f,2.06f,Iron);
            h.Plated(0,1.864f,.922f,2.13f,.281f,1.79f,TeamPaint,.066f,.918f);
            h.Pod(0,.19f,-1.42f,1.92f,.039f,1.89f,Black,.925f,.05f);
            h.Pod(0,.231f,-1.46f,1.63f,.016f,1.92f,Body,.938f,.08f);
            h.Pod(0,.25f,-1.453f,1.213f,.01f,1.9f,Gunmetal,.986f);
            Gate(h,0,.193f,-.414f,2.2f,1.39f,false);
            for(int j=-1;j<=1;j+=2)
            {
                float x=j*1.507f;
                Deckhouse(h,x,.19f,-.33f,1.342f,3.39f,1.419f,wind);
                h.Plated(x,.193f,-1.665f,1.057f,.94f,.776f,Iron,.066f,.846f,.12f);
                h.Pod(x,.48f,-2.016f,.839f,.437f,.177f,TeamPaint);
                h.Pod(x,.881f,-2.079f,.493f,.093f,.067f,Porthole);
                Louvers(h,x,1.738f,-.802f,.636f,1.106f,7);
                ExhaustColumn(h,x,1.082f,1.791f,.848f);
                h.Pipe(new V(j*2.093f,.41f,-1.806f),new V(j*2.093f,.41f,1.74f),.106f,Body);
                h.Pipe(new V(j*2.109f,.41f,1.747f),new V(j*2.109f,1.92f,1.747f),.105f,Body);
                h.Pipe(new V(j*2.109f,1.92f,1.747f),new V(j*.969f,1.92f,1.747f),.093f,Body);
                h.Fence(new V(j*2.077f,1.587f,-1.643f),new V(j*2.077f,1.587f,.24f),.212f,Copper);
                h.Fence(new V(j*1.032f,1.593f,-1.995f),new V(j*1.994f,1.593f,-1.995f),.22f,Rim);
                h.Gantry(new V(1.381f*j,1.646f,-1.557f),new V(j*1.411f,2.317f,-1.194f),.176f,.088f,Gold);
                h.Drum( .512f*j,2.14f,.968f,.408f,.072f,.396f,Coal,16);
                h.Hoop(.512f*j,2.216f,.968f,.414f,.053f,Rim,18);
                for(int i=0;i<9;i++)
                {

                    h.Pod(.705f*j,.259f,-.731f-.179f*i,.148f,.021f,.09f,i%2==0?Gold:Black,1,.06f,22*j);
                }
                h.Pod(j*.887f,.24f,-2.004f,.17f,.084f,.176f,Neon);
            }
            h.Gantry(new V(-1.651f,2.298f,-1.18f),new V(1.651f,2.298f,-1.18f),.293f,.088f,Copper);
            h.Rod(new V(-1.653f,2.263f,-1.22f),new V(1.653f,2.263f,-1.22f),.052f,Rim);
            h.Pod(-.501f,2.148f,-1.19f,.368f,.403f,.372f,Gold);
            h.Pod(-.501f,2.255f,-1.394f,.205f,.106f,.048f,Neon);
            for(int j=-1;j<=1;j+=2)h.Rod(new V(-.501f+j*.074f,1.689f,-1.216f),new V(-.501f+j*.074f,2.164f,-1.216f),.021f,Black);
            h.Pod(-.5f,1.638f,-1.217f,.215f,.091f,.13f,Rail);
            h.Fence(new V(-1.6f,1.78f,1.966f),new V(1.6f,1.78f,1.966f),.22f,Iron);
        }
        static void PortOfFlight(Hull h,bool wind)
        {
            Pier(h,5,wind);
            h.Drum(0,.18f,-.284f,2.182f,.289f,2.075f,Iron,16);
            h.Drum(0,.468f,-.284f,2.022f,.084f,1.967f,Concrete,20);
            h.Hoop(0,.554f,-.284f,1.872f,.071f,Gold,32);
            h.Hoop(0,.555f,-.284f,1.518f,.093f,Pearl,32);
            h.Hoop(0,.553f,-.284f,.706f,.067f,Coal);
            h.Pod(0,.563f,-.456f,.162f,.019f,1.343f,TeamPaint);
            for(int j=0;j<16;j++)
            {
                float t=j*Mathf.PI/8;
                float x=Mathf.Cos(t)*1.711f,z=Mathf.Sin(t)*1.711f-.284f;
                h.Pod(x,.556f,z,.137f,.043f,.125f,j%2==0?Porthole:Body);
            }
            for(int j=-1;j<=1;j+=2)
            {
                h.Pod(j*.376f,.567f,-.106f,.152f,.016f,1.014f,Pearl,.991f,.11f,-43*j);
                Deckhouse(h,1.608f*j,.209f,1.322f,1.28f,1.63f,1.344f,wind);
                Louvers(h,1.626f*j,1.682f,1.218f,.611f,.81f,6);
                Gate(h,1.611f*j,.232f,.57f,1.046f,1.118f);
                h.Fence(new V(j*2.09f,1.541f,.82f),new V(j*2.09f,1.541f,1.94f),.223f,Gold);
                Aerial(h,new V(j*1.83f,1.695f,1.767f),j==1?1.251f:.738f,true);
            }
            h.Gantry(new V(-1.301f,1.27f,1.966f),new V(1.301f,1.27f,1.966f),.433f,.067f,Iron);
            if(wind)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    V a=new V(side*2.191f,.693f,1.802f);
                    V b=new V(side*2.164f,2.967f,1.821f);
                    V p=new V(side*1.93f,.578f,-.627f);
                    h.Triangle(a,b,p,TeamPaint);
                    h.Rod(b,p,.114f,Pearl,.593f);
                    h.Rod(a,b,.084f,Gunmetal);
                    h.Rod(V.Lerp(a,b,.75f),V.Lerp(b,p,.361f),.072f,Gold);
                }
            }
            Spar(h,-1.61f,1.743f,1.661f,1.41f,wind);
        }
        static void Utilities(Hull h,Kind k,bool wind)
        {
            Pier(h,3,wind);
            if(k==Kind.Workshop)
            {
                Deckhouse(h,0,.19f,0,2.412f,2.17f,1.32f,wind);
                Gate(h,0,.19f,-1.067f,1.64f,1.08f);
                h.Pod(0,1.63f,0,1.59f,.104f,1.321f,TeamPaint,.912f,.16f);
                h.Pod(0,1.736f,0,.277f,.026f,.92f,Window);
                h.Pod(0,1.737f,0,.92f,.029f,.277f,Window);
                for(int j=-1;j<=1;j+=2)
                {
                    h.Pipe(new V(j*1.183f,.4f,-.623f),new V(j*1.183f,.4f,.679f),.106f,Iron);
                    h.Pipe(new V(j*1.183f,.4f,.682f),new V(j*1.183f,1.391f,.682f),.106f,Rim);
                    h.Fence(new V(j*.896f,1.51f,-.789f),new V(j*.896f,1.51f,.765f),.186f,Copper);
                    Aerial(h,new V(.81f*j,1.533f,.768f),.63f,true);
                }
                return;
            }
            h.Plated(0,.18f,.118f,2.57f,.61f,2.351f,Iron,.091f,.879f,.29f);
            h.Pod(0,.542f,.11f,2.42f,.133f,2.311f,TeamPaint,.968f,.31f);
            h.Drum(0,.782f,.05f,1.127f,.221f,.924f,Pearl,12);
            h.Drum(0,1.003f,.05f,.93f,.104f,.881f,Gunmetal,12);
            Gate(h,0,.201f,-1.054f,1.184f,.767f);
            for(int s=-1;s<=1;s+=2)
            {
                h.Plated(s*.975f,.184f,-.473f,.495f,.784f,1.231f,Pearl,.041f,.815f);
                h.Pod(s*.977f,.554f,-.543f,.481f,.176f,1.156f,TeamPaint,.947f);
                Louvers(h,s*.977f,.979f,-.657f,.302f,.545f,4);
                h.Pipe(new V(s*1.098f,.635f,.87f),new V(s*.724f,1.175f,.639f),.073f,Rim);
                h.Pipe(new V(s*.724f,1.175f,.639f),new V(s*.329f,1.175f,.337f),.073f,Iron);
            }
            switch(k)
            {
                case Kind.Turbine:
                    h.Drum(0,1.085f,0,.614f,.204f,.487f,TeamPaint,12);
                    h.Drum(0,1.286f,0,.429f,1.108f,.209f,Pearl,10);
                    h.Drum(0,1.478f,0,.41f,.168f,.36f,Gunmetal);
                    h.Drum(0,2.388f,0,.224f,.384f,.126f,Iron,10);
                    h.Drum(0,2.77f,0,.145f,.095f,.135f,Neon,10);
                    RingRail(h,V.up*1.104f,.898f,.178f,12,Gold);
                    break;
                case Kind.Lab:
                    h.Drum(0,1.102f,0,.839f,.734f,.707f,Glass,12);
                    h.Drum(0,1.832f,0,.719f,.266f,.439f,Porthole,12);
                    h.Drum(0,2.088f,0,.456f,.092f,.417f,Rim,12);
                    h.Drum(0,2.18f,0,.378f,.219f,.208f,TeamPaint,12);
                    for(int j=0;j<6;j++)
                    {
                        float t=j*Mathf.PI/3;
                        V v=new V(Mathf.Cos(t),0,Mathf.Sin(t));
                        h.Rod(v*.947f+V.up*1.007f,v*.707f+V.up*2.064f,.152f,Pearl,.72f);
                        h.Rod(v*.746f+V.up*2.059f,v*.411f+V.up*2.258f,.102f,Body);
                    }
                    h.Hoop(0,1.746f,0,1.018f,.103f,Copper);
                    break;
                case Kind.Relay:
                    h.Drum(0,1.101f,0,.546f,.979f,.358f,TeamPaint,10);
                    h.Drum(0,1.97f,0,.627f,.167f,.671f,Gunmetal,12);
                    h.Drum(0,2.137f,0,.479f,.243f,1.206f,Body,20);
                    h.Drum(0,2.377f,0,1.202f,.071f,1.157f,TeamPaint,20);
                    h.Drum(0,2.446f,0,1.097f,.03f,.913f,Iron,20);
                    for(int j=0;j<8;j++)
                    {
                        var t=.7854f*j;
                        h.Rod(new V(1.072f*Mathf.Sin(t),2.487f,1.072f*Mathf.Cos(t)),new V(0,2.83f,0),.03f,Rim);
                    }
                    h.Drum(0,2.52f,0,.077f,.416f,.089f,Coal);
                    h.Drum(0,2.877f,0,.12f,.113f,.1f,Neon,10);
                    break;
                case Kind.Beacon:
                    h.Drum(0,1.103f,0,.793f,.287f,1.071f,Iron,12);
                    h.Drum(0,1.374f,0,1.063f,.163f,1.032f,TeamPaint,12);
                    h.Drum(0,1.533f,0,.896f,.122f,.879f,Concrete,12);
                    h.Hoop(0,1.666f,0,.756f,.071f,Gold,16);
                    h.Drum(0,1.642f,0,.461f,.17f,.307f,Iron,10);
                    h.Drum(0,1.801f,0,.308f,.104f,.284f,Window,10);
                    Spar(h,-.169f,1.899f,-.023f,1.797f,wind);
                    RingRail(h,new V(0,1.546f,0),.994f,.191f,12,Pearl);
                    break;
                default:
                    h.Drum(0,1.092f,0,.764f,.477f,.613f,TeamPaint,12);
                    h.Drum(0,1.568f,0,.648f,.214f,.693f,Gunmetal,12);
                    h.Plated(0,1.771f,0,1.566f,.538f,1.279f,Pearl,.093f,.852f,.43f);
                    h.Plated(0,2.302f,0,.757f,.177f,.837f,TeamPaint,.024f,.89f,.34f);
                    for(int j=-1;j<=1;j+=2)
                    {
                        h.Rod(new V(j*.741f,1.788f,-.387f),new V(j*.611f,2.319f,.54f),.256f,Gunmetal,.81f);
                        h.Rod(new V(j*.619f,2.305f,.496f),new V(j*.577f,2.588f,.923f),.118f,Porthole,.85f);
                    }
                    h.Pod(0,1.952f,-.616f,.718f,.132f,.146f,Porthole);
                    break;
            }
        }
        static void Facility(Hull h,Kind k,bool wind)
        {
            if(k==Kind.Yard)Factory(h,wind);
            else if(k==Kind.Hangar)PortOfFlight(h,wind);
            else Utilities(h,k,wind);
            if(wind)
            {
                float r=Catalog.Get(k).size*.37f;
                h.Kite(new V(-r,.423f,r),new V(-r,2.59f,r),new V(-r-.358f,1.896f,r-.784f),Orange);
                h.Kite(new V(-r,.646f,r),new V(-r,2.29f,r),new V(-r+.619f,1.557f,r-.509f),TeamPaint);
            }
        }
    }
}
