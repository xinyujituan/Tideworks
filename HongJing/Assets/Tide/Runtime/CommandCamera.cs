using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Tide.Sim;

namespace Tide.Client
{
    public sealed class CommandCamera
    {
        public readonly Camera Output;
        readonly CinemachineBrain brain;
        readonly CinemachineCamera rig;
        readonly Quaternion direction=Quaternion.Euler(40,-33,0);
        readonly Vector3 east, north;
        public Vector2 Center {get;private set;}
        public Vector2 Desired {get;private set;}
        public float Size {get;private set;}=7.86f;
        public float Target {get;private set;}=7.86f;
        public bool Overview;
        public bool Changing => Mathf.Abs(Target-Size)>.005f || (Desired-Center).sqrMagnitude>.0001f;
        int pixelWidth,pixelHeight;
        public float UnitsPerPixel => Size*2/pixelHeight;
        float Aspect => Mathf.Max(.1f,(float)pixelWidth/pixelHeight);
        public void Resolution()
        {
            int oldWidth=pixelWidth,oldHeight=pixelHeight;
            pixelWidth=Mathf.Max(1,Screen.width);
            pixelHeight=Mathf.Max(1,Screen.height);
            if(oldWidth>0&&(pixelWidth!=oldWidth||pixelHeight!=oldHeight))
            {
                // A pivot captured in the old viewport is no longer valid.
                anchor=false;Target=Size=Mathf.Clamp(Size,MinSize,MaxSize);
                Desired=Center=Limit(Center);
            }
        }
        public float MaxSize => Overview?84f:(map?.Expanded==true?22f:map?.id==Frontier.Id?20f:14.3f)*Mathf.Min(1f,(16f/9f)/Aspect);
        public float MinSize => Mathf.Min(MaxSize,map?.id==SnowTown.Id?1.64f:map?.id==Frontier.Id?1.89f:4.5f);
        MapData map;
        Vector2 pivot;
        bool anchor;

        public CommandCamera(Camera camera)
        {
            Resolution();Output=camera;
            camera.orthographic=true; camera.orthographicSize=Size;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Palette.Ink;
            camera.nearClipPlane=.2f;camera.farClipPlane=350f;
            camera.allowMSAA=false;
            brain=camera.GetComponent<CinemachineBrain>()??camera.gameObject.AddComponent<CinemachineBrain>();
            brain.UpdateMethod=CinemachineBrain.UpdateMethods.ManualUpdate;
            rig=new GameObject("Tide • 战术视角").AddComponent<CinemachineCamera>();
            rig.Lens=LensSettings.FromCamera(camera);
            rig.Lens.ModeOverride=LensSettings.OverrideModes.Orthographic;
            east=direction*Vector3.right;
            north=Vector3.Cross(east,Vector3.up);
        }

        public void SetBoard(MapData board,bool bench=false,Snapshot opening=null,int seat=0)
        {
            map=board;
            Overview=bench;
            // Seat numbers and physical start slots need not coincide when
            // friends share a team. Start at the local core without panning
            // across the map from another player's seat on the first frame.
            var home=new Vector2(board.spawnX[0],board.spawnZ[0]);
            if(opening!=null&&!bench)
                foreach(var e in opening.Renderable())
                    if(e.owner==seat&&(e.kind==Kind.Core||opening.story.NoBuild&&!Catalog.Get(e.kind).building)){home=new Vector2(e.x,e.z);break;}
            float narrow=Mathf.Clamp01((1.57f-Aspect)*1.73f);
            var lead=new Vector2(home.x<=board.width/2?.92f:-.92f,home.y<=board.height/2?2.1f:-2.1f);
            Target=Size=Mathf.Clamp(9.38f+1.53f*narrow,MinSize,MaxSize);
            Seek(home+lead,true);
        }

        // Hand the battle over with the first formation visible. Account for
        // the production tray in the close composition. Zoom still honours the
        // same maximum field of view on all aspect ratios.
        public void HarborLens(float approach=0,bool clear=false,bool left=false)
        {
            float t=Mathf.Clamp01(approach);
            float narrow=Mathf.Clamp01((1.72f-Aspect)*1.32f);
            var near=Vector2.Lerp(new Vector2(13.58f,14.56f),new Vector2(16.02f,16.73f),narrow);
            var focus=clear?new Vector2(19.63f,19.82f):new Vector2(19.20f,20.29f);
            if(left&&!clear)focus=new Vector2(20.38f,21.05f);
            float lens=Mathf.Lerp(8.618f+narrow*1.75f,(clear?6.048f:6.564f)+narrow*1.21f,t);
            SetSize(lens,true);
            Seek(Vector2.Lerp(near,focus,t),true);
        }

        // Keep the contact line clear of the construction tray, including
        // mirrored tablet layouts. Replay capture uses the same lens travel.
        public void ColumnLens(float approach=0,bool clear=false,bool left=false,float follow=0)
        {
            float t=Mathf.Clamp01(approach),narrow=Mathf.Clamp01((1.74f-Aspect)*1.52f);
            var contact=Vector2.Lerp(new Vector2(29.17f,28.754f),new Vector2(32.07f,32.491f),Mathf.Clamp01(follow));
            var pan=Vector2.Lerp(new Vector2(30.02f,30.38f),contact,.224f+t*.776f);
            float lens=Mathf.Lerp(7.763f+narrow*2.186f,(clear?3.821f:4.365f)+narrow*1.284f,t);
            SetSize(lens,true);
            if(!clear)
            {
                float shift=left?-.1f:.1f;
                pan+=new Vector2(east.x,east.z)*shift*lens;
            }
            Seek(pan,true);
        }

        public void DistrictLens(float advance=0,float zoom=0,bool clean=false,bool mirror=false)
        {
            float narrow=Mathf.Clamp01((1.69f-Aspect)*1.56f);
            float size=Mathf.Lerp(7.48f+narrow*1.51f,(clean?3.81f:5.097f)+narrow*1.1f,zoom);
            SetSize(size,true);
            var handover=clean?new Vector2(75.10f,79.56f):new Vector2(76.4f,78.65f);
            var junction=clean?new Vector2(79.291f,80.237f):new Vector2(79.62f,80.053f);
            var point=Vector2.Lerp(handover,junction,advance);
            if(!clean&&mirror)point-=new Vector2(east.x,east.z)*size*.22f;
            Seek(point,true);
        }
        public void Seek(Vector2 point,bool instant=false)
        {
            Desired=Limit(point);anchor=false;
            if(instant) { Center=Desired; Apply(); }
        }
        Vector2 Limit(Vector2 p)
        {
            if(map==null) return p;
            float inset=Mathf.Min(Size*.49f,map.width*.25f);
            return new Vector2(Mathf.Clamp(p.x,inset,map.width-1-inset),Mathf.Clamp(p.y,inset,map.height-1-inset));
        }
        Vector2 GroundOffset(Vector2 screenDelta,float size)
        {
            var v=(east*screenDelta.x+north*(screenDelta.y/.64278761f))*(2*size/pixelHeight);
            return new Vector2(v.x,v.z);
        }
        public Vector2 Ground(Vector2 screen)=>Center+GroundOffset(screen-new Vector2(pixelWidth*.5f,pixelHeight*.5f),Size);
        // Pan to the projected silhouette of a high unit. This changes only
        // the camera centre, never an order destination or sensor query.
        public Vector2 Above(float x,float z,float height)
        {
            float d=height*(.76604444f/.64278761f);
            return new Vector2(x+d*north.x,z+d*north.z);
        }
        public Vector2 Pixel(float x,float z,float y=0)
        {
            float k=1/UnitsPerPixel;
            var d=new Vector3(x-Center.x,y,z-Center.y);
            return new Vector2(pixelWidth*.5f+Vector3.Dot(east,d)*k,pixelHeight*.5f+(.64278761f*Vector3.Dot(north,d)+.76604444f*y)*k);
        }
        public void Drag(Vector2 pixelDelta,float sensitivity=1)
        {
            Center=Desired=Limit(Center-GroundOffset(pixelDelta,Size)*sensitivity);
            anchor=false;
        }
        public void Move(Vector2 axes,float speed)
        {
            Desired=Limit(Desired+GroundOffset(axes*(Screen.height*.78f*speed),Size));
            anchor=false;
        }
        public void Zoom(Vector2 screen,float factor,bool immediate=false)
        {
            Target=Mathf.Clamp((immediate?Size:Target)*factor,MinSize,MaxSize);
            pivot=screen-new Vector2(Screen.width*.5f,Screen.height*.5f);
            anchor=true;
            if(immediate) Frame(1);
        }
        public void SetSize(float size,bool instant)
        {
            Target=Mathf.Clamp(size,MinSize,MaxSize); anchor=false;
            if(instant){ Size=Target; Apply(); }
        }
        public void Frame(float dt)
        {
            float s=Size;
            Target=Mathf.Clamp(Target,MinSize,MaxSize);
            Size=Mathf.Lerp(Size,Target,1-Mathf.Exp(-18*dt));
            if(Mathf.Abs(Size-Target)<.002f) Size=Target;
            if(anchor)
            {
                Vector2 adjust=GroundOffset(pivot,s-Size);
                Desired+=adjust;Center+=adjust;
                if(Target==Size)anchor=false;
            }
            Desired=Limit(Desired);
            Center=Limit(Vector2.Lerp(Center,Desired,1-Mathf.Exp(-17*dt)));
            Apply();
        }
        void Apply()
        {
            rig.Lens.OrthographicSize=Size;
            rig.transform.SetPositionAndRotation(new Vector3(Center.x,0,Center.y)-direction*Vector3.forward*(Size>22?Mathf.Max(42,Size*1.39f):30f),direction);
            brain.ManualUpdate();
        }
    }
}
