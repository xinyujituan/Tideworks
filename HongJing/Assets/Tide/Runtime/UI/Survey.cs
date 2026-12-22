using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // Offline seat order is identical to PlaySetup. A lobby with mutable
        // teams shows neutral potential starts until its configuration is final.
        void Survey(MapData map,float x,float y,float width,int active=0,bool free=false,int[] teams=null)
        {
            ui.Fill(x-3,y-3,width+6,width+6,Line);
            var paper=Resources.Load<Texture2D>("Tide/Survey"+map.id);
            if(!paper)
            {
                preview?.Dispose();
                preview=new SeaChart(map);
                preview.Update(null,0,null,false,false,false);
                ui.Picture(preview.Image,x,y,width,width);
            }
            else ui.Picture(paper,x,y,width,width);
            var allies=Options.accessible?C(0x8eebd4):C(0x99ef9d);
            var enemy=Options.accessible?C(0xffad55):C(0xff805d);
            var own=Options.accessible?C(0x4cbbff):Mint;
            for(int i=0;i<(active==0?map.capacity:active);i++)
            {
                int slot=active==0?i:i*map.capacity/active;
                float u=x+width*(map.spawnX[slot]+.5f)/map.width;
                float v=y+width-width*(map.spawnZ[slot]+.5f)/map.height;
                Color ink=active==0?C(0xbbe2e7):i==0?own:(teams!=null?teams[i]==teams[0]:!free&&i<active/2)?allies:enemy;
                float side=active==0?11:width>350?22:17;
                void Badge(float d,Color paint)
                {
                    var obj=ui.Fill(u,v,d,d,paint,false,"ChartPin").rectTransform;
                    obj.pivot=Vector2.one*.5f;
                    obj.anchoredPosition=new Vector2(u,-v);
                    obj.localRotation=Quaternion.Euler(0,0,45);
                }
                Badge(side+6,Ink);
                Badge(side+2,ink);
                Badge(side-2.6f,i==0&&active>0?ink:Ink);
                if(i==0&&active>0)
                {
                    var me=ui.Icon(Mark.Play,u-8,v-35,16,own).rectTransform;
                    me.pivot=Vector2.one*.5f;
                    me.anchoredPosition=new Vector2(u,-v+27);
                    me.localRotation=Quaternion.Euler(0,0,-90);
                }
                if(active>0)
                    ui.Mid((i+1).ToString(),u-13,v-13,26,26,14,i==0?Ink:Text,true);
            }
            for(int a=0;a<2;a++)for(int b=0;b<2;b++)
            {
                ui.Fill(x+(width-19)*a,y+(width-2)*b,19,2,Mint);
                ui.Fill(x+(width-2)*a,y+(width-19)*b,2,19,Mint);
            }
        }
        static string Passage(int id)
        {
            switch(id)
            {
                case 0:return "双桥常开。沿盐路推进，留队守住侧面的矿区。";
                case 1:return "中央潮道退潮时开放。涨潮前转向四座常通桥，或沿两岸绕行。";
                case 2:return "中央沉坞外有四条水道。控制外圈桥头，防备侧翼包抄。";
                case 3:return "双堤的潮道同时开闭。沿两翼白桥分兵，避开涨潮。";
                case 4:return "四座风向站扼守中央山口，沿外圈长桥抢占下一片矿区。";
                case Frontier.Id:return "177 格大地图。沿公路推进，抢占街区楼房与路口矿区。";
                case SnowTown.Id:return "雪路穿过海关街区。沿主街推进，分兵从货栈背后包抄。";
                default:return "外环四道长堤可绕行。内环四处潮口同时开闭，白桥常通。";
            }
        }
    }
}
