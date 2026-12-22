using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using static Tide.Client.Palette;
using Image = UnityEngine.UI.Image;
using Object = UnityEngine.Object;
using Button = UnityEngine.UI.Button;

namespace Tide.Client
{
    internal sealed class BridgeUI:IDisposable
    {
        readonly Canvas canvas;
        readonly RectTransform root;
        readonly GraphicRaycaster raycaster;
        readonly List<RaycastResult> hits = new List<RaycastResult>();
        readonly PointerEventData point;
        readonly TMP_FontAsset font;
        readonly Action click;
        public RectTransform Pane {get; private set;}
        public RectTransform Base {get; private set;}
        public float W {get;private set;}
        public float H {get;private set;}
        public float Scale {get;private set;}
        public float TextSize=1,DragUnits=13;
        public float DragPixels=>Mathf.Max(10,DragUnits*Scale);
        public int ConsumedFrame {get;private set;}=-1;
        public bool MutedGesture {get;set;}
        // A second finger always mutes buttons. The battlefield still needs
        // to distinguish a stationary two-finger tap from a pinch or pan.
        public bool TouchExcursion {get;set;}
        public void Consume()=>ConsumedFrame=Time.frameCount;
        int width,height;
        Rect safe;
        public BridgeUI(Canvas canvas,Action click)
        {
            this.canvas=canvas;this.click=click;
            root=(RectTransform)canvas.transform;
            canvas.gameObject.layer=LayerMask.NameToLayer("UI");
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            raycaster=canvas.GetComponent<GraphicRaycaster>()??canvas.gameObject.AddComponent<GraphicRaycaster>();
            point=new PointerEventData(EventSystem.current);
            font=TMP_FontAsset.CreateFontAsset(Resources.Load<Font>("Tide/TideSans"),58,6,GlyphRenderMode.SDFAA,2048,2048,AtlasPopulationMode.Dynamic,true);
            font.name="Tide Sans 动态";
            font.atlasPopulationMode=AtlasPopulationMode.Dynamic;
            font.TryAddCharacters("0123456789 -+%./:[]ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz潮界工事离线遭遇战设备置联机指挥中心");
            Measure(1);
        }
        public void Dispose()
        {
            if(font==null)return;
            foreach(var tex in font.atlasTextures)Object.Destroy(tex);
            Object.Destroy(font.material);Object.Destroy(font);
        }
        Rect windowSafe,hinge;
        public bool CutoutPreview {get;set;}
        public bool Split=>hinge.width>0;
        public float GapStart=0,GapEnd=0;
        public bool Changed=>Screen.width!=width||Screen.height!=height||Screen.safeArea!=windowSafe;
        public bool Obstructed(Vector2 screen)=>!safe.Contains(screen)||Split&&hinge.Contains(screen);
        public void Measure(float factor,bool avoidFold=false,bool battle=false)
        {
            width=Screen.width;height=Screen.height;windowSafe=Screen.safeArea;
            safe=windowSafe;
            if(safe.width<10||safe.height<10)safe=new Rect(0,0,width,height);
            if(CutoutPreview)safe=new Rect(.052f*width,.042f*height,.906f*width,.934f*height);
            hinge=default;
            // A full-height display cutout separates two usable surfaces. The optional
            // centre strip also supports devices which only report their outer insets.
            Rect separator=default;
            foreach(var cut in Screen.cutouts)
            {
                if(cut.height>height*.71f&&cut.xMin>width*.28f&&cut.xMax<width*.72f)
                    separator=cut;
                if(cut.width>width*.71f&&cut.yMin>height*.23f&&cut.yMax<height*.77f)
                {
                    if(cut.yMin-safe.yMin>safe.yMax-cut.yMax)safe.yMax=cut.yMin-4;
                    else safe.yMin=cut.yMax+4;
                }
            }
            if(avoidFold&&separator.width<1)
                separator=new Rect(width*.486f,0,width*.028f,height);
            if(separator.width>0)
            {
                float l=separator.xMin-6,r=separator.xMax+6;
                if(!battle||Mathf.Min(l-safe.xMin,safe.xMax-r)<safe.width*.41f)
                {
                    // Keep forms and confirmations intact on the wider half.
                    if(l-safe.xMin>=safe.xMax-r)safe.xMax=l;
                    else safe.xMin=r;
                }
                else hinge=new Rect(l,0,r-l,height);
            }
            float normal=Mathf.Min(safe.width/1250f,safe.height/804f);
            Scale=Mathf.Max(.1f,Mathf.Min(normal*factor,Mathf.Min(safe.width/1120f,safe.height/740f)));
            if(Split)Scale=Mathf.Min(Scale,Mathf.Min(hinge.xMin-safe.xMin,safe.xMax-hinge.xMax)/569f);
            W=safe.width/Scale;H=safe.height/Scale;
            GapStart=Split?(hinge.xMin-safe.xMin)/Scale:0;
            GapEnd=Split?(hinge.xMax-safe.xMin)/Scale:0;
            canvas.scaleFactor=Scale;
        }
        public Vector2 ScreenToUI(Vector2 pixel)=>new Vector2((pixel.x-safe.xMin)/Scale,(safe.yMax-pixel.y)/Scale);
        public Vector2 UIToScreen(Vector2 p)=>new Vector2(safe.xMin+p.x*Scale,safe.yMax-p.y*Scale);
        public string HitName(Vector2 screen)
        {
            if(ConsumedFrame==Time.frameCount)return "UI consumed";
            if(Obstructed(screen))return "obstructed";
            return Hit(screen)?hits[0].gameObject.name:"field";
        }
        public bool Hit(Vector2 screen)
        {
            if(ConsumedFrame==Time.frameCount)return true;
            if(Obstructed(screen))return true;
            hits.Clear();point.Reset();point.position=screen;raycaster.Raycast(point,hits);return hits.Count>0;
        }
        public void Reset()
        {
            Drop(Base);
            Base=Rect(root,"Chart",safe.xMin/Scale,(height-safe.yMax)/Scale,W,H);
            Pane=Base;
        }
        public static void Drop(RectTransform panel)
        {
            if(!panel)return;
            panel.gameObject.SetActive(false);
            Object.Destroy(panel.gameObject);
        }
        public RectTransform In(RectTransform panel){var old=Pane;Pane=panel;return old;}
        public static void Layout(RectTransform t,float x,float y,float w,float h)
        {
            t.anchorMin=t.anchorMax=t.pivot=new Vector2(0,1);
            t.anchoredPosition=new Vector2(x,-y);t.sizeDelta=new Vector2(Mathf.Max(0,w),Mathf.Max(0,h));
        }
        public static RectTransform Rect(RectTransform parent,string name,float x,float y,float w,float h)
        {
            var t=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            t.gameObject.layer=parent.gameObject.layer;
            t.SetParent(parent,false);Layout(t,x,y,w,h);return t;
        }
        public RectTransform Area(string name,float x,float y,float w,float h)=>Rect(Pane,name,x,y,w,h);
        public Image Fill(float x,float y,float w,float h,Color color,bool blocks=false,string name="Rule")
        {
            var a=Area(name,x,y,w,h).gameObject.AddComponent<Image>();
            a.color=color;a.raycastTarget=blocks;return a;
        }
        public Image Panel(float x,float y,float w,float h,Color? color=null,bool blocks=true,string name="Panel")
        {
            Fill(x+2,y+3,w,h,Fade(Ink,.35f));
            var panel=Fill(x,y,w,h,color??Fade(Navy,.955f),blocks,name);
            Fill(x,y,w,1,Fade(Muted,.43f));
            return panel;
        }
        public RawImage Picture(Texture t,float x,float y,float w,float h,bool blocks=false)
        {
            var a=Area("Map",x,y,w,h).gameObject.AddComponent<RawImage>();
            a.texture=t;a.raycastTarget=blocks;return a;
        }
        public void Harbor(float dark)
        {
            var image=Resources.Load<Texture2D>("Tide/Harbor");
            float a=(float)width/height*image.height/image.width;
            var pic=Picture(image,-safe.xMin/Scale,-(height-safe.yMax)/Scale,width/Scale,height/Scale);
            pic.uvRect=a>1?new Rect(0,(1-1/a)*.5f,1,1/a):new Rect(.5f*(1-a),0,a,1);
            if(dark>0)Shade(dark);
        }
        public void Shade(float alpha)=>Fill(-safe.xMin/Scale,-(height-safe.yMax)/Scale,width/Scale,height/Scale,Fade(Ink,alpha),true,"Shade");
        public TextMeshProUGUI Label(string caption,float x,float y,float w,float h,float size=18,Color? tint=null,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft,bool bold=false,string name="Label")
        {
            var t=Area(name,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font=font;t.fontSize=size*TextSize;t.color=tint??Palette.Text;t.alignment=align;
            t.richText=false;t.raycastTarget=false;t.textWrappingMode=TextWrappingModes.NoWrap;
            t.overflowMode=TextOverflowModes.Ellipsis;
            t.enableAutoSizing=true;
            t.fontSizeMax=t.fontSize;
            t.fontSizeMin=Mathf.Min(t.fontSize,Mathf.Max(10.5f,t.fontSize*.78f));
            t.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;
            t.text=caption??"";return t;
        }
        public TextMeshProUGUI Mid(string caption,float x,float y,float w,float h,float size=18,Color? tint=null,bool bold=false)
            =>Label(caption,x,y,w,h,size,tint,TextAlignmentOptions.Midline,bold);
        public TextMeshProUGUI Wrap(string caption,float x,float y,float w,float h,float size=16,Color? tint=null)
        {
            var text=Label(caption,x,y,w,h,size,tint,TextAlignmentOptions.TopLeft);
            text.textWrappingMode=TextWrappingModes.Normal;
            return text;
        }
        public void Badge(Mark type,float x,float y,float size,Color tint)
        {
            int index=CommandArt.Symbol(type);
            if(index<0)Icon(type,x,y,size,tint);
            else CommandArt.Icon(Pane,index,x-2,y-2,size+4);
        }
        public Glyph Icon(Mark type,float x,float y,float size,Color tint)
        {
            var g=Area(type.ToString(),x,y,size,size).gameObject.AddComponent<Glyph>();
            g.Type=type;g.color=tint;g.raycastTarget=false;return g;
        }
        public Button Button(string text,float x,float y,float w,float h,Action action,Color? fill=null,Color? tint=null,Mark? icon=null,float size=18,bool bold=false,Color? iconColor=null)
        {
            var bg=Fill(x,y,w,h,White,true,"Btn·"+text);
            if(fill==Amber&&w>=140&&h>=44)CommandArt.Plate(bg);
            var button=bg.gameObject.AddComponent<Button>();
            // Selectable fades from white when its ColorBlock changes while active.
            // Enable only after binding, so the first frame uses the final tint.
            button.enabled=false;
            button.navigation=new Navigation{mode=Navigation.Mode.None};
            var c=fill??Deck;
            button.targetGraphic=bg;
            button.colors=new ColorBlock{normalColor=c,highlightedColor=c.a==0?c:Color.Lerp(c,White,.105f),
                selectedColor=c,pressedColor=c.a==0?c:Color.Lerp(c,Ink,.25f),disabledColor=Fade(Steel,.51f),colorMultiplier=1,fadeDuration=.095f};
            button.interactable=action!=null;button.enabled=true;
            if(action!=null)button.onClick.AddListener(()=>{
                if(Changed||MutedGesture)return;
                Consume();click();action();
            });
            var old=In(bg.rectTransform);
            Color tc=action==null?Muted:tint??Palette.Text;
            if(!string.IsNullOrEmpty(text))
                Mid(text,4,0,w-8,h,size,tc,bold);
            else if(icon.HasValue)
            {
                float side=Mathf.Min(28,Mathf.Min(w,h)*.55f);
                var mark=icon.Value;
                if(mark is Mark.Cross or Mark.Menu or Mark.Plus or Mark.Minus or Mark.Back or Mark.Arrow or Mark.Next or Mark.Previous)
                    Icon(mark,(w-side)/2,(h-side)/2,side,action==null?Muted:iconColor??tc);
                else Badge(mark,(w-side)/2,(h-side)/2,side,action==null?Muted:iconColor??tc);
            }
            In(old);
            return button;
        }
        public Button Primary(string text,float x,float y,float w,float h,Action action,Mark? icon=null)
            =>Button(text,x,y,w,h,action,Amber,Ink,icon,19,true);
        // The entire 48-unit row is draggable. The narrow track and the
        // larger handle have independent rects for accurate end stops.
        public void Slider(string name,float x,float y,float width,int low,int high,int value,Action<int> apply)
        {
            var hit=Fill(x,y,width,48,Clear,true,name);
            var original=In(hit.rectTransform);
            float span=width-22;
            Fill(11,21,span,6,Line);
            var rail=Area("Fill area",11,21,span,6);
            In(rail);
            var fill=Fill(0,0,0,0,Mint).rectTransform;
            fill.pivot=Vector2.one*.5f;
            In(hit.rectTransform);
            var slide=Area("Travel",11,8,span,32);
            In(slide);
            var thumb=Fill(0,0,20,0,White,true,"Handle");
            thumb.rectTransform.pivot=Vector2.one*.5f;
            In(original);
            var slider=hit.gameObject.AddComponent<UnityEngine.UI.Slider>();
            slider.navigation=new Navigation{mode=Navigation.Mode.None};
            slider.targetGraphic=thumb;
            slider.colors=new ColorBlock{normalColor=Mint,highlightedColor=White,selectedColor=Mint,
                pressedColor=Amber,disabledColor=Muted,colorMultiplier=1,fadeDuration=.08f};
            slider.wholeNumbers=true;slider.minValue=low;slider.maxValue=high;
            slider.fillRect=fill;slider.handleRect=thumb.rectTransform;
            slider.SetValueWithoutNotify(value);
            slider.onValueChanged.AddListener(n=>{Consume();apply(Mathf.RoundToInt(n));});
        }
        public static void Activate(TMP_InputField field)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if(field is AndroidCredentialField credential){credential.Edit();return;}
#endif
            field.ActivateInputField();
        }

        public TMP_InputField Field(string name,string value,string hint,float x,float y,float w,float h,bool secret=false,int limit=64)
        {
            var back=Fill(x,y,w,h,Ink,true,name);
            Fill(x,y+h-2,w,2,Line);
            var prev=In(back.rectTransform);
            TMP_InputField field;
#if UNITY_ANDROID && !UNITY_EDITOR
            if(name is "Account" or "Password" or "Net·account" or "Net·password")
            {
                var credential=back.gameObject.AddComponent<AndroidCredentialField>();
                credential.Secret=secret;
                credential.shouldActivateOnSelect=false;
                field=credential;
            }
            else
#endif
                field=back.gameObject.AddComponent<TMP_InputField>();
            var viewport=Area("Viewport",11,0,w-22,h);
            viewport.gameObject.AddComponent<RectMask2D>();
            In(viewport);
            var text=Label("",0,0,w-22,h,18);
            text.overflowMode=TextOverflowModes.Overflow;
            var ph=Label(hint,0,0,w-22,h,17,Muted);
            field.textViewport=viewport;field.textComponent=text;field.placeholder=ph;
            field.targetGraphic=back;field.characterLimit=limit;field.richText=false;
            field.lineType=TMP_InputField.LineType.SingleLine;
            field.contentType=secret?TMP_InputField.ContentType.Password:TMP_InputField.ContentType.Standard;
            field.text=value??"";field.customCaretColor=true;field.caretColor=Mint;
            field.selectionColor=Fade(Mint,.29f);
            In(prev);
            return field;
        }
    }
}
