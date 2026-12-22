using System;
using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;
namespace Tide.Client
{
    // Low quay pieces and roadside details never change a grid cell's walkability.
    internal static partial class HarborWorks
    {
        static readonly Color Basalt=C(0x555e69,.84f), Slate=C(0x686966,.84f), Chalk=C(0x8a827a,.84f),
            WhiteStone=C(0xaaa895), Coal=C(0x222631,RubberFinish), Alloy=C(0x636770,SteelFinish), Rust=C(0xa86432), Gold=C(0xe9a33e), Straw=C(0xb88142);
        public static void SeaWall(Hull h,float yaw,int j,Func<float> rnd,bool industrial)
        {
            h.Rotation=Quaternion.Euler(0,yaw,0);
            if(industrial)
            {
                h.Pod(0,-.073f,-.416f,1.008f,.257f,.601f,Alloy,.975f,.066f);
                h.Pod(0,.184f,-.4f,.986f,.062f,.556f,WhiteStone,.96f,.054f);
                h.Pod(.316f,.039f,-.709f,.18f,.221f,.148f,j%3==0?Rust:Coal,.942f,.065f);
                h.Pod(-.362f,.01f,-.096f,.087f,.012f,.087f,CopperShade);
                h.Pod(.372f,.016f,-.136f,.087f,.012f,.087f,CopperShade);
                if(j%2==0)
                {
                    h.Drum(0,.227f,-.403f,.148f,.076f,.153f,Coal,8);
                    h.Drum(0,.303f,-.403f,.085f,.179f,.061f,Rust,8);
                    h.Drum(0,.483f,-.403f,.133f,.087f,.118f,Alloy,8);
                    h.Drum(0,.569f,-.403f,.121f,.019f,.104f,Gold,8);
                }
                if(j%8==3)DocksLight(h,0,-.41f);
                if(j%7==3||j%7==4)Breakwater(h,j,rnd);
            }
            if(!industrial||rnd()<.25f)
            {
                int count=industrial?3:4+(int)(rnd()*5);
                for(int n=0;n<count;n++)
                {
                    float width=.162f+rnd()*.468f;
                    float height=width*(.52f+rnd()*1.61f);
                    h.Crag(rnd()-.5f,-.049f,-.493f-rnd()*.94f,width,height,width*1.244f,-.24f,rnd()*8f,n==0?Chalk:n%2==0?Slate:Basalt);
                }
                if(!industrial&&rnd()<.47f)h.Thicket(new V(.142f,0,-.04f),.175f,.17f+rnd()*.244f,13,rnd()<.5f?Straw:Rust,j);
            }
            h.Rotation=Quaternion.identity;
        }
        static Color CopperShade=>C(0x593e32);
        public static void DocksLight(Hull h,float x,float z)
        {
            h.Pod(x,.05f,z,.365f,.197f,.365f,Alloy);
            h.Drum(x,.21f,z,.115f,.472f,.068f,Coal,6);
            h.Drum(x,.532f,z,.092f,.122f,.09f,Gold,6);
            h.Drum(x,.671f,z,.051f,1.09f,.037f,Alloy,6);
            h.Pod(x,1.74f,z,.392f,.133f,.253f,Lamp,.98f);
            h.Pod(x,1.865f,z,.438f,.064f,.303f,Coal,.89f);
        }
        public static void Bank(Hull h,Func<float> rnd,float cut=1f)
        {
            float a=rnd()-.5f,b=rnd()-.5f;
            float shelf=Mathf.PerlinNoise(h.Center.x*.348f+4.12f,h.Center.z*.311f+24.9f);
            float height=(.32f+.72f*shelf+rnd()*.886f)*cut;
            h.Crag(0,-.028f,0,.642f,height,.703f,-.29f,rnd()*10f,Slate);
            h.Crag(a-.118f,0,b,.456f,height*1.057f,.39f,-.263f,rnd()*8f,Basalt);
            h.Crag(-b+.115f,0,a,.329f,height*.741f,.379f,-.233f,rnd()*9f,Chalk);
            for(int i=0;i<7;i++)
            {
                float angle=rnd()*6.283f;
                float r=.128f+rnd()*.182f;
                h.Crag(Mathf.Sin(angle)*.72f,-.012f,Mathf.Cos(angle)*.72f,r,height*(.112f+rnd()*.32f),r*.913f,-.26f,rnd()*9f,Slate);
            }
            if(rnd()<.57f)
            {
                var tip=h.Center;
                int seed=(int)(tip.x*7+tip.z*11);
                h.Thicket(new V(-a*1.4f,.045f,b*1.5f),.228f,.419f,13,seed%3==0?Rust:Straw,seed);
                if(shelf>.418f)h.Thicket(new V(.39f,.016f,-.421f),.157f,.239f,9,C(0xc45826),seed+13);
            }
        }
        public static void Chevron(Hull h,float x,float z,float angle,float scale)
        {
            V p=new V(x,.021f,z);
            Quaternion q=Quaternion.Euler(0,angle,0);
            for(int j=-1;j<=1;j+=2)
            {
                V v=q*new V(.56f*j,0,.0f)*scale,up=q*new V(0,0,.44f)*scale;
                h.Face(p,p+up*.41f,p+v-up*.59f,p+v-up,WhiteStone);
                h.Face(p+v-up,p+v-up*.59f,p+up*.41f,p,WhiteStone);
            }
        }
        public static void Berth(Hull h,int orientation)
        {
            h.Rotation=Quaternion.Euler(0,orientation,0);
            for(int s=-1;s<=1;s+=2)
            {
                h.Pod(2.83f*s,.006f,.151f,.078f,.012f,4.273f,WhiteStone,.995f,.016f);
                h.Pod(2.48f*s,.006f,2.94f,1.891f,.012f,.081f,WhiteStone,.994f,.013f);
                h.Pod(3.382f*s,.0f,2.51f,.09f,.017f,.978f,WhiteStone);
                h.Pod(3.5f*s,.003f,-1.576f,.821f,.022f,.43f,Coal);
                for(int j=0;j<8;j++)h.Pod((3.16f+j*.096f)*s,.025f,-1.571f,.032f,.009f,.39f,Alloy,1,.03f);
                for(int j=0;j<4;j++)h.Pod((2.59f+j*.144f)*s,.019f,-2.348f,.092f,.012f,.383f,Gold,.93f,.034f,23*s);
            }
            for(int i=-4;i<=4;i++)h.Pod(i*.353f,.014f,-2.887f,.166f,.013f,.453f,Gold,1,.01f,24);
            h.Pod(-3.663f,.006f,1.738f,1.28f,.027f,.288f,Coal);
            for(int j=0;j<10;j++)h.Pod(-4.232f+.126f*j,.034f,1.733f,.047f,.01f,.234f,Alloy);
            h.Pod(-5.32f,.01f,-1.822f,4.115f,.011f,.078f,Gold);
            for(int j=-1;j<=1;j+=2)
            {
                h.Pod(4.271f,.012f,1.391f+j*.523f,1.346f,.019f,.063f,WhiteStone);
                h.Pod(3.617f,.01f,1.39f+j*.441f,.062f,.018f,.201f,WhiteStone);
                h.Pod(4.918f,.01f,1.39f+j*.441f,.062f,.018f,.201f,WhiteStone);
            }
            Chevron(h,4.267f,1.39f,90,.515f);
            // Flush conduit covers and drainage grates mark the unloading strip.
            // Keep every usable tile flat even after the depot has been sold.
            h.Pod(-3.019f,.012f,-.3f,1.158f,.018f,3.104f,Alloy,.99f,.03f);
            for(int side=-1;side<=1;side+=2)
            {
                float x=-3.024f+side*.396f;
                h.Pod(x,.031f,-.28f,.126f,.017f,3.064f,Coal,.996f,.05f);
                h.Pod(x,.049f,-.28f,.046f,.024f,3.062f,side==1?Gold:WhiteStone);
                h.Pod(x,.018f,-1.967f,.193f,.022f,1.076f,WhiteStone);
            }
            for(int i=0;i<6;i++)
            {
                float z=-1.538f+.492f*i;
                h.Pod(-3.021f,.028f,z,.627f,.051f,.468f,i%3==0?Coal:Alloy,.91f,.061f);
                for(int j=0;j<3;j++)
                    h.Pod(-3.022f,.078f,z+(j-1)*.131f,.54f,.014f,.045f,i%3==0?Alloy:Coal);
            }
            for(int j=0;j<3;j++)
            {
                float x=-7.149f-.563f*j;
                h.Pod(x,.007f,-.013f,.554f,.052f,1.854f,Stained,.996f,.013f);
                h.Pod(x,.058f,.801f,.524f,.016f,.126f,Gold);
                h.Pod(x,.058f,-.829f,.524f,.016f,.064f,WhiteStone);
                for(int k=0;k<4;k++)h.Pod(x,.058f,-.48f+k*.293f,.391f,.024f,.098f,Coal);
            }
            h.Rotation=Quaternion.identity;
        }
    }
}
