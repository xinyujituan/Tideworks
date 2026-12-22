using System;
using UnityEngine;
using UnityEngine.Rendering;
using Tide.Sim;
using static Tide.Client.Palette;
using Object=UnityEngine.Object;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    internal sealed partial class Island:IDisposable
    {
        readonly MapData map;
        Material sand;
        Texture2D coast,known,route;
        byte[] visibility;
        Mesh floor;
        Mesh pierLight;
        readonly System.Collections.Generic.List<Matrix4x4> lanterns=new System.Collections.Generic.List<Matrix4x4>(64);
        readonly Matrix4x4[] lit=new Matrix4x4[96];
        int litCount;
        readonly System.Collections.Generic.List<Mesh> relief=new System.Collections.Generic.List<Mesh>();
        readonly Plane[] frustum=new Plane[6];
        readonly Camera output;
        RenderParams landParams,reliefParams;
        Material clearedRelief;
        Texture2D parcelMask;
        Color32[] parcels;
        int[] lastDamage=Array.Empty<int>();
        int fogTick=-100,fogSeat=int.MinValue;
        bool distantLights;
        public void InvalidateFog()
        {
            fogTick=-100;
            winter?.ResetSightlines();
        }
        public int DrawCalls {get;private set;}
        System.Collections.Generic.IEnumerator<int> setup;
        readonly ExchangeTrace.Load preparation;
        internal int ReadyPercent {get;private set;}
        internal int Number=>map.id;
        internal bool Ready=>ReadyPercent==100;
        // Borrow the existing single hot packet before the enter handshake.
        // No scene instance or player-specific state exists at this point.
        internal static void PrefetchCoast(int index)
        {
            if(!PreferPacket||(uint)index>5)return;
            CoastLease.Take(index,false).Release();
        }
        public Island(MapData map,Camera camera,Material ceramic,ExchangeTrace.Load loading=null,bool staged=false)
        {
            this.map=map;output=camera;
            preparation=staged?loading:null;
            setup=Generate(ceramic,loading).GetEnumerator();
            if(!staged)
            {
                Complete();
                Activate();
            }
        }

        // Work stays on the Unity thread. Yield between rows and mesh uploads,
        // never from inside a geometry primitive or from a draw submission.
        internal void Slice(double budgetMs)
        {
            if(setup==null)return;
            long begin=System.Diagnostics.Stopwatch.GetTimestamp();
            preparation?.BeginSlice(begin);
            long ticks=(long)(budgetMs*.001*System.Diagnostics.Stopwatch.Frequency);
            do
            {
                if(!setup.MoveNext())
                {
                    setup.Dispose();setup=null;
                    ReadyPercent=100;
                    break;
                }
                ReadyPercent=Math.Max(ReadyPercent,setup.Current);
            }while(!waitingForIO&&System.Diagnostics.Stopwatch.GetTimestamp()-begin<ticks);
            preparation?.Slice(begin,ReadyPercent);
        }
        internal void Complete()
        {
            if(setup==null)return;
            long begin=System.Diagnostics.Stopwatch.GetTimestamp();
            preparation?.BeginSlice(begin);
            drain=true;
            while(setup.MoveNext()){}
            setup.Dispose();setup=null;
            ReadyPercent=100;
            preparation?.Slice(begin,ReadyPercent);
        }
        internal void Activate()
        {
            if(!Ready)throw new InvalidOperationException("场景尚未准备完成");
            int w=map.width,h=map.height;
            Shader.SetGlobalTexture("_Known",known);
            Shader.SetGlobalTexture("_WetCoast",coast);
            Shader.SetGlobalFloat("_Harbour",map.id==Frontier.Id?0:map.id);
            winter?.Activate();
            Shader.SetGlobalVector("_Chart",new Vector4(1f/w,1f/h,w,h));
        }
        System.Collections.Generic.IEnumerable<int> Generate(Material ceramic,ExchangeTrace.Load loading)
        {
            var camera=output;
            pierLight=HarborWorks.ArcLamp();
            SetupAprons();
            int w=map.width,h=map.height;
            bool ice=map.id==SnowTown.Id,land=map.id==Frontier.Id;
            sand=new Material(Resources.Load<Shader>(ice?"Tide/SnowRoad":land?"Tide/FrontierRoad":"Tide/Shelf"));
            known=new Texture2D(w,h,TextureFormat.R8,false,true){name="已知海域",wrapMode=TextureWrapMode.Clamp};
            visibility=new byte[w*h];
            loading?.Mark("aprons");
            yield return 3;
            if(land)
            {
                foreach(int p in FrontierGround())yield return p;
                loading?.Mark("frontier");
            }
            else if(ice)
            {
                foreach(int p in SnowHarbor())yield return p;
                loading?.Mark("winter");
            }
            else
            {
                foreach(int p in OpenCoast(loading))yield return p;
                BuildLandmarks();
            }
            // Live terrain, packet terrain and the headless server agree on every
            // immutable post. Preserve legacy layouts only in legacy replays.
            if(map.SolidStreets)
            {
                lanterns.Clear();
                foreach(var site in map.StreetSites)
                {
                    if(site.tree)continue;
                    lanterns.Add(Matrix4x4.TRS(new V(site.x,0,site.z),
                        Quaternion.Euler(0,site.yaw,0),V.one*(land?.839f:1f)));
                }
            }
            loading?.Mark("landmarks");
            yield return 97;
            known.SetPixelData(visibility,0);known.Apply(false);
            sand.SetTexture("_Coast",coast);
            sand.SetTexture("_Road",route);
            sand.SetFloat("_Basin",map.id);
            sand.SetTexture("_Concrete",Resources.Load<Texture2D>("Tide/Quayside"));
            sand.SetTexture("_Grain",Resources.Load<Texture2D>("Tide/GravelTangent"));
            sand.SetTexture("_Cast",Resources.Load<Texture2D>("Tide/QuaysideTangent"));
            sand.SetTexture("_Rock",Resources.Load<Texture2D>("Tide/Gravel"));
            if(ice||land)
            {
                foreach(string theme in new[]{"Drift","Thatch","Wheel","Slush","Tar"})
                foreach(string layer in new[]{"Base","Slope"})
                {
                    string texture=theme+layer;
                    var sheet=Resources.Load<Texture2D>("Tide/Roadwork/"+texture);
                    if(!sheet)throw new InvalidOperationException("缺少冬季路面 "+texture);
                    sand.SetTexture("_"+texture,sheet);
                }
            }
            loading?.Mark("textures");
            floor=new Mesh {name="退潮浅滩"};
            floor.vertices=new[]{new V(-180,0,-180),new V(-180,0,h+180),new V(w+180,0,h+180),new V(w+180,0,-180)};
            floor.triangles=new[]{0,1,2,0,2,3};
            floor.normals=new[]{V.up,V.up,V.up,V.up};
            floor.RecalculateBounds();
            landParams=new RenderParams(sand){camera=camera,receiveShadows=true,shadowCastingMode=ShadowCastingMode.Off};
            reliefParams=new RenderParams(ceramic){camera=camera,shadowCastingMode=ShadowCastingMode.On};
        }

        static Color IronPaint()=>C(0x415764);
        // The coast cache is shared and may not be CPU-readable. Keep the
        // destruction mask private to this battle. The same UV0 and cutout
        // drive the forward, depth and shadow passes, even at low quality.
        void UpdateParcels(Snapshot view,Aerosols air,bool continuous)
        {
            var damage=view.terrainDamage;
            if(damage==null)damage=Array.Empty<int>();
            // Intermediate hits change the health bar, but don't require
            // a full texture upload. Also handles rewinds and seat changes.
            int cleared=0;
            bool changed=false;
            foreach(int entry in damage)
            {
                if((entry&255)!=255)continue;
                if(cleared>=lastDamage.Length||entry!=lastDamage[cleared])changed=true;
                cleared++;
            }
            if(!changed&&cleared==lastDamage.Length)return;
            int w=map.width;
            if(parcels==null)
            {
                parcels=new Color32[w*map.height];
                parcelMask=new Texture2D(w,map.height,TextureFormat.RGBA32,false,true) {
                    name="清障记录",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Point
                };
                clearedRelief=new Material(reliefParams.material){name="地貌 · 清障"};
                clearedRelief.SetTexture("_BaseMap",parcelMask);
                clearedRelief.SetTextureScale("_BaseMap",new Vector2(1f/w,1f/map.height));
                clearedRelief.EnableKeyword("_ALPHATEST_ON");
                reliefParams.material=clearedRelief;
            }
            var ground=new Color32(255,255,255,0);
            Array.Fill(parcels,new Color32(255,255,255,255));
            int burst=0;
            foreach(int entry in damage)
            {
                if((entry&255)!=255)continue;
                int k=entry>>8;
                parcels[k]=ground;
                if(continuous&&burst<2&&visibility[k]==255&&view.fog[k]==2&&Array.BinarySearch(lastDamage,entry)<0)
                {
                    air.Hit(new V(k%w,.05f,k/w),true,false);
                    burst++;
                }
            }
            // A parcel is one model even if only part of its footprint
            // currently lies inside the team's line of sight.
            if(map.id==SnowTown.Id)
            {
                for(int i=0;i<SnowTown.Count;i++)
                {
                    var lot=SnowTown.At(i);
                    int key=lot.z*w+lot.x;
                    for(int z=0;z<lot.d;z++)
                    for(int x=0;x<lot.w;x++)
                        if(parcels[key+z*w+x].a==0)parcels[key]=ground;
                }
            }
            parcelMask.SetPixels32(parcels);
            parcelMask.Apply(false,false);
            if(lastDamage.Length!=cleared)lastDamage=new int[cleared];
            int n=0;
            foreach(int entry in damage)if((entry&255)==255)lastDamage[n++]=entry;
        }

        // Only the summit weather stations are anchored to destructible
        // terrain. Their separate meshes must not float above a cleared pass.
        bool LostFooting(Bounds box)
        {
            int w=map.width;
            int left=Mathf.Max(0,Mathf.RoundToInt(box.min.x)),right=Mathf.Min(w-1,Mathf.RoundToInt(box.max.x));
            int top=Mathf.Max(0,Mathf.RoundToInt(box.min.z)),bottom=Mathf.Min(map.height-1,Mathf.RoundToInt(box.max.z));
            for(int z=top;z<=bottom;z++)for(int x=left;x<=right;x++)
                if(parcels[z*w+x].a==0)return true;
            return false;
        }

        public void Draw(Snapshot frame,bool grid,Aerosols air,bool far)
        {
            bool refresh=frame.seat!=fogSeat||frame.tick<fogTick||frame.tick-fogTick>=2;
            if(refresh)
            {
                UpdateParcels(frame,air,frame.seat==fogSeat&&frame.tick>fogTick&&frame.tick-fogTick<=10);
                fogTick=frame.tick;
                fogSeat=frame.seat;
                for(int i=0;i<visibility.Length;i++)
                    visibility[i]=frame.fog[i]==2?(byte)255:frame.fog[i]==1?(byte)102:(byte)0;
                known.SetPixelData(visibility,0);
                known.Apply(false);
                if(winter!=null)UpdateYards(frame);
            }
            // Roadside geometry follows each visible pose, independently of
            // the two-tick fog texture upload. No all-units scan per Frontier lamp.
            bool frontier=map.id==Frontier.Id;
            bool moved=frontier&&winter.OpenSightlines(frame);
            if(refresh||moved||distantLights!=far)
            {
                distantLights=far;
                litCount=0;
                if(!far||map.SolidStreets)for(int i=0;i<lanterns.Count;i++)
                {
                    // No unit-based culling for solid streets, including the low quality tier.
                    var m=lanterns[i];
                    V p=m.GetColumn(3);
                    int k=Mathf.RoundToInt(p.x)+map.width*Mathf.RoundToInt(p.z);
                    if(visibility[k]<50||parcels!=null&&parcels[k].a==0)continue;
                    if(map.SolidStreets){if(litCount<lit.Length)lit[litCount++]=m;continue;}
                    if(frontier)
                    {
                        if(litCount<lit.Length&&winter.PostVisible(i)&&(p-output.transform.position).sqrMagnitude<=16384)
                            lit[litCount++]=m;
                        continue;
                    }
                    bool free=true;
                    foreach(var e in frame.Renderable())
                    {
                        float x=e.x-p.x,z=e.z-p.z;
                        float dx=Mathf.Abs(x),dz=Mathf.Abs(z);
                        if(dx>4.55f||dz>4.55f)continue;
                        var d=Catalog.Get(e.kind);
                        float radius=d.building?.5f*d.size+.335f:e.kind==Kind.Ore?1.62f:
                            CombinedArms.Infantry(e.kind)?.861f:1.322f;
                        if(!d.air&&dx<radius&&dz<radius){free=false;break;}
                        // Sensor footprint and projected pole are different.
                        // Also retract if the raised lamp would cover a unit in the fixed camera.
                        if(!d.building&&!d.air&&e.kind!=Kind.Ore)
                        {
                            float along=-.544639f*x+.838671f*z,across=.838671f*x+.544639f*z;
                            if(along> -1.13f&&along<3.61f&&Mathf.Abs(across)<1.22f){free=false;break;}
                        }
                    }
                    if(free&&litCount<lit.Length)lit[litCount++]=m;
                }
            }
            sand.SetFloat("_Open",frame.tideOpen?1:0);
            float closing=frame.tideOpen&&frame.tideTicks<=World.Hz*10
                ?1-frame.tideTicks/(World.Hz*11f):0;
            sand.SetFloat("_Closing",closing);
            sand.SetFloat("_Grid",grid?1:0);
            Graphics.RenderMesh(landParams,floor,0,Matrix4x4.identity);
            DrawCalls=1;
            GeometryUtility.CalculateFrustumPlanes(output,frustum);
            foreach(var m in relief)
            {
                var box=m.bounds;
                if(map.id==4&&parcels!=null&&structures.Contains(m)&&LostFooting(box))continue;
                box.Expand(5f);
                if(GeometryUtility.TestPlanesAABB(frustum,box))
                {
                    Graphics.RenderMesh(reliefParams,m,0,Matrix4x4.identity);
                    DrawCalls++;
                }
            }
            if(winter!=null)
            {
                DrawCalls+=winter.Draw(frustum,far,parcels);
                if(map.id!=Frontier.Id){winter.Weather(frame,air,far);return;}
            }
            else
            {
                DrawAprons(frame,air,grid,far);
                DrawCurrent();
            }
            if((map.SolidStreets||!grid&&!far)&&litCount>0)
            {
                DrawCalls+=SystemInfo.supportsInstancing?1:litCount;
                if(SystemInfo.supportsInstancing)Graphics.RenderMeshInstanced(reliefParams,pierLight,0,lit,litCount);
                else for(int i=0;i<litCount;i++)Graphics.RenderMesh(reliefParams,pierLight,0,lit[i]);
                if(!far)for(int i=0;i<litCount;i++)air.Street(lit[i].MultiplyPoint3x4(new V(0,1.901f,.194f)));
            }
        }
        public void Dispose()
        {
            setup?.Dispose();setup=null;
            winter?.Dispose();winter=null;
            if(rotor!=null)Object.Destroy(rotor);
            Object.Destroy(dockGate);Object.Destroy(pierLight);Object.Destroy(floor);
            Object.Destroy(sand);Object.Destroy(known);
            Object.Destroy(clearedRelief);Object.Destroy(parcelMask);
            // Terrain from the packet can be rented by another island in the
            // same frame. Only this match's additional structures are owned.
            for(int i=sharedBlocks;i<relief.Count;i++)Object.Destroy(relief[i]);
            if(sharedBlocks==0){Object.Destroy(route);Object.Destroy(coast);}
            relief.Clear();route=null;coast=null;
            ReleaseCoast();
        }
    }
}
