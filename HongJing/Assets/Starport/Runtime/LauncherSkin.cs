using System;
using Tide.Client;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Tide.Client.Palette;

namespace Starport
{
    public sealed partial class StarportApp
    {
        static Color Quiet=>C(0xB9CDD2);
        static Color Night=>C(0x07141E);
        static Color Silver=>C(0xE5F0F0);
        static Color Glint=>C(0x7397A4,.46f);

        // Slots on the shared command atlas. The password toggle and checkbox
        // keep small, high-contrast line glyphs for their two states.
        enum Badge
        {
            None=-1,Shield=2,Retry=3,Squad=6,Link=8,Tags=29,Launch=32,Resume=35,
            Radio=38,Globe=39,Officer=40,Identity=41,Radar=42,Dish=43,
            Padlock=45,Exit=46,Alarm=47,Close=49,Back=52
        }
        void Insignia(Badge badge,Sign fallback,float x,float y,float side,Color tint,bool disabled=false)
        {
            if(badge!=Badge.None)
            {
                var picture=CommandArt.Icon(ui.Pane,(int)badge,x,y,side,disabled);
                if(picture&&picture.enabled&&picture.texture)return;
                float inset=side*.17f;
                x+=inset;y+=inset;side-=2*inset;
            }
            Icon(fallback,x,y,side,tint);
        }
        void Heading(Badge badge,string title,float x,float y,float width)
        {
            Insignia(badge,Sign.Profile,x,y,48,Silver);
            Label(title,x+60,y,width-60,48,28,White,true);
        }
        StarportInk Shell(float x,float y,float w,float h,float corner,Color c,string name="Surface")
        {
            var item=ui.Area(name,x,y,w,h).gameObject.AddComponent<StarportInk>();
            item.raycastTarget=false;item.solid=true;item.radius=corner;item.color=c;
            return item;
        }
        void Veil(float x,float y,float w,float h,Color a,Color b)
        {
            var layer=Shell(x,y,w,h,0,a,"Gradient");
            layer.other=b;layer.gradient=true;
        }
        StarportInk Icon(Sign mark,float x,float y,float size,Color tint)
        {
            var g=ui.Area(mark.ToString(),x,y,size,size).gameObject.AddComponent<StarportInk>();
            g.raycastTarget=false;g.shape=mark;g.color=tint;
            return g;
        }
        TextMeshProUGUI Label(string value,float x,float y,float w,float h,float size,Color color,bool bold=false)
            =>ui.Label(value,x,y,w,h,size,color,TextAlignmentOptions.MidlineLeft,bold);
        float FormWidth=>Mathf.Clamp(W*.315f,414,452);
        float FormX=>W/H<1.15f?(W-FormWidth)*.5f:Mathf.Clamp(W*.085f,68,195);
        void Brand(float x,float y)
        {
            float width=FormWidth*.88f;
            Titles.Logo(ui,x-4,y,width);
            float baseline=y+width*110f/472f+14;
            ui.Fill(x,baseline+13,52,3,Amber);
            var english=Label("T I D E W O R K S",x+66,baseline,285,27,15,Amber,true);
            english.characterSpacing=3;
        }
        void Cover(Texture2D art,float x,float y,float w,float h,float align=.5f)
        {
            if(!art){ui.Fill(x,y,w,h,Night);return;}
            var pic=ui.Picture(art,x,y,w,h);
            float ratio=w/h*art.height/art.width;
            pic.uvRect=ratio>1?new Rect(0,(1-1/ratio)*.5f,1,1/ratio):new Rect((1-ratio)*align,0,ratio,1);
        }
        // Screen background can bleed under a cutout. All interactions stay in
        // the safe rectangle chosen by BridgeUI, including a physical hinge.
        void Backdrop()
        {
            var edge=ui.ScreenToUI(new Vector2(0,Screen.height));
            float width=Screen.width/ui.Scale,height=Screen.height/ui.Scale;
            float start=Mathf.Max(edge.x,FormX+FormWidth-W*.17f);
            ui.Fill(edge.x,edge.y,width,height,Night,true);
            Cover(Resources.Load<Texture2D>("Starport/TideLanding"),start,edge.y,width+edge.x-start,height,.42f);
            float shoulder=FormX+FormWidth;
            Veil(start,edge.y,shoulder-start,height,Night,Fade(Night,.84f));
            Veil(shoulder,edge.y,W*.21f,height,Fade(Night,.84f),Fade(Night,0));
            if(W/H<1.15f)ui.Fill(edge.x,edge.y,width,height,Fade(Night,.62f));
        }
        Button ActionButton(string id,string caption,float x,float y,float width,float height,Action action,
            Color fill,Color tint,float size=18,Sign? mark=null,bool heavy=false,Badge badge=Badge.None)
        {
            var face=ui.Fill(x,y,width,height,White,true,id);
            bool linkStyle=fill.a<.04f;
            if(!linkStyle)CommandArt.Plate(face);
            var button=face.gameObject.AddComponent<Button>();
            button.enabled=false;
            button.navigation=new Navigation{mode=Navigation.Mode.None};
            button.targetGraphic=face;button.interactable=action!=null;
            button.colors=new ColorBlock{
                normalColor=fill,selectedColor=fill,
                highlightedColor=linkStyle?Fade(Amber,.14f):Color.Lerp(fill,White,.18f),
                pressedColor=linkStyle?Fade(Amber,.26f):Color.Lerp(fill,Ink,.29f),
                disabledColor=Fade(C(0x31415B),.62f),colorMultiplier=1,fadeDuration=.085f};
            button.enabled=true;
            if(action!=null)button.onClick.AddListener(()=>{
                if(Locked||ui.Changed||ui.MutedGesture)return;
                ui.Consume();action();
            });
            var old=ui.In(face.rectTransform);
            if(action==null)tint=Quiet;
            bool text=caption.Length>0;
            if(mark==Sign.Close)badge=Badge.Close;
            if(mark==Sign.Back)badge=Badge.Back;
            
            if(mark.HasValue&&!text)
            {
                float side=Mathf.Min(width-8,Mathf.Min(height-8,30));
                Insignia(badge,mark.Value,(width-side)*.5f,(height-side)*.5f,side,tint,action==null);
            }
            if(text)ui.Mid(caption,4,0,width-8,height,size,tint,heavy);
            ui.In(old);return button;
        }
        void Small(string key,string title,float x,float y,float width,Action press,Sign? mark=null,Badge badge=Badge.None)
            =>ActionButton(key,title,x,y,width,48,press,Clear,Quiet,16,mark,badge:badge);
        static void Mask(TMP_InputField t,bool shown=false)
        {
            t.inputType=shown?TMP_InputField.InputType.Standard:TMP_InputField.InputType.Password;
            t.asteriskChar='●';
            t.ForceLabelUpdate();
        }
        StarportInk visibilityIcon;
        void UpdateMask(TMP_InputField field)
        {
            Mask(field,showPassword);
            if(!visibilityIcon)return;
            visibilityIcon.shape=showPassword?Sign.Hide:Sign.Reveal;
            visibilityIcon.SetVerticesDirty();
        }
        void Field(string id,string value,string hint,Sign sign,float x,float y,float width,int max,Action<string> changed,bool secret=false)
        {
            const float height=60;
            var frame=Shell(x,y,width,height,5,Glint,id+"Frame");
            Shell(x+1.5f,y+1.5f,width-3,height-3,4,C(0x0C202C));
            var badge=id switch {
                "Account"=>Badge.Tags,"Password"=>Badge.Padlock,"Endpoint"=>Badge.Globe,
                "Appeal"=>Badge.Radio,_=>Badge.Identity};
            Insignia(badge,sign,x+7,y+10,40,Silver);
            ui.Fill(x+51,y+14,1,height-28,Glint);
            // The entire row, including the emblem, focuses the field. Inset
            // the viewport instead of shrinking the touch target.
            float editWidth=width-(secret?57:0);
            var field=ui.Field(id,value,hint,x,y,editWidth,height,secret,max);
            const float start=64;
            float textWidth=editWidth-start-10;
            BridgeUI.Layout(field.textViewport,start,0,textWidth,height);
            BridgeUI.Layout(field.textComponent.rectTransform,0,0,textWidth,height);
            BridgeUI.Layout(field.placeholder.rectTransform,0,0,textWidth,height);
            field.transition=Selectable.Transition.None;
            field.targetGraphic.color=Clear;
            var edge=ui.Pane.GetChild(ui.Pane.childCount-1).GetComponent<Image>();
            if(edge&&edge!=field.targetGraphic)edge.color=Clear;
            field.selectionColor=Fade(Amber,.37f);
            field.caretColor=Amber;
            field.textComponent.fontSize=19;
            field.textComponent.fontSizeMax=19*ui.TextSize;
            field.textComponent.color=White;
            field.onValueChanged.AddListener(s=>changed(s));
            field.onSelect.AddListener(_=>frame.color=Amber);
            field.onDeselect.AddListener(_=>{if(frame)frame.color=Glint;});
            fields.Add(field);
            field.onSubmit.AddListener(_=>{
                if(Locked||!fields.Contains(field)||!field.isActiveAndEnabled)return;
                int next=fields.IndexOf(field)+1;
                if(next<fields.Count){focusLater=fields[next];focusAt=Time.frameCount+1;}
                else if(view==ScreenKind.Login||view==ScreenKind.Register||view==ScreenKind.Endpoint||view==ScreenKind.Profile)SubmitAccount();
            });
            if(secret)
            {
                var eye=ActionButton("Reveal","",x+width-57,y+4,51,52,()=>{
                    showPassword=!showPassword;UpdateMask(field);
                },Clear,Quiet,21,showPassword?Sign.Hide:Sign.Reveal);
                visibilityIcon=eye.GetComponentInChildren<StarportInk>();
                UpdateMask(field);
            }
        }
    }
}
