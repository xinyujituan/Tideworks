using System;
using System.Collections.Generic;
using Tide.Sim;
using UnityEngine;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        RectTransform picker;

        void ClosePicker()
        {
            BridgeUI.Drop(picker);
            picker=null;
        }

        // Keep the form, including any fields the player has filled, under the chooser.
        RectTransform BeginPicker(string title,string note,float width,float height)
        {
            ClosePicker();
            picker=ui.Area("Choices",0,0,W,H);
            var previous=ui.In(picker);
            // The backdrop stays the same colour when the pointer leaves a tile.
            ui.Fill(0,0,W,H,Fade(Ink,.83f));
            ui.Button("",0,0,W,H,ClosePicker,Clear);
            var box=ui.Panel((W-width)/2,(H-height)/2,width,height,Navy).rectTransform;
            ui.In(box);
            ui.Fill(0,0,72,4,Amber);
            ui.Label(title,28,12,300,58,28,Text,TMPro.TextAlignmentOptions.MidlineLeft,true);
            ui.Label(note,330,13,width-430,56,16,Muted,TMPro.TextAlignmentOptions.MidlineRight);
            ui.Button("",width-70,20,44,44,ClosePicker,Deck,Text,Mark.Cross);
            return previous;
        }

        void MapTarget(float x,float y,float size,Action show)
        {
            ui.Button("",x,y,size,size,show,Clear).name="Btn·地图预览";
        }

        void ChooseMap(int current,Action<int> choose,bool online=false,bool filter=false,
            Tide.Net.Room room=null,int goal=0)
        {
            var prev=BeginPicker("选择地图",filter?"只筛选大厅里的公开房间":
                goal==TideLine.Mode?"潮线争夺  ·  仅可选择支持此目标的地图":"点击缩略图选用地图",1040,634);
            void Pick(int id){ClosePicker();choose(id);}
            for(int i=0;i<MapData.Names.Length;i++)
            {
                int id=i;
                bool active=id==current;
                bool available=!online||Array.IndexOf(NetRoomMaps(room),id)>=0;
                int cap=online?NetMaxSeats(id,goal,room):MapData.Capacities[id];
                bool valid=available&&cap>=2&&(goal!=TideLine.Mode||TideLine.Supports(id,2));
                float x=28+i%4*249,y=82+i/4*244;
                var tile=ui.Button("",x,y,236,230,valid?()=>Pick(id):null,active?Steel:Deck);
                tile.name="Btn·"+MapData.Names[id];
                var parent=ui.In((RectTransform)tile.transform);
                MapThumb(id,27,8,182);
                if(active)ui.Fill(0,0,236,3,Mint);
                if(!valid)ui.Fill(0,0,236,192,Fade(Ink,.64f));
                ui.Label(MapData.Names[id],14,191,106,36,18,active?Mint:Text,TMPro.TextAlignmentOptions.MidlineLeft,true);
                string status=!available?"未开放":!valid?"规则不符":(active?"当前  ·  ":"")+cap+" 席";
                ui.Label(status,119,191,103,36,15,active?Mint:Muted,TMPro.TextAlignmentOptions.MidlineRight);
                ui.In(parent);
            }
            if(filter)ui.Button("全部地图",28,573,184,44,()=>Pick(-1),Steel,Mint);
            ui.Button("返回",828,573,183,44,ClosePicker,Deck);
            ui.In(prev);
        }

        void ChooseResolution(int page=0)
        {
            var native=ClientOptions.NativeSize;
            var sizes=new List<Vector2Int>();
            void Offer(int w,int h)
            {
                var size=new Vector2Int(w,h);
                if(w>=960&&h>=540&&w<=native.x&&h<=native.y&&w>h&&!sizes.Contains(size))sizes.Add(size);
            }
            foreach(var r in Screen.resolutions)Offer(r.width,r.height);
            Offer(960,540);Offer(1280,720);Offer(1366,768);Offer(1440,810);Offer(1600,900);
            Offer(1920,1080);Offer(2560,1440);Offer(3840,2160);Offer(native.x,native.y);
            sizes.Sort((a,b)=>a.x==b.x?b.y.CompareTo(a.y):b.x.CompareTo(a.x));
            sizes.Insert(0,Vector2Int.zero);
            const int perPage=15;
            int rows=(Math.Min(perPage,sizes.Count-page*perPage)+2)/3;
            int bottom=97+63*rows;
            var prev=BeginPicker("分辨率",Screen.fullScreen?"全屏渲染分辨率":"窗口大小",824,bottom+70);
            for(int i=0;i<perPage&&page*perPage+i<sizes.Count;i++)
            {
                var size=sizes[page*perPage+i];
                bool selected=Options.displayWidth==size.x&&Options.displayHeight==size.y;
                ui.Button(size.x==0?"自动适配":size.x+" × "+size.y,28+i%3*260,84+i/3*63,248,52,()=>{
                    ClosePicker();
                    Options.windowed=!Screen.fullScreen;
                    Options.displayWidth=size.x;Options.displayHeight=size.y;
                    Options.ApplyDisplay();SaveOptions();
                },selected?Steel:Deck,selected?Mint:Text);
            }
            if(sizes.Count>perPage)
            {
                ui.Button("上一页",28,bottom,141,48,page>0?()=>ChooseResolution(page-1):null);
                ui.Button("下一页",180,bottom,141,48,(page+1)*perPage<sizes.Count?()=>ChooseResolution(page+1):null);
            }
            ui.Button("返回",548,bottom,248,48,ClosePicker);
            ui.In(prev);
        }
    }
}
