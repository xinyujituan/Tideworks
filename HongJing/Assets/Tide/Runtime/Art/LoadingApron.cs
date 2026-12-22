using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    internal static partial class HarborWorks
    {
        // A recessed freight apron. These permanent markings are flush with
        // the terrain and can be paved over when a factory is commissioned.
        public static void FreightStrip(Hull h,V origin,Quaternion turn)
        {
            var old=h.Center;
            h.Center=origin-turn*new V(-5.02f,0,-3.035f);
            h.Rotation=turn;
            PadLines(h);
            h.Rotation=Quaternion.identity;
            h.Center=old;
        }
        static void PadLines(Hull h)
        {
            for (int s=-1;s<=1;s+=2)
            {
                float x=-5.02f+s*1.596f;
                h.Pod(x,.002f,-3.035f,1.311f,.013f,2.331f,Stained,.997f,.053f);
                h.Pod(x,.015f,-3.035f,1.216f,.011f,2.264f,Outrigger,.998f,.054f);
                for (int j=0;j<6;j++)
                    h.Pod(x,.026f,-4.016f+j*.39f,1.146f,.015f,.362f,j%3==0?Alloy:Stained,.994f,.124f);
                h.Pod(x+s*.706f,.007f,-3.06f,.072f,.011f,2.485f,WhiteStone);
                for (int j=0;j<5;j++)
                    h.Pod(x-.466f+.232f*j,.013f,-4.346f,.113f,.011f,.311f,Gold,.974f,.04f,33);
            }
            h.Pod(-5.02f,.006f,-3.826f,1.831f,.012f,.331f,Coal);
            for(int j=0;j<17;j++)
                h.Pod(-5.874f+.105f*j,.019f,-3.824f,.049f,.011f,.296f,Alloy);
            Chevron(h,-5.02f,-2.946f,0,.583f);
            h.Pod(-5.028f,.007f,-6.112f,4.632f,.013f,.078f,WhiteStone);
            for(int j=0;j<7;j++)
                h.Pod(-6.256f+j*.408f,.009f,-6.351f,.199f,.014f,.368f,Gold,.985f,.023f,-32);
        }

        public static Mesh DockGate()
        {
            var h=new Hull();
            var iron=C(0x263745);
            var ceramic=C(0xc9c5b5);
            var band=C(0x167586);
            for(int s=-1;s<=1;s+=2)
            {
                float x=1.596f*s;
                h.Plated(x,.037f,.023f,1.247f,.222f,2.188f,iron,.067f,.948f);
                h.Plated(x,.249f,.056f,1.15f,.749f,1.982f,ceramic,.065f,.849f,.248f,.078f);
                h.Pod(x,.534f,.083f,1.126f,.196f,1.979f,band,.952f,.165f,.022f);
                h.Plated(x,.992f,.102f,.921f,.115f,1.642f,Alloy,.043f);
                h.Pod(x,1.105f,.246f,.791f,.067f,.992f,Coal,.955f,.162f);
                // Ribbed covers, safety stripe, hose reels and two pipe circuits.
                for(int j=0;j<7;j++)h.Pod(x,1.171f,-.16f+j*.126f,.625f,.043f,.077f,Stained);
                for(int j=-1;j<=1;j+=2)
                {
                    var a=new V(x+j*.275f,1.256f,.852f);
                    var b=new V(x+j*.275f,1.256f,1.609f);
                    h.Pipe(a,b,j<0?.076f:.096f,Outrigger);
                    h.Pipe(a,a-V.up*.212f,.074f,iron);
                    h.Pipe(b,b-V.up*.296f,.081f,Alloy);
                    h.Pod(x+j*.452f,.14f,-.905f,.138f,.883f,.261f,Stained,.901f,.135f,.0f,.119f);
                    h.Pod(x+j*.49f,.269f,-1.048f,.051f,.317f,.046f,Lamp);
                }
                h.Pod(x,.199f,-1.022f,.624f,.613f,.211f,Coal,.971f,.052f);
                for(int j=0;j<5;j++)h.Pod(x,.262f+.099f*j,-1.134f,.562f,.039f,.054f,Alloy);
                h.Pod(x,.811f,-1.046f,.635f,.102f,.169f,iron);
                h.Pod(x,.832f,-1.132f,.444f,.041f,.029f,Pilot);
                h.Plated(x+.419f*s,.103f,.615f,.415f,.898f,.764f,Enamel,.037f,.807f,.184f);
                h.Drum(x,.976f,-.431f,.208f,.188f,.201f,Outrigger,12);
                h.Drum(x,1.163f,-.431f,.159f,.038f,.146f,Gold,12);
                h.Rod(new V(x-.133f,1.214f,-.44f),new V(x+.135f,1.214f,-.44f),.031f,iron);
                h.Fence(new V(x+s*.492f,1.045f,-.451f),new V(x+s*.492f,1.045f,.801f),.185f,Gold,.023f);
                var basePoint=new V(x-s*.528f,.146f,.654f);
                h.Tube(basePoint,basePoint+V.up*1.476f,.065f,iron);
                h.Tube(basePoint+V.up*1.48f,basePoint+V.up*1.549f,.092f,Lamp);
            }
            // An open drive-through bay with narrow overhead pipes, no false wall.
            h.Gantry(new V(-1.123f,1.391f,.761f),new V(1.123f,1.391f,.761f),.146f,.058f,iron);
            h.Tube(new V(-1.103f,1.523f,.664f),new V(1.103f,1.523f,.664f),.054f,Enamel);
            for(int j=-2;j<=2;j++)
                h.Pod(j*.255f,1.449f,.566f,.178f,.079f,.031f,j%2==0?Caution:Coal);
            return h.Finish("码头 07 • 伸缩装卸廊");
        }
    }

    internal sealed partial class Island
    {
        Mesh dockGate;
        struct Apron
        {
            internal V origin;
            internal Quaternion turn;
            internal float reveal;
            internal bool clear;
        }
        Apron[] aprons;
        int apronTick=-1;
        void SetupAprons(bool makeGate=true)
        {
            if(makeGate)dockGate=HarborWorks.DockGate();
            aprons=new Apron[map.capacity];
            for(int j=0;j<map.capacity;j++)
            {
                int sx=map.spawnX[j],sz=map.spawnZ[j];
                int dx=sx<=map.width/2?1:-1, dz=sz<=map.height/2?1:-1;
                var turn=Quaternion.Euler(0,dz>0?0:180,0);
                // World.Deploy mirrors X and Z independently at every quay.
                V origin=new V(sx-5.02f*dx,0,sz-3.035f*dz);
                aprons[j]=new Apron {origin=origin,turn=turn};
            }
        }
        void DrawAprons(Snapshot frame,Aerosols air,bool grid,bool far)
        {
            if(far)return;
            bool refresh=frame.tick!=apronTick;
            apronTick=frame.tick;
            for (int i=0;i<aprons.Length;i++)
            {
                ref Apron dock=ref aprons[i];
                var center=dock.origin;
                if(!GeometryUtility.TestPlanesAABB(frustum,new Bounds(center,new V(6,4,6))))continue;
                if(refresh||dock.reveal<=0)
                {
                    int x=Mathf.RoundToInt(center.x),z=Mathf.RoundToInt(center.z);
                    bool free=map.Inside(x,z) && frame.fog[z*map.width+x]==2;
                    const int width=2,depth=1;
                    for(int dx=-width;free&&dx<=width;dx++)
                    for(int dz=-depth;free&&dz<=depth;dz++)
                    {
                        if(!map.Inside(x+dx,z+dz)){free=false;break;}
                        int cell=x+dx+(z+dz)*map.width;
                        free=(map.cells[cell]==TerrainKind.Ground || Demolition.Cleared(frame,cell)) && frame.fog[cell]==2;
                    }
                    // A tile and all its neighbours must be visible. No occupancy
                    // query is made against an opponent's hidden world.
                    if(free)foreach(var actor in frame.Renderable())
                    {
                        float dx=Mathf.Abs(actor.x-center.x), dz=Mathf.Abs(actor.z-center.z);
                        if(dx>6 || dz>6)continue;
                        var kind=Catalog.Get(actor.kind);
                        if(kind.air)continue;
                        float extent=kind.building?kind.size*.5f:actor.kind==Kind.Ore?1.35f:.96f;
                        if(dx<2.25f+extent && dz<1.19f+extent)
                        {
                            free=false;
                            break;
                        }
                    }
                    dock.clear=free;
                }
                if(grid||!dock.clear){dock.reveal=0;continue;}
                dock.reveal=Mathf.MoveTowards(dock.reveal,1f,Time.unscaledDeltaTime*3.1f);
                var offset=center-V.up*(1.754f*(1-Mathf.SmoothStep(0,1,dock.reveal)));
                Graphics.RenderMesh(reliefParams,dockGate,0,Matrix4x4.TRS(offset,dock.turn,V.one));
                DrawCalls++;
                if(dock.reveal<.972f)continue;
                for(int s=-1;s<=1;s+=2)
                    air.Lamp(offset+dock.turn*new V(1.596f*s,.401f,-1.17f),C(0xff9c3a),.89f,.52f);
            }
        }
    }
}
