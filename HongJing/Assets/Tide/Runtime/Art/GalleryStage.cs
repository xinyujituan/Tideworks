using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Tide.Sim;
using V=UnityEngine.Vector3;
using Obj=UnityEngine.Object;

namespace Tide.Client
{
    // The spin gesture is local to the handbook portrait. It cannot become
    // a battlefield input, even while reading the handbook in a match.
    internal sealed class GalleryGesture:MonoBehaviour,IPointerDownHandler,IPointerUpHandler,IDragHandler,IEndDragHandler
    {
        public Action<Vector2> Move;
        int contact=int.MaxValue;
        public void OnPointerDown(PointerEventData data)
        {
            if(contact==int.MaxValue&&data.button==PointerEventData.InputButton.Left)contact=data.pointerId;
        }
        public void OnDrag(PointerEventData data)
        {
            if(data.pointerId==contact)Move?.Invoke(data.delta);
        }
        public void OnPointerUp(PointerEventData data){if(data.pointerId==contact)contact=int.MaxValue;}
        public void OnEndDrag(PointerEventData data)=>OnPointerUp(data);
        void OnDisable()=>contact=int.MaxValue;
        void OnApplicationFocus(bool active){if(!active)contact=int.MaxValue;}
    }

    internal sealed class GalleryStage:IDisposable
    {
        const int Layer=29;
        static readonly V origin=new V(500,12,500);
        readonly GameObject root;
        readonly Camera lens;
        readonly Material paint,jacket,shade;
        Material winter,fieldCoat;
        readonly Mesh floor;
        readonly Transform contact;
        readonly Texture2D bones;
        public readonly RenderTexture Plate;
        readonly List<Section> pieces=new List<Section>(12);
        sealed class Section
        {
            public Transform item;
            public string label;
            public V basePosition;
            public float bearing,height;
            public int stage;
        }
        Kind kind;
        public Kind Crew {get;private set;}
        int faction;
        float azimuth,tilt,time,zoom,progress=1,drawIn;
        V center;
        float radius;
        bool dirty;
        bool needsRender;
        public bool Turning {get;private set;}
        public bool Building=>Catalog.Get(kind).building;
        public bool Infantry=>!FleetRenderer.AssaultAircraft(kind)&&FleetRenderer.IsInfantry(kind);
        public int Action {get;private set;}
        public int Stage=>progress<.246f?0:progress<.5f?1:progress<.75f?2:progress<1?3:4;
        public float Yaw=>azimuth;
        public float Zoom=>zoom;
        public int Pieces=>pieces.Count;
        public int Active
        {
            get
            {
                int count=0;
                foreach(var p in pieces)if(p.item.gameObject.activeSelf)count++;
                return count;
            }
        }
        public GalleryStage(bool light)
        {
            Plate=new RenderTexture(light?576:1008,light?412:720,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB)
            {
                name="军械所 / 模型台",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
                useMipMap=false,autoGenerateMips=false,antiAliasing=1
            };
            Plate.Create();
            root=new GameObject("检阅席"){hideFlags=HideFlags.HideAndDontSave};
            root.transform.position=origin;
            var eye=new GameObject("检阅镜头",typeof(Camera)){hideFlags=HideFlags.HideAndDontSave};
            eye.transform.SetParent(root.transform,false);
            lens=eye.GetComponent<Camera>();lens.enabled=false;
            lens.orthographic=true;lens.cullingMask=1<<Layer;
            lens.nearClipPlane=.05f;lens.farClipPlane=38;
            lens.clearFlags=CameraClearFlags.SolidColor;lens.backgroundColor=Color.clear;
            lens.allowHDR=false;lens.allowMSAA=false;
            lens.depth=-4;lens.targetTexture=Plate;lens.aspect=(float)Plate.width/Plate.height;
            var cameraData=lens.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing=false;cameraData.renderShadows=false;
            cameraData.requiresColorOption=CameraOverrideOption.Off;
            cameraData.requiresDepthOption=CameraOverrideOption.Off;
            paint=new Material(Resources.Load<Shader>("Tide/FrostSurface")){name="检阅 / 钢甲"};
            paint.SetFloat("_Weather",0);paint.EnableKeyword("_TIDE_STUDIO");
            jacket=new Material(Resources.Load<Shader>("Tide/FieldKit")){name="检阅 / 军装"};
            floor=new Mesh{name="检阅席 / 地面"};
            floor.vertices=new V[]{new V(-1,0,-1),new V(-1,0,1),new V(1,0,1),new V(1,0,-1)};
            floor.triangles=new int[]{0,1,2,0,2,3};
            floor.UploadMeshData(true);
            shade=new Material(Resources.Load<Shader>("Tide/InspectionShadow"));
            var mount=new GameObject("落影",typeof(MeshFilter),typeof(MeshRenderer)){hideFlags=HideFlags.HideAndDontSave,layer=Layer};
            mount.transform.SetParent(root.transform,false);
            mount.GetComponent<MeshFilter>().sharedMesh=floor;
            var plane=mount.GetComponent<MeshRenderer>();plane.sharedMaterial=shade;
            plane.receiveShadows=false;plane.shadowCastingMode=ShadowCastingMode.Off;
            contact=mount.transform;
            bones=FleetRenderer.ReadDrill();
            jacket.SetTexture("_Drill",bones);
            jacket.SetFloat("_Dress",2);jacket.EnableKeyword("_TIDE_STUDIO");
        }
        void Add(string asset,V metres,float heading)
        {
            bool plate=Tidemark27.Part(asset);
            var mesh=Resources.Load<Mesh>(FleetAssembly.MeshPath(asset));
            if(!mesh)throw new InvalidOperationException("缺少装备组件 "+asset);
            var go=new GameObject(asset,typeof(MeshFilter),typeof(MeshRenderer)){hideFlags=HideFlags.HideAndDontSave,layer=Layer};
            go.transform.SetParent(root.transform,false);
            go.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.GetComponent<MeshRenderer>();
            renderer.receiveShadows=false;renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            renderer.sharedMaterial=FieldKit3D.Part(asset)?fieldCoat:plate?winter:Infantry?jacket:paint;
            int stage=0;
            if(Building)
                stage=asset.EndsWith("_Base",StringComparison.Ordinal)?0:asset.EndsWith("_Frame",StringComparison.Ordinal)?1:
                    asset.EndsWith("_Wall",StringComparison.Ordinal)?2:3;
            var pos=metres/6;
            go.transform.localPosition=pos;
            go.transform.localRotation=Quaternion.Euler(0,heading,0);
            pieces.Add(new Section{item=go.transform,label=asset,basePosition=pos,bearing=heading,
                height=Mathf.Max(.025f,mesh.bounds.max.y+pos.y),stage=stage});
        }
        void Clear()
        {
            foreach(var p in pieces){p.item.gameObject.SetActive(false);Obj.Destroy(p.item.gameObject);}
            pieces.Clear();
        }
        public void Load(Kind type,int side,Kind crew=Kind.None)
        {
            if(kind==type&&faction==side&&pieces.Count>0&&Crew==crew){dirty=true;return;}
            Clear();contact.gameObject.SetActive(true);
            faction=side;kind=type;Crew=crew;time=0;progress=1;Action=0;Turning=false;
            Color colour=Palette.C(Nations.Family(faction)==0?0x00a8b2u:0xf15f31u);
            paint.SetColor("_Fleet",colour);jacket.SetColor("_Fleet",colour);
            if(fieldCoat)Obj.Destroy(fieldCoat);
            fieldCoat=null;
            if(FieldKit3D.Match(kind))
            {
                fieldCoat=FieldKit3D.Paint(kind,true);
                fieldCoat.SetColor("_Fleet",colour);
            }
            if(Tidemark27.Matches(kind,side))
            {
                if(!winter)winter=Tidemark27.Paint(true);
                winter.SetColor("_Fleet",colour);
            }
            if(Infantry)Add(FleetRenderer.UniformName(kind,Nations.Family(side)),V.zero,0);
            else if(!FleetAssembly.Fill(kind,side,Add,Crew))throw new InvalidOperationException("未收录的装备 "+kind);
            var bounds=pieces[0].item.GetComponent<Renderer>().bounds;
            for(int i=1;i<pieces.Count;i++)bounds.Encapsulate(pieces[i].item.GetComponent<Renderer>().bounds);
            center=bounds.center-origin;
            V e=bounds.extents;
            float width=Mathf.Sqrt(e.x*e.x+e.z*e.z);
            radius=Building?Mathf.Max(1.031f*width/lens.aspect,width*.599f+e.y*.962f):
                Mathf.Max(width*.852f,.526f*width+e.y);
            bool air=Catalog.Get(kind).air;
            if(Infantry){center=new V(0,.142f,.009f);radius=kind==Kind.Sniper?.238f:kind==Kind.Missile?.245f:(kind==Kind.Engineer||kind==Kind.Medic)?.224f:.201f;}
            else if(kind==Kind.Rotor){center=new V(0,.453f,-.053f);radius=1.515f;}
            else if(kind==Kind.Jetpack){center=new V(0,.211f,.021f);radius=.208f;}
            else if(air)
            {
                center.y=.077f;
                center.z+=kind==Kind.Tempest?-.237f:-.092f;
                radius=kind==Kind.Tempest?1.637f:kind==Kind.Wisp?1.058f:kind==Kind.Drone?.652f:1.167f;
            }
            else if(Building)center.y-=.117f*radius;
            else
            {
                center.y-=.069f*radius;
                radius*=kind==Kind.Bastion?.791f:kind==Kind.Rook||kind==Kind.Harvester?.922f:.864f;
            }
            var body=pieces[0].item.GetComponent<MeshFilter>().sharedMesh.bounds.extents;
            contact.localScale=Infantry||kind==Kind.Jetpack?new V(.148f,1,.205f):new V(body.x*1.59f,1,body.z*1.40f);
            contact.localPosition=new V(0,air&&!FleetRenderer.AssaultAircraft(kind)?-.45f:-.0015f,0);
            shade.SetVector("_Spread",new Vector4(air?.035f:Infantry?.151f:.371f,air?.377f:.761f,Building?.85f:Infantry?0:.431f,0));
            Home();
            Step(0);
        }

        public void Home()
        {
            azimuth=Building?-31:Infantry?131:137;
            tilt=Building?31:Infantry?11:Catalog.Get(kind).air?34:23;
            if(kind==Kind.Rotor){azimuth=-137;tilt=24;}
            if(kind==Kind.Jetpack){azimuth=-132;tilt=15;}
            if(kind==Kind.Flak)azimuth=-82;
            if(kind==Kind.Hangar){azimuth=-14;tilt=38;}
            Turning=false;zoom=1;dirty=true;
        }
        public void Drag(Vector2 delta)
        {
            Turning=false;azimuth=Mathf.Repeat(azimuth-delta.x*.496f,360);
            tilt=Mathf.Clamp(tilt+delta.y*.267f,6,69);
            dirty=true;
        }
        public void Toggle(){Turning=!Turning;dirty=true;}
        public void Magnify(){zoom=zoom>1.1f?1:1.38f;dirty=true;}
        public void Next()
        {
            if(Building)progress=progress>=1?.061f:1;
            else if(kind==Kind.Spy&&Action==1)Action=4;
            else if(kind==Kind.Medic&&Action==2)Action=4;
            else Action=(Action+1)%(Infantry?5:2);
            time=0;dirty=true;
        }
        void Pose(Section p)
        {
            var item=p.item;
            if(FieldKit3D.Part(p.label))
            {
                FieldKit3D.PoseKit(kind,item,p.label,p.basePosition,p.bearing,time,Action==1,fieldCoat);
                return;
            }
            if(Tidemark27.Part(p.label))
            {
                Tidemark27.Present(item,winter,p.label,time,Action==1);
                return;
            }
            if(kind==Kind.Weaver&&WeaverRig.Part(p.label))
            {
                WeaverRig.Present(item,p.label,p.basePosition,p.bearing,time,Action==1);
                return;
            }
            if(Building)
            {
                bool available=progress>=1||p.stage<4f*progress+.0001f;
                if(item.gameObject.activeSelf!=available)item.gameObject.SetActive(available);
                if(!available)return;
            }
            float yaw=p.bearing;
            float rise=p.stage==0?Mathf.Lerp(.47f,1,Mathf.SmoothStep(0,1,progress*4)):Mathf.SmoothStep(0,1,progress*4-p.stage);
            float drop=Building?p.height*(1-rise):0;
            V at=p.basePosition-V.up*drop;
            float pitch=0,roll=0;
            if(FleetRenderer.AssaultPreview(kind,p.label,at,yaw,time,Action==1,out var airborneAt,out var airborneRot))
            {
                item.localPosition=airborneAt;item.localRotation=airborneRot;return;
            }
            if(p.label=="Lookout_Array")yaw+=time*49;
            else if(p.label=="Command_Dish")yaw+=31*Mathf.Sin(time*.97f);
            else if(p.label=="Grid_Fan")yaw+=time*77;
            else if(p.label.EndsWith("Forge_Trolley",StringComparison.Ordinal)||p.label=="Repair_Hook")at.x+=.275f*(Mathf.Cos(time)-1);
            else if(kind==Kind.Spire&&p.stage==3&&p.label.Contains("Battery_")&&!p.label.EndsWith("_Gear",StringComparison.Ordinal))
            {
                yaw+=31*Mathf.Sin(time*.783f);
                if(p.label=="Battery_Mount")at=V.up*p.basePosition.y+Quaternion.Euler(0,yaw,0)*V.forward*.1218f-V.up*drop;
            }
            else if(kind==Kind.Flak&&(p.label=="Skyguard_Twin"||p.label.EndsWith("Skyguard_Crown",StringComparison.Ordinal)))
            {
                // Keep the gun pair attached to the crown as the last stage rises.
                yaw+=32*Mathf.Sin(.82f*time);
                pitch=p.label=="Skyguard_Twin"?-24+8*Mathf.Cos(1.66f*time):0;
                at=p.basePosition-V.up*(2.01f*(1-rise));
            }
            else if(kind==Kind.Modular&&p.label!="ArcModular_Body")yaw+=Mathf.Sin(time*.81f)*38;
            else if(Action==1&&!Infantry)
            {
                if(p.label=="ArcCarrier_Gate")
                    pitch=-104*Mathf.SmoothStep(0,1,Mathf.Clamp01((1-Mathf.Cos(time*1.61f))*.78f));
                else if(p.label=="ArcCarrier_Gun")yaw+=Mathf.Sin(time)*62;
                else if(Catalog.Get(kind).air) {roll=24*Mathf.Sin(time*.896f);pitch=-4*Mathf.Sin(time*.986f);}
                else if(kind==Kind.Harvester&&(p.label=="TipperBed"||p.label=="TipperLoad"))
                    pitch=-22*(1-Mathf.Cos(time*1.833f));
                else if(p.label.EndsWith("_Turret",StringComparison.Ordinal)||p.label.EndsWith("_Barrel",StringComparison.Ordinal))
                {
                    yaw+=Mathf.Sin(time)*67;
                    if(p.label.EndsWith("_Barrel",StringComparison.Ordinal))
                    {
                        float phase=Mathf.Repeat(time+.375f,2.3f),recoil=1-Mathf.Clamp01(phase/.23f);
                        at-=Quaternion.Euler(0,yaw,0)*V.forward*(.163f/6*recoil*recoil);
                    }
                }
                else if(p.label=="Armour_Axle"||p.label=="TipperAxle")pitch=time*111;
            }
            item.localPosition=at;
            item.localRotation=Quaternion.Euler(pitch,yaw,roll);
        }
        public void Step(float dt)
        {
            time+=dt;drawIn-=dt;
            if(Turning)azimuth=Mathf.Repeat(azimuth+dt*25,360);
            if(progress<1)
            {
                progress=Mathf.Min(1,progress+dt*.193f);
                if(progress>=1)dirty=true;
            }
            if(!Plate.IsCreated()){Plate.Create();dirty=true;}
            bool animate=Building||Infantry||Action==1||Turning||kind==Kind.Modular||FleetRenderer.AssaultAircraft(kind);
            if(!dirty&&(drawIn>0||!animate))return;
            drawIn=1f/36;
            dirty=false;
            if(Infantry)
            {
                float frame=Action==4?FleetRenderer.LimpFrame(Mathf.Repeat(time*.98f,1)):
                    kind==Kind.Medic&&Action>=2?FleetRenderer.CareFrame(Mathf.Repeat(time*.72f,1)):
                    Action==1?16+Mathf.Repeat(time*1.692f,1)*31:Action==2?48+Mathf.Repeat(time*.69f,1)*11:
                    Action==3?60+Mathf.Repeat(time*2.12f,1)*7:Mathf.Repeat(time*.394f,1)*15;
                jacket.SetVector("_Pose",new Vector4(frame,0,0,Action==4?1+Mathf.Clamp01(time/.64f):0));
            }
            if(Building)contact.gameObject.SetActive(progress>.151f);
            foreach(var p in pieces)Pose(p);
            var orientation=Quaternion.Euler(tilt,azimuth,0);
            lens.orthographicSize=radius/zoom;
            lens.transform.SetPositionAndRotation(origin+center-orientation*V.forward*12,orientation);
            needsRender=true;
        }
        // Navigation or a restore can arrive after the current frame's cameras
        // have finished. Keep the new pose pending until its texture is drawn.
        public void Present()
        {
            if(!needsRender)return;
            var prior=RenderTexture.active;
            try { lens.Render();needsRender=false; }
            finally { RenderTexture.active=prior; }
        }
        public void Dispose()
        {
            lens.enabled=false;lens.targetTexture=null;
            Obj.Destroy(root);Obj.Destroy(floor);Obj.Destroy(shade);Obj.Destroy(jacket);Obj.Destroy(paint);Obj.Destroy(bones);
            if(winter)Obj.Destroy(winter);
            if(fieldCoat)Obj.Destroy(fieldCoat);
            Plate.Release();Obj.Destroy(Plate);
        }
    }
}
