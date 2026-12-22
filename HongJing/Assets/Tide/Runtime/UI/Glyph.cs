using UnityEngine;
using UnityEngine.UI;
namespace Tide.Client
{
    internal enum Mark
    {
        Flag, Play, Home, Signal, Book, Network, Settings, Exit, Quartz, Energy, Units, Clock,
        Build, Fleet, Group, Cross, Menu, Stop, Aim, Anchor, Back, Loop, Expand, Plus, Minus,
        Map, Check, Repair, Bin, Alert, Wing, Eye, Gear, Core, Turbine, Storage, Foundry, Launch,
        Tech, Relay, Outpost, Hospital, Guard, Truck, Radar, Arrow, Dot, Pause, Replay, Lock,
        Scatter, Force, Thrust, Tank, Helmet, Chain, Patrol, Supply, Up, Next, Previous, Tail, RallyHome, AddSquad, RemoveSquad, HangarSlot,
        Agent, Scope, Drone
    }

    // Stroke designs use the same 24 x 24 coordinate system from map marks to the title emblem.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class Glyph:MaskableGraphic
    {
        Mark type;
        public Mark Type {get=>type;set{type=value;SetVerticesDirty();}}
        VertexHelper v;
        float scale;
        Vector2 origin;
        Vector2 P(float x,float y)=>origin+new Vector2(x,-y)*scale;
        void Point(Vector2 p)=>v.AddVert(p,color,Vector2.zero);
        void Tri(float x,float y,float a,float b,float c,float d)
        {
            int i=v.currentVertCount;Point(P(x,y));Point(P(a,b));Point(P(c,d));v.AddTriangle(i,i+1,i+2);
        }
        void L(float x,float y,float a,float b,float width=1.85f)
        {
            Vector2 p=P(x,y),q=P(a,b),t=(q-p).normalized*(scale*width*.5f),n=new Vector2(-t.y,t.x);
            p-=t*.28f;q+=t*.28f;
            // A transparent fringe covers subpixel strokes on non-MSAA canvases.
            Vector2 feather=n.normalized*Mathf.Min(n.magnitude*.72f,.56f);
            int i=v.currentVertCount;
            Point(p+n-feather);Point(q+n-feather);Point(q-n+feather);Point(p-n+feather);
            v.AddTriangle(i,i+1,i+2);v.AddTriangle(i,i+2,i+3);
            Color32 transparent=color;transparent.a=0;
            v.AddVert(p+n+feather,transparent,Vector2.zero);v.AddVert(q+n+feather,transparent,Vector2.zero);
            v.AddVert(q-n-feather,transparent,Vector2.zero);v.AddVert(p-n-feather,transparent,Vector2.zero);
            v.AddTriangle(i+4,i+5,i+1);v.AddTriangle(i+4,i+1,i);
            v.AddTriangle(i+3,i+2,i+6);v.AddTriangle(i+3,i+6,i+7);
        }
        void Path(params float[] p){for(int j=2;j<p.Length;j+=2)L(p[j-2],p[j-1],p[j],p[j+1]);}
        void Circle(float x,float y,float r,float width=1.85f)
        {
            for(int i=0;i<18;i++)
            {
                float a=i*Mathf.PI/9,b=(i+1)*Mathf.PI/9;
                L(x+Mathf.Cos(a)*r,y+Mathf.Sin(a)*r,x+Mathf.Cos(b)*r,y+Mathf.Sin(b)*r,width);
            }
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            v=vh;v.Clear();var rect=rectTransform.rect;
            scale=Mathf.Min(rect.width,rect.height)/24f;
            origin=rect.center+new Vector2(-12,12)*scale;
            switch(type)
            {
                case Mark.Flag:
                    Tri(1,14,11,1,11,14);Tri(13,5,23,14,13,14); Path(2,17,12,21,22,17); L(5,15,12,17.3f,1.1f);L(12,17.3f,19,15,1.1f);break;
                case Mark.Play: Tri(6,3,21,12,6,21);break;
                case Mark.Home: Path(2,12,12,3,22,12);Path(5,10,5,21,19,21,19,10);L(12,15,12,21,4);break;
                case Mark.Exit: Path(12,3,4,3,4,21,12,21);Path(15,7,21,12,15,17);L(10,12,21,12);break;
                case Mark.Settings:case Mark.Gear:
                    Circle(12,12,7);Circle(12,12,2.3f);
                    for(int i=0;i<8;i++){float t=i*Mathf.PI*.25f;L(12+Mathf.Cos(t)*7,12+Mathf.Sin(t)*7,12+Mathf.Cos(t)*10,12+Mathf.Sin(t)*10,2.5f);}break;
                case Mark.Network: Circle(12,12,9.5f);L(3,12,21,12);Path(12,3,8,8,8,16,12,21,16,16,16,8,12,3);break;
                case Mark.Quartz:Path(3,9,7,4,17,4,21,9,12,21,3,9,21,9); Path(8,9,12,21,16,9,12,4,8,9);break;
                case Mark.Energy:Tri(13,1,3,14,15,14);Tri(10,10,21,10,10,23);break;
                case Mark.Clock:Circle(12,12,9.2f);Path(12,6,12,12,16,14);break;
                case Mark.Book:Path(12,7,7,4,2,4,2,18,7,18,12,21,17,18,22,18,22,4,17,4,12,7,12,21);break;
                case Mark.Replay:Path(3,5,3,11,9,11);Path(3,11,6,5,13,3,20,8,20,15,16,20,8,20,5,17);Tri(10,8,16,12,10,16);break;
                case Mark.Build:case Mark.Foundry:Path(2,20,2,7,9,11,9,7,15,11,16,3,20,3,22,20,2,20);L(6,15,7,15,2.5f);L(11,15,12,15,2.5f);L(16,15,17,15,2.5f);break;
                case Mark.Fleet:case Mark.Units: Path(3,10,12,3,21,10);Path(3,15,12,8,21,15);Tri(5,21,12,14,19,21);break;
                case Mark.Group:case Mark.Expand:
                    Path(3,8,3,3,8,3);Path(16,3,21,3,21,8);Path(3,16,3,21,8,21);Path(16,21,21,21,21,16);
                    if(type==Mark.Group)Circle(12,12,4);break;
                case Mark.Map:Path(2,6,9,3,15,6,22,3,22,18,15,21,9,18,2,21,2,6);L(9,3,9,18);L(15,6,15,21);break;
                case Mark.Cross:L(5,5,19,19);L(5,19,19,5);break;
                case Mark.Menu:L(3,6,21,6);L(3,12,21,12);L(3,18,21,18);break;
                case Mark.Stop:Path(8,3,16,3,21,8,21,16,16,21,8,21,3,16,3,8,8,3);L(9,12,15,12,8);break;
                case Mark.Pause:L(8,5,8,19,4);L(16,5,16,19,4);break;
                case Mark.Scatter:
                    L(4,4,20,20);L(4,20,20,4);Path(4,10,4,4,10,4);Path(14,4,20,4,20,10);
                    Path(4,14,4,20,10,20);Path(14,20,20,20,20,14);break;
                case Mark.Force:
                    // Downward shell and impact line, distinct at a glance from Attack Move's reticle.
                    L(12,1.5f,12,10,4f);Tri(6,9,18,9,12,16.5f);
                    Path(1.5f,20,7,20,12,18.5f,17,20,22.5f,20);
                    L(2,12,6,16,2.1f);L(22,12,18,16,2.1f);break;
                case Mark.Thrust:
                    Path(2,5,9,12,2,19);Path(9,5,16,12,9,19);L(17,4,21,4);L(21,4,21,20);L(21,20,17,20);break;
                case Mark.Tank:
                    Path(2,14,21,14,19,19,5,19,2,14);L(5,12,17,12,2.5f);
                    Path(6,11,8,6,14,6,16,11);L(15,8,23,7,2);L(7,16,8,17);L(12,16,13,17);L(16,16,17,17);break;
                case Mark.Helmet:
                    Path(2,14,3,8,8,4,15,4,20,9,21,14,2,14);L(2,14,23,14,2.7f);
                    Path(6,14,8,19,13,21,17,19,18,14);L(8,5,9,10);L(15,5,14,10);break;
                case Mark.Chain:Path(9,16,6,19,2,15,9,8,13,12);Path(15,8,18,5,22,9,15,16,11,12);L(8,16,16,8);break;
                case Mark.Patrol:
                    Circle(5,7,3);Circle(19,17,3);Path(8,7,20,7,17,4);Path(16,17,4,17,7,20);break;
                case Mark.Supply:
                    Path(3,8,12,3,21,8,21,17,12,21,3,17,3,8);L(7,12,17,12,3);L(12,7,12,17,3);break;
                case Mark.Up:Path(5,15,12,8,19,15);break;
                case Mark.Next:Path(8,5,15,12,8,19);break;
                case Mark.Previous:Path(16,5,9,12,16,19);break;
                case Mark.Agent:
                    Path(5,10,8,4,12,5,16,4,19,10);L(2,10,22,10,2.7f);
                    Path(4,14,7,18,10,18,12,14,14,18,17,18,20,14);L(4,14,20,14,2.3f);break;
                case Mark.Scope:
                    Circle(12,12,8);L(12,1,12,8);L(12,16,12,23);L(1,12,8,12);L(16,12,23,12);
                    L(11,12,13,12,2.8f);break;
                case Mark.Drone:
                    Tri(12,1,23,20,12,15);Tri(12,1,12,15,1,20);L(12,14,12,22,2.7f);break;
                case Mark.Aim:Circle(12,12,7);L(12,1,12,8);L(12,16,12,23);L(1,12,8,12);L(16,12,23,12);break;
                case Mark.Guard:case Mark.Anchor:Path(3,6,12,2,21,6,19,16,12,22,5,16,3,6);Path(7,11,12,7,17,11);break;
                case Mark.Back:Path(10,5,3,12,10,19);L(3,12,21,12);break;
                case Mark.Arrow:Path(9,5,16,12,9,19);break;
                case Mark.Loop:Path(4,12,4,7,20,7,16,3);Path(20,12,20,17,4,17,8,21);break;
                case Mark.Tail:
                    Circle(5,17,2.6f);Path(8,17,14,17,14,8,21,8);
                    Path(17,4,21,8,17,12);L(4,4,4,10);L(8,6,8,12);break;
                case Mark.RallyHome:
                    Path(4,13,4,9,7,6,17,6,21,10,21,17,12,17);Path(16,13,12,17,16,21);
                    Path(1,11,4,14,7,11);break;
                case Mark.AddSquad:case Mark.RemoveSquad:
                    Circle(8,7,4);Path(1,20,2,16,8,13,13,16,14,20);L(14,10,23,10,2.65f);
                    if(type==Mark.AddSquad)L(18.5f,5.5f,18.5f,14.5f,2.65f);break;
                case Mark.HangarSlot:
                    Path(2,20,2,7,12,3,22,7,22,20);L(0,20,24,20);L(7,12,17,12);L(12,9,12,17);break;
                case Mark.Plus:L(12,4,12,20);L(4,12,20,12);break;
                case Mark.Minus:L(4,12,20,12);break;
                case Mark.Check:Path(3,12,9,18,21,5);break;
                case Mark.Core:Path(3,20,7,12,9,12,9,5,15,5,15,12,17,12,21,20,3,20);L(12,1,12,6);L(6,9,18,9);L(10,17,14,17);break;
                case Mark.Turbine:Circle(12,12,2.7f);Tri(10,11,15,5,12,1);Tri(14,12,16,19,22,18);Tri(11,14,4,13,2,19);L(12,14,12,22);break;
                case Mark.Storage:Path(3,7,12,2,21,7,21,17,12,22,3,17,3,7,12,12,21,7);L(12,12,12,22);break;
                case Mark.Tech:Path(9,3,9,10,3,19,4,21,20,21,21,19,15,10,15,3);L(7,3,17,3);L(7,14,17,14);break;
                case Mark.Relay:case Mark.Signal:case Mark.Radar:Circle(12,9,2);Path(8,4,6,9,8,14);Path(16,4,18,9,16,14);Path(3,2,1,9,3,15);Path(21,2,23,9,21,15);Path(8,22,12,11,16,22);break;
                case Mark.Outpost:Path(5,22,5,3,20,8,5,13);L(2,21,11,21);break;
                case Mark.Hospital:L(12,3,12,21,5);L(3,12,21,12,5);break;
                case Mark.Repair:Path(4,17,12,9,12,5,16,2,16,7,21,7,18,12,15,12,7,21,4,17);break;
                case Mark.Bin:Path(5,7,7,21,17,21,19,7);L(3,6,21,6);L(9,3,15,3);L(12,10,12,17);break;
                case Mark.Lock:Path(5,10,19,10,19,21,5,21,5,10);Path(8,10,8,6,10,4,14,4,16,6,16,10);L(12,14,12,17,2.8f);break;
                case Mark.Alert:Path(12,2,1,21,23,21,12,2);L(12,9,12,14);L(12,16.5f,12,17.6f);break;
                case Mark.Truck:Path(2,6,15,6,15,10,19,10,22,14,22,17,2,17,2,6);Circle(6,18,2.3f);Circle(17,18,2.3f);break;
                case Mark.Wing:case Mark.Launch:
                    Tri(12,1,10,14,14,14);Tri(11,6,1,16,11,13);Tri(13,6,23,16,13,13);
                    L(12,7,12,20,3.6f);Tri(7,22,12,16,17,22);break;
                case Mark.Eye:Path(2,12,7,6,17,6,22,12,17,18,7,18,2,12);Circle(12,12,3);break;
                default:Circle(12,12,6,5);break;
            }
        }
    }
}
