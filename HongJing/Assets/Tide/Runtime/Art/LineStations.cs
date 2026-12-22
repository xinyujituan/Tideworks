using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;
namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        // Shared immutable imported meshes are owned by Unity. Keep the
        // instance batches outside the range used by the harbour yard.
        readonly Material[] surface=new Material[OpposingNode+1];
        readonly Mesh[] stationParts=new Mesh[5];
        static readonly string[] stationFiles={"01_Footing","02_Truss","03_Jacket","04_Pump","04_Aerial"};
        readonly float[] linearSpace=new float[TideLine.Count];
        void PrepareCoats()
        {
            var shader=Resources.Load<Shader>("Tide/FrostSurface");
            for(int i=0;i<surface.Length;i++)surface[i]=new Material(shader)
            {
                name="野战涂层 "+i,enableInstancing=SystemInfo.supportsInstancing
            };
            surface[0].SetColor("_Fleet",C(0x929386));
            for(int i=0;i<stationFiles.Length;i++)
            {
                stationParts[i]=Resources.Load<Mesh>("Tide/Frost/Breakwater_"+stationFiles[i]);
                if(!stationParts[i])throw new System.InvalidOperationException("未导入泵站组件 "+stationFiles[i]);
            }
        }
        void Coated(Mesh model,int key,int coat,V pos,Quaternion rotation,V scale,bool shadow=true,Loss role=Loss.None)
        {
            bool cast=shadow&&!Low;
            int id=1000000+key*32+coat+(cast?0:16);
            DrawWearable(model,id,surface[coat],cast,Matrix4x4.TRS(pos,rotation,scale),role:role);
        }
        static float SmoothStage(float value)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(value));
        static V SiteCenter(LineNode n)=>new V(n.x,.039f,n.z);
        static V Cabinet(LineNode n)=>SiteCenter(n)+new V(n.id>3?-.71f:.71f,0,n.id>3?.57f:-.57f);
        void Occupation(Snapshot view,int self,float cell,float dt)
        {
            if(view.victory!=TideLine.Mode||view.nodes==null||view.nodes.Length!=TideLine.Count)return;
            int mine=(uint)self<view.players.Length?view.players[self].team:view.players[0].team;
            float time=view.tick+Mathf.Clamp01(age/interval);
            surface[FriendlyNode].SetColor("_Fleet",Accessible?C(0x356BAB):C(0x176A71));
            surface[OpposingNode].SetColor("_Fleet",Accessible?C(0xC97821):C(0x90382D));
            int inRange=0;
            foreach(var e in view.Renderable())
            {
                if(e.owner<0||Catalog.Get(e.kind).air||Catalog.Get(e.kind).building)continue;
                foreach(var node in view.nodes)
                {
                    V cabinet=Cabinet(node);float x=e.x-cabinet.x,z=e.z-cabinet.z;
                    if(x*x+z*z<.43f)inRange|=1<<node.id;
                }
            }
            float size=TideLine.Radius,margin=(size+1.35f)/cell;
            foreach(var n in view.nodes)
            {
                // The pad is walkable. Sink the machinery for a crossing
                // unit, using only entities delivered in this player's view.
                float height=linearSpace[n.id]=Mathf.MoveTowards(linearSpace[n.id],(inRange&(1<<n.id))!=0?.07f:1,dt*4.8f);
                Vector2 anchor=rig.Pixel(n.x,n.z);
                if(anchor.x < -margin||anchor.y < -margin||anchor.x>Screen.width+margin||anchor.y>Screen.height+margin)continue;
                V p=Cabinet(n);
                bool held=n.owner>=0;
                Color paint=LineTint(n.owner,mine,Accessible);
                float progress=(float)n.progress/TideLine.CaptureTicks;
                float stage=held?1:progress;
                int coat=!held?0:n.owner==mine?FriendlyNode:OpposingNode;
                var q=Quaternion.Euler(0,n.id>3?180:0,0);
                Coated(stationParts[0],0,0,p-V.up*.034f,q,V.one);
                // Rise from below ground, preserving true scale and pivot.
                float truss=SmoothStage(stage*3.4f);
                float enclosure=SmoothStage((stage-.275f)*2.94f);
                float equipment=SmoothStage((stage-.595f)*2.47f);
                float drop=1.02f*(1-height);
                if(truss>0&&height>.55f)Coated(stationParts[1],1,0,p-V.up*(drop+.469f*(1-truss)),q,V.one);
                if(enclosure>0&&height>.55f)Coated(stationParts[2],2,coat,p-V.up*(drop+.49f*(1-enclosure)),q,V.one);
                int head=n.beacon?4:3;
                if(equipment>0&&height>.51f)
                {
                    if(n.beacon)q=Quaternion.Euler(0,n.id*79+(n.linked&&!n.contested?time*1.9f:0),0);
                    Coated(stationParts[head],head,coat,p-V.up*(drop+(n.beacon?.972f:.628f)*(1-equipment)),q,V.one);
                }
                if(HideSignals)continue;
                int steps=Low||cell>.035f?36:80;
                float band=Mathf.Max(cell*1.5f,.014f);
                bool active=n.contested||progress>0;
                Color line=n.contested?Amber:paint;
                fx.Ring(SiteCenter(n),size+band,band*1.45f,Fade(Ink,active?.45f:.25f),steps,true);
                fx.Ring(SiteCenter(n)+V.up*.005f,size,band,Fade(line,active?.91f:.48f),steps,true);
                if(progress>0)fx.Arc(SiteCenter(n)+V.up*.008f,size-band*1.8f,band*2,LineTint(n.captor,mine,Accessible),progress,steps);
                float h=held?(n.beacon?1.04f:.74f)*height:.17f;
                V center=p+V.up*(h+cell*7);
                float r=Mathf.Clamp(cell*8,.064f,.74f);
                int shape=n.beacon?4:8;
                markers.Ring(center,r+cell*1.35f,cell*4.5f,Ink,shape);
                markers.Ring(center+V.up*.002f,r,cell*2.6f,line,shape);
                if(n.linked&&!n.contested)markers.Tile(center,r*.30f,paint);
                else if(held)markers.ScreenBeam(center-V.right*r*.56f,center+V.right*r*.56f,cell*2.6f,Amber);
            }
        }
    }
}
