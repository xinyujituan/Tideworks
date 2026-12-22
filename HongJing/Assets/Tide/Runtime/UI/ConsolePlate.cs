using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using static Tide.Client.Palette;
using V=UnityEngine.Vector2;
namespace Tide.Client
{
    // Shallow steel bezel with mitred corners. Geometry only, so it scales with the safe area.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class ConsolePlate:MaskableGraphic
    {
        public Color Accent;
        public bool Flat;
        readonly V[] points=new V[8];
        readonly V[] inner=new V[8];
        void Ring(V[] target,Rect r,float d,float trim)
        {
            float x=r.xMin+d,right=r.xMax-d,y=r.yMin+d,top=r.yMax-d,k=Mathf.Max(trim-d*.44f,1.4f);
            target[0]=new V(x+k,y);target[1]=new V(x,y+k);
            target[2]=new V(x,top-2);target[3]=new V(x+2,top);
            target[4]=new V(right-k,top);target[5]=new V(right,top-k);
            target[6]=new V(right,y+2);target[7]=new V(right-2,y);
        }
        static void Fill(VertexHelper vh,V a,V b,V c,V d,Color ac,Color bc)
        {
            int n=vh.currentVertCount;
            vh.AddVert(a,ac,V.zero);vh.AddVert(b,bc,V.zero);vh.AddVert(c,bc,V.zero);vh.AddVert(d,ac,V.zero);
            vh.AddTriangle(n,n+1,n+2);vh.AddTriangle(n,n+2,n+3);
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();var r=rectTransform.rect;
            float c=Flat?6:11;
            Ring(points,r,0,c);Ring(inner,r,1.4f,c);
            var top=Flat?C(0x213847,.97f):C(0x192e3a,.969f);
            var bottom=C(0x07121b,.948f);
            for(int j=0;j<8;j++)
            {
                int a=(j+1)&7;
                Color b=j==4||j==0?Accent:j==3?C(0x76909a,.98f):j==7?C(0x263b47,.93f):C(0x465b64,.96f);
                Fill(vh,points[j],points[a],inner[a],inner[j],b,b);
            }
            int start=vh.currentVertCount;
            for(int j=0;j<8;j++)vh.AddVert(inner[j],Color.Lerp(bottom,top,(inner[j].y-r.yMin)/r.height),V.zero);
            for(int j=1;j<7;j++)vh.AddTriangle(start,start+j,start+j+1);
            float x=r.xMin+9,y=r.yMax-1.1f;
            float w=Mathf.Min(39,r.width*.234f);
            Fill(vh,new V(x,y),new V(x+w,y),new V(x+w-3,y-2),new V(x,y-2),Accent,Accent);
            if(Flat)return;
            for(int j=0;j<3;j++)
            {
                x=r.xMax-33+j*5;y=r.yMin+2.4f;
                Fill(vh,new V(x,y),new V(x+3,y+4),new V(x+5,y+4),new V(x+2,y),Fade(Accent,.55f),Fade(Accent,.55f));
            }
        }
    }
    internal sealed class HoverDetails:MonoBehaviour,IPointerEnterHandler,IPointerExitHandler
    {
        public System.Action Enter,Exit;
        public void OnPointerEnter(PointerEventData e)=>Enter?.Invoke();
        public void OnPointerExit(PointerEventData e)=>Exit?.Invoke();
        void OnDisable()=>Exit?.Invoke();
    }
}
