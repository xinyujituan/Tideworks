using Tide.Sim;
using UnityEngine;
using Button=UnityEngine.UI.Button;
using RawImage=UnityEngine.UI.RawImage;
using static Tide.Client.Palette;

namespace Tide.Client
{
    // A factory is a stable place to click. Progress and queue changes only
    // rebind the six visible slots, never replace the product under the pointer.
    public sealed partial class TideGame
    {
        const int TrayCount=6;
        readonly Button[] trayCancel=new Button[TrayCount],trayPromote=new Button[TrayCount];
        readonly RawImage[] trayIcon=new RawImage[TrayCount];
        readonly Kind[] trayKind=new Kind[TrayCount];
        Button trayPrev,trayNext,spreadIdle;
        void EaseCongestion()
        {
            var b=Command.Focus;
            if(b.owner!=Game.Self||!b.blocked||Game.Me.units>=Catalog.UnitLimit||b.queue==null||b.queue.Length==0)return;
            bool air=Catalog.Get(b.queue[0]).air;
            float zone=air?10.5f:CurrentDef(b.kind).size*.5f+2.6f;
            var movers=new System.Collections.Generic.List<int>();
            foreach(var e in Game.View.Renderable())
            {
                if(!e.idle||e.owner!=Game.Self||e.order!=Op.None||e.kind==Kind.Harvester||
                    AirOps.FixedWing(e.kind)||Catalog.Get(e.kind).building||Catalog.Get(e.kind).air!=air)continue;
                if(Mathf.Max(Mathf.Abs(e.x-b.x),Mathf.Abs(e.z-b.z))<=zone)movers.Add(e.id);
            }
            if(movers.Count==0){Note("附近没有闲置部队，请检查驻守单位和建筑");return;}
            if(Command.Submit(new Cmd{op=Op.Scatter,ids=movers.ToArray()}))
                Note("已向 "+movers.Count+" 个闲置单位下达分散指令");
        }
        RectTransform tray,emptyTray;
        int trayHash=-1;

        void Reorder(int slot,Op op)
        {
            var b=Command.Focus;
            int n=queuePage*TrayCount+slot;
            if(b.queue==null||n>=b.queue.Length||b.queue[n]!=trayKind[slot]){Note("生产队列已更新");return;}
            Command.Facility(op,trayKind[slot],n);
        }

        void TrainingTray(float y)
        {
            trainStatus=ui.Label("",10,y-2,323,23,14,Muted);
            spreadIdle=ui.Button("疏散闲置",216,y-4,115,28,EaseCongestion,Amber,Ink,Mark.Scatter,14,true);
            spreadIdle.gameObject.SetActive(false);
            ui.Fill(10,y+21,321,3,Steel);
            trainBar=ui.Fill(10,y+21,1,3,Mint);
            emptyTray=ui.Area("待命",10,y+29,321,68);
            var root=ui.In(emptyTray);
            ui.Fill(0,0,321,65,Fade(Ink,.74f));
            ui.Badge(Mark.Supply,10,15,34,Muted);
            ui.Label("等待生产指令",54,6,260,26,15,Text);
            string hint=Game.View.UsesVeterancy?(Desktop?"开工扣款    Shift 连造 5 个":"点选兵种排队，开工时扣款"):
                Desktop?"点选上方兵种    Shift 连造 5 个":"点选上方兵种加入队列";
            ui.Label(hint,54,32,260,26,14,Muted);
            ui.In(root);

            tray=ui.Area("生产队列",9,y+28,324,70);
            root=ui.In(tray);
            void Slide(int move)
            {
                queuePage+=move;trayHash=-1;trainSecond=-2;hudTick=-2;nextHud=0;
            }
            trayPrev=ui.Button("",0,0,37,70,()=>Slide(-1),Steel,Text,Mark.Previous);
            trayNext=ui.Button("",287,0,37,70,()=>Slide(1),Steel,Text,Mark.Next);
            for(int j=0;j<TrayCount;j++)
            {
                int slot=j;
                var button=trayCancel[j]=ui.Button("",0,0,38,38,()=>Reorder(slot,Op.Cancel),Deck);
                var prev=ui.In(button.GetComponent<RectTransform>());
                trayIcon[j]=CardImage(Kind.Scout,Game.Me.faction,0,3,38,29);
                trayIcon[j].name="生产中";
                ui.Fill(0,0,12,12,Fade(Ink,.92f));
                ui.Icon(Mark.Cross,0,0,12,Danger);
                ui.In(prev);
                trayPromote[j]=ui.Button("",0,40,38,30,()=>Reorder(slot,Op.Promote),Steel,Mint,Mark.Up);
            }
            ui.In(root);
            trayHash=-1;
        }

        void BindTray(EntityState b)
        {
            if(!tray)return;
            int n=b.queue?.Length??0,pages=(n+TrayCount-1)/TrayCount;
            queuePage=Mathf.Clamp(queuePage,0,Mathf.Max(0,pages-1));
            int first=queuePage*TrayCount;
            int key=n*8+queuePage;
            bool changed=key!=trayHash;
            for(int j=0;j<TrayCount;j++)
                if(first+j<n && trayKind[j]!=b.queue[first+j])changed=true;
            if(!changed)return;
            trayHash=key;trainSecond=-2;
            if(!Desktop)
            {
                for(int i=0;i<cardCount;++i)
                {
                    ref var card=ref cards[i];
                    if(!card.undo)continue;
                    int count=0;
                    for(int j=0;j<n;j++)if(b.queue[j]==card.def.kind)count++;
                    BindUndo(ref card,count);
                }
            }
            emptyTray.gameObject.SetActive(n==0);
            tray.gameObject.SetActive(n>0);
            if(n==0)return;
            trayPrev.gameObject.SetActive(pages>1);trayNext.gameObject.SetActive(pages>1);
            trayPrev.interactable=first>0;trayNext.interactable=first+TrayCount<n;
            float stride=pages>1?41:54;
            for(int j=0;j<TrayCount;j++)
            {
                int k=first+j;
                var cancel=trayCancel[j];var up=trayPromote[j];
                cancel.gameObject.SetActive(k<n);
                up.gameObject.SetActive(k>0&&k<n);
                trayKind[j]=k<n?b.queue[k]:Kind.None;
                if(k>=n)continue;
                cancel.name="Btn·取消排队"+(k+1);up.name="Btn·提前排队"+(k+1);
                float x=(pages>1?41:0)+j*stride;
                BridgeUI.Layout(cancel.GetComponent<RectTransform>(),x,0,stride-3,38);
                BridgeUI.Layout(up.GetComponent<RectTransform>(),x,40,stride-3,30);
                float side=stride-4;
                var icon=trayIcon[j];
                BridgeUI.Layout(icon.rectTransform,.5f,(38-side*.75f)/2,side,side*.75f);
                BindCard(icon,trayKind[j],Game.Me.faction);
            }
        }
    }
}
