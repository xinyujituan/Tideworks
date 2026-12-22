using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    internal static partial class ModelYard
    {
        static void WindStation(Hull h)
        {
            if(h.Far)h.Pod(0,.019f,0,2.914f,.162f,2.914f,Iron,.977f,.341f);
            else Pier(h,3,true);
            h.Plated(-.449f,.18f,.233f,1.86f,.976f,2.35f,Carbon,.062f,.913f,.673f);
            h.Pod(-.45f,.644f,.236f,1.839f,.418f,2.349f,TeamPaint,.871f,.613f);
            h.Plated(-.451f,1.087f,.216f,1.612f,.347f,2.171f,Pearl,.053f,.894f,.619f);
            h.Drum(-.54f,1.413f,.481f,.717f,.219f,.665f,Silver,10);
            h.Drum(-.54f,1.632f,.481f,.666f,.425f,.533f,TeamPaint,10);
            h.Drum(-.54f,2.05f,.481f,.55f,.093f,.541f,Carbon,10);
            h.Drum(-.54f,2.141f,.481f,.486f,.293f,.269f,Ochre,10);
            h.Drum(-.54f,2.434f,.481f,.279f,.059f,.256f,Gunmetal,10);
            h.Pod(.809f,.193f,-.001f,1.063f,.286f,2.731f,Carbon,.97f,.293f);
            h.Pod(.816f,.461f,-.006f,.949f,.086f,2.612f,Ochre,.915f,.161f);
            h.Pod(.819f,.531f,-.023f,.761f,.049f,2.545f,Gunmetal,.992f,.138f);
            h.Tube(new V(1.236f,.29f,.91f),new V(.951f,2.387f,.476f),.181f,Iron,7,.735f);
            h.Tube(new V(.963f,2.252f,.584f),new V(.922f,2.603f,-1.399f),.174f,TeamPaint,6,.512f);
            h.Pod(.929f,2.481f,-1.334f,.352f,.202f,.213f,Silver,.729f,.11f);
            h.Pod(.93f,2.679f,-1.352f,.142f,.063f,.118f,Lamp,.831f);
            Sail(h,new V(.957f,2.246f,.489f),new V(.521f,3.39f,.92f),new V(.924f,2.62f,-1.379f),.127f,true);
            if(h.Far)return;
            Gate(h,-.67f,.193f,-1.099f,1.416f,1.099f);
            h.Pipe(new V(.191f,1.162f,.973f),new V(.195f,2.246f,.973f),.079f,Rim);
            h.Pipe(new V(.195f,2.246f,.973f),new V(-.398f,2.318f,.767f),.079f,Rim);
            for(int i=0;i<2;i++)
            {
                float x=-.784f+i*.343f;
                h.Drum(x,1.417f,1.117f,.139f,1.384f,.114f,Carbon,8);
                h.Drum(x,2.792f,1.117f,.119f,.324f,.083f,Silver,8);
                h.Drum(x,3.109f,1.117f,.092f,.055f,.091f,Gold,8);
                h.Drum(x,3.16f,1.117f,.099f,.146f,.085f,Coal,8);
            }
            RingRail(h,new V(-.54f,1.473f,.481f),.71f,.227f,10,Gold);
            h.Gantry(new V(.926f,2.318f,.47f),new V(.914f,2.618f,-1.329f),.201f,.039f,Iron);
            Crate(h,.782f,.578f,-.497f,.583f,.566f,Copper);
            Crate(h,.765f,.578f,.191f,.554f,.595f,TeamPaint);
            Crate(h,.91f,1.414f,-1.286f,.527f,.404f,Gold);
            for(int i=-1;i<=1;i+=2)
            {
                h.Rod(new V(.91f+.105f*i,1.759f,-1.286f),new V(.91f+.105f*i,2.514f,-1.286f),.021f,Coal);
                h.Fence(new V(.808f+.444f*i,.516f,.725f),new V(.808f+.444f*i,.516f,-1.101f),.173f,Silver);
                for(int j=0;j<6;j++)
                {
                    float z=1.02f-j*.401f;
                    h.Pod(.817f+i*.355f,.578f,z,.124f,.019f,.107f,j%2==0?Porthole:Silver,.955f,.021f,-19*i);
                }
            }
        }
        static void WingMill(Hull h)
        {
            if(!h.Far)Pier(h,5,true);
            else h.Pod(0,0,0,4.829f,.18f,4.829f,Gunmetal,.941f,.379f);
            h.Plated(0,.177f,.828f,4.485f,1.266f,2.804f,Carbon,.076f,.932f,.331f);
            h.Pod(0,1.316f,.863f,4.126f,.488f,2.539f,TeamPaint,.797f,.518f);
            h.Plated(0,1.741f,.864f,3.444f,.224f,1.944f,Pearl,.073f,.938f,.328f);
            h.Pod(0,.189f,-1.177f,2.042f,.063f,2.479f,Body,.921f,.067f);
            h.Pod(0,.249f,-1.208f,1.461f,.019f,2.384f,Coal,.992f,.197f);
            if(!h.Far)Gate(h,0,.201f,-.519f,2.487f,1.376f,false);
            h.Pod(0,1.499f,-.569f,2.539f,.22f,.447f,Gunmetal,.831f,.16f,0,.063f);
            h.Pod(0,1.515f,-.792f,1.468f,.077f,.056f,Porthole);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*1.534f;
                h.Pod(x,.187f,-.422f,1.402f,1.349f,3.824f,Carbon,.71f,.711f,s*7,.25f);
                h.Pod(x,.409f,-.412f,1.409f,1.043f,3.764f,TeamPaint,.737f,.653f,s*7,.25f);
                h.Pod(x,.646f,-.444f,1.352f,1.007f,3.618f,Silver,.596f,.611f,s*7,.193f);
                h.Pod(s*1.349f,.53f,-2.136f,.594f,.412f,.276f,Gunmetal,.746f,.373f,s*7,.039f);
                h.Pod(s*1.326f,.707f,-2.245f,.389f,.079f,.106f,Lamp,.917f,.057f,s*7);
                h.Pod(s*1.376f,1.627f,-.618f,.659f,.142f,1.62f,TeamPaint,.765f,.693f,s*6);
                h.Tube(new V(.669f*s,1.927f,1.024f),new V(.397f*s,2.482f,.122f),.282f,Iron,7,.467f);
                h.Rod(new V(s*1.449f,1.363f,-1.272f),new V(s*1.04f,2.842f,-.843f),.189f,Iron,.526f);
                Sail(h,new V(s*1.489f,1.528f,-1.471f),new V(s*2.15f,3.577f,.672f),new V(s*.329f,2.038f,.238f),.133f,false);
                Sail(h,new V(s*1.459f,1.458f,-.214f),new V(s*1.698f,3.161f,1.782f),new V(s*.154f,1.956f,1.739f),.152f,true);
                h.Tube(new V(s*1.479f,1.427f,1.067f),new V(s*1.479f,2.031f,1.067f),.275f,Iron,10,.781f);
                h.Drum(s*1.479f,2.026f,1.067f,.215f,.264f,.198f,Copper,9);
                if(h.Far)continue;
                Louvers(h,x,1.733f,.151f,.416f,.922f,6);
                h.Fence(new V(s*2.016f,1.453f,1.524f),new V(s*2.016f,1.453f,.277f),.184f,Gold);
                h.Pipe(new V(s*2.121f,.664f,-.555f),new V(s*2.121f,.664f,1.502f),.078f,Body);
                h.Pipe(new V(s*2.121f,.664f,1.502f),new V(s*1.64f,1.89f,1.502f),.078f,Rim);
                h.Drum(s*.581f,1.934f,1.272f,.416f,.139f,.396f,Iron,14);
                h.Drum(s*.581f,2.073f,1.272f,.364f,.047f,.342f,Black,14);
                h.Hoop(s*.581f,2.132f,1.272f,.362f,.058f,Porthole,14);
                for(int i=0;i<7;i++)
                {
                    h.Pod(s*.791f,.251f,-.786f-i*.219f,.21f,.026f,.101f,i%2==0?Ochre:Carbon,.998f,.033f,s*21);
                    h.Pod(s*2.112f,.957f,-.784f+i*.201f,.14f,.101f,.102f,i%3==0?Neon:Gunmetal);
                }
            }
            h.Rod(new V(-1.098f,2.749f,-.86f),new V(1.098f,2.749f,-.86f),.132f,TeamPaint);
            h.Pod(0,2.634f,-.842f,.631f,.237f,.311f,Carbon,.747f,.411f);
            h.Pod(0,2.682f,-1.001f,.313f,.106f,.063f,Neon);
        }
    }
}
