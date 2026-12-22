#if !TIDE_PUBLIC
using System.Collections;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Tide.Sim;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        IEnumerator InspectArmoury()
        {
            compendiumPage=0;gallerySide=0;galleryKind=Kind.Bastion;
            int factionBefore=side;
            yield return PressUI("作战手册");
            yield return PressUI("生产与克制");
            Check(compendiumPage==2&&groundIndex.Concat(supportIndex).Distinct().Count()==Catalog.Units.Length+1&&supportIndex.Contains(Kind.Flak)&&
                Catalog.Units.All(k=>groundIndex.Contains(k)||supportIndex.Contains(k)),"every unit has a picture and reference");
            if(ui.Split)
            {
                var cards=ui.Base.GetComponentsInChildren<UnityEngine.UI.Button>()
                    .Where(b=>b.name.StartsWith("Btn·图鉴·")).ToArray();
                int left=0,right=0;
                var corners=new Vector3[4];
                var camera=bridge.renderMode==RenderMode.ScreenSpaceOverlay?null:bridge.worldCamera;
                foreach(var card in cards)
                {
                    ((RectTransform)card.transform).GetWorldCorners(corners);
                    float xmin=ui.ScreenToUI(RectTransformUtility.WorldToScreenPoint(camera,corners[0])).x;
                    float xmax=ui.ScreenToUI(RectTransformUtility.WorldToScreenPoint(camera,corners[2])).x;
                    if(xmin>=0&&xmax<=ui.GapStart)left++;
                    if(xmin>=ui.GapEnd&&xmax<=ui.W)right++;
                }
                Check(left==(groundIndex.Length+1)/2&&right==groundIndex.Length/2,"unobstructed field cards "+left+" / "+right);
            }
            yield return Picture("field-ground",.08f);
            yield return PressUI("图鉴·Runner");
            Check(compendiumPage==4&&galleryKind==Kind.Runner&&gallery!=null,"index to medium armour scene");
            yield return PressUI("空中与支援");
            Check(compendiumPage==3&&gallery==null,"release model in air index");
            yield return Picture("field-support",.08f);
            yield return PressUI("图鉴·Rotor");
            Check(compendiumPage==4&&galleryKind==Kind.Rotor&&gallery!=null,"index to rotor scene");
            gallerySide=0;galleryKind=Kind.Bastion;
            yield return PressUI("步战协同");
            Check(compendiumPage==5,"combined arms manual");
            yield return Picture("inspection-infantry",.074f);
            yield return PressUI("装备检阅");
            if(gallery==null){Check(false,"missing equipment scene");yield break;}
            Check(gallery.Plate.width==(Options.quality==0?576:1008),"handbook resolution");
            yield return Picture("inspection-tank",.123f);
            yield return PressUI("转动炮塔");
            Check(gallery.Action==1&&galleryKind==Kind.Bastion,"turret animation");
            yield return PressUI("自动旋转");
            float last=gallery.Yaw;
            yield return new WaitForSecondsRealtime(.1f);
            Check(gallery.Turning&&Mathf.Abs(Mathf.DeltaAngle(last,gallery.Yaw))>.4f,"rotate");
            var target=ui.Base.GetComponentInChildren<GalleryGesture>();
            var pointer=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,pointerId=19,delta=Vector2.right*82*ui.Scale};
            last=gallery.Yaw;
            ExecuteEvents.Execute(target.gameObject,pointer,ExecuteEvents.pointerDownHandler);
            pointer.pointerId=21;
            ExecuteEvents.Execute(target.gameObject,pointer,ExecuteEvents.dragHandler);
            Check(gallery.Turning&&gallery.Yaw==last,"ignore foreign contact");
            pointer.pointerId=19;
            ExecuteEvents.Execute(target.gameObject,pointer,ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(target.gameObject,pointer,ExecuteEvents.pointerUpHandler);
            Check(!gallery.Turning&&Mathf.Abs(Mathf.DeltaAngle(last,gallery.Yaw))>29,"inspect drag");
            yield return PressUI("放大");
            Check(gallery.Zoom>1,"inspect detail");
            yield return PressUI("复位");
            Check(gallery.Zoom==1&&!gallery.Turning,"return to initial view");

            string path=Path.Combine(report,"handbook.csv");
            File.WriteAllText(path,"faction,type,parts,solid,edge,pink,truncated\n");
            var targetFrame=RenderTexture.GetTemporary(200,144,0,RenderTextureFormat.ARGB32);
            var photo=new Texture2D(200,144,TextureFormat.RGBA32,false);
            try
            {
                for(int f=0;f<Nations.Count;f++)
                {
                    yield return PressUI("切换国家");
                    yield return PressUI(Catalog.Factions[f]);
                    Check(ScreenPage==Page.Country&&previewCountry.choice==f&&side==factionBefore,"read-only nation preview "+f);
                    yield return PressUI("检阅该国");
                    for(int mode=0;mode<racks.Length;mode++)
                    {
                        yield return PressUI(rackTabs[mode]);
                        var list=racks[mode];
                        foreach(Kind kind in list)
                        {
                            yield return PressUI("检阅·"+kind);
                            yield return new WaitForEndOfFrame();
                            var saved=RenderTexture.active;
                            try
                            {
                                Graphics.Blit(gallery.Plate,targetFrame);
                                RenderTexture.active=targetFrame;
                                photo.ReadPixels(new Rect(0,0,200,144),0,0,false);
                            }
                            finally { RenderTexture.active=saved; }
                            var color=photo.GetRawTextureData<Color32>();
                            int solid=0,edge=0,pink=0;
                            for(int i=0;i<color.Length;i++)
                            {
                                Color32 c=color[i];
                                if(c.a<234)continue;
                                solid++;
                                if(i<200||i>=200*143||i%200==0||i%200==199)edge++;
                                if(c.r>224&&c.g<30&&c.b>221)pink++;
                            }
                            int cut=ui.Base.GetComponentsInChildren<TextMeshProUGUI>().Count(t=>t.isTextTruncated);
                            File.AppendAllText(path,$"{f},{kind},{gallery.Pieces},{solid},{edge},{pink},{cut}\n");
                            Check(galleryKind==kind&&gallerySide==f&&gallery.Active==gallery.Pieces&&gallery.Pieces>0
                                &&solid>350&&solid<23000&&edge==0&&pink<9&&cut==0,"inspect "+f+" "+kind+" solid="+solid+" crop="+edge+" pink="+pink+" clip="+cut);
                            if(kind==Kind.Bastion||kind==Kind.Yard)
                                yield return Picture("nation-"+f.ToString("00")+"-"+kind,.035f);
                            if(f==0&&kind==Kind.Weaver)
                            {
                                yield return PressUI("转动炮塔");
                                Check(gallery.Action==1&&gallery.Pieces==4,"Weaver hull with driven wheels, mounting, elevating pods and scanner");
                                yield return Picture("inspection-Weaver",1.13f);
                            }
                            if(f==Tidemark27.Nation&&kind==Kind.Bastion)
                            {
                                yield return PressUI("转动炮塔");
                                Check(gallery.Action==1&&gallery.Pieces==4,"Tidemark articulated mantlet");
                                yield return Picture("inspection-Tidemark",.87f);
                            }
                            if(f==0&&kind>=Kind.Runner)
                            {
                                if(kind==Kind.Carrier)yield return PressUI("开合舱门");
                                yield return Picture("inspection-"+kind,kind==Kind.Carrier?1.46f:.1f);
                                if(kind==Kind.Modular)
                                {
                                    for(int j=1;j<=crewOptions.Length;j++)
                                    {
                                        yield return PressUI("切换乘员");
                                        var crew=crewOptions[j%crewOptions.Length];
                                        Check(gallery.Crew==crew&&gallery.Pieces==2,"module "+crew);
                                        yield return Picture("inspection-kit-"+crew,.08f);
                                    }
                                }
                            }
                            if(f==0&&kind==Kind.Guard)
                            {
                                yield return PressUI("切换动作");
                                yield return Picture("inspection-rifle",.24f);
                                for(int i=0;i<3;i++)yield return PressUI("切换动作");
                                Check(gallery.Action==4,"limping pose");
                                yield return Picture("inspection-limp",.29f);
                                yield return PressUI("切换动作");
                                Check(gallery.Action==0&&gallery.Infantry,"drill loop");
                            }
                            if(f==0&&kind==Kind.Medic)
                            {
                                yield return PressUI("切换动作");
                                yield return PressUI("切换动作");
                                Check(gallery.Action==2&&gallery.Infantry,"medic treatment");
                                yield return Picture("inspection-care",.67f);
                            }
                            if(f==1&&kind==Kind.Tempest)
                            {
                                yield return PressUI("模拟飞行");
                                yield return Picture("inspection-wing",.84f);
                            }
                            if(f==1&&kind==Kind.Yard)
                            {
                                int end=gallery.Pieces;
                                yield return PressUI("演示建造");
                                yield return new WaitForEndOfFrame();
                                Check(gallery.Active==1&&gallery.Stage==0,"only the foundation");
                                while(gallery.Stage<1)yield return null;
                                yield return Picture("inspection-skeleton",.86f);
                                Check(gallery.Active==2&&gallery.Stage==1,"frame before walls");
                                while(gallery.Stage<2)yield return null;
                                yield return new WaitForSecondsRealtime(.53f);
                                Check(gallery.Active==3&&gallery.Stage==2,"roof and cladding");
                                while(gallery.Stage<4)yield return null;
                                yield return Picture("inspection-forge",.09f);
                                Check(gallery.Active==end&&end>4,"equipment is installed");
                            }
                        }
                    }
                }
            }
            finally { RenderTexture.ReleaseTemporary(targetFrame);Destroy(photo); }
            var old=gallery.Plate;
            yield return PressUI("基础指挥");
            yield return null;
            Check(gallery==null&&!old&&side==factionBefore,"close gallery without changing player faction");
            Open(Page.Port);
            yield return null;
            yield return InspectFieldTrauma();
        }
    }
}
#endif
