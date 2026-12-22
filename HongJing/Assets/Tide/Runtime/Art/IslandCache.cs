using System;
using System.Collections.Generic;
using UnityEngine;
using Tide.Sim;

namespace Tide.Client
{
    internal sealed partial class Island
    {
        bool waitingForIO,drain;
        int sharedBlocks;
        CoastLease lease;

        // The editor deliberately generates geometry from source so an artist
        // can see changes before re-baking. The Windows QA switch compares the
        // fallback with the same build, scene and display settings.
        static readonly bool PreferPacket=
#if TIDE_PUBLIC && UNITY_STANDALONE_WIN && !UNITY_EDITOR
            true;
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
            Array.IndexOf(Environment.GetCommandLineArgs(),"-tideLiveTerrain")<0;
#else
            false;
#endif
        IEnumerable<int> OpenCoast(ExchangeTrace.Load loading)
        {
            if(PreferPacket)
            {
                lease=CoastLease.Take(map.id,drain);
                while(!drain&&!lease.Ready)
                {
                    // No progress spinning on the main thread. The async request
                    // needs Unity's next update to import and finalize the asset.
                    waitingForIO=true;
                    yield return 4+(int)(lease.Progress*84);
                    waitingForIO=false;
                }
                var archive=lease.Get();
                if(archive&&archive.Matches(map))
                {
                    route=archive.roads;coast=archive.coast;
                    relief.AddRange(archive.blocks);
                    sharedBlocks=archive.blocks.Length;
                    lanterns.AddRange(archive.lights);
                    loading?.Mark("static-coast");
                    yield return 96;
                    yield break;
                }
                ReleaseCoast();
                loading?.Mark("coast-miss");
            }
            foreach(int p in Sculpt(loading,false))yield return p;
        }
        void ReleaseCoast()
        {
            lease?.Release();lease=null;
        }

        // Keep one hot island for rematches. Requests may outlive a cancelled
        // lobby. Share them by map, then release inactive blocks on completion
        // when a different map was chosen in the meantime.
        // Player-only cache. PreferPacket is always false in the editor.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        sealed class CoastLease
        {
            static readonly Dictionary<int,CoastLease> entries=new Dictionary<int,CoastLease>();
            static CoastLease hot;
            CoastPacket packet;
            ResourceRequest request;
            int holders;
            readonly int index;
            CoastLease(int index){this.index=index;}
            internal static CoastLease Take(int index,bool sync)
            {
                if(!entries.TryGetValue(index,out var item))
                {
                    entries.Add(index,item=new CoastLease(index));
                    string path=CoastPacket.Key(index);
                    if(sync)item.packet=Resources.Load<CoastPacket>(path);
                    else
                    {
                        item.request=Resources.LoadAsync<CoastPacket>(path);
                        // Register only after the lease has an owner below.
                    }
                }
                item.holders++;
                var previous=hot;hot=item;
                if(previous!=item)previous?.Collect();
                if(item.request!=null)
                {
                    item.request.completed-=item.Loaded;
                    item.request.completed+=item.Loaded;
                }
                return item;
            }
            void Loaded(AsyncOperation op)
            {
                if(op!=request)return;
                request.completed-=Loaded;
                packet=request.asset as CoastPacket;
                request=null;
                Collect();
            }
            internal bool Ready=>request==null||request.isDone;
            internal float Progress=>request?.progress??1;
            internal CoastPacket Get()
            {
                if(request!=null)
                {
                    if(!request.isDone)
                    {
                        // Finishing a partial async request from a synchronous
                        // entry point must never busy-wait for another frame.
                        packet=Resources.Load<CoastPacket>(CoastPacket.Key(index));
                        if(request!=null&&request.isDone)Loaded(request);
                    }
                    else Loaded(request);
                }
                return packet;
            }
            internal void Release()
            {
                holders--;
                Collect();
            }
            void Collect()
            {
                if(holders>0||hot==this||request!=null)return;
                entries.Remove(index);
                if(!packet)return;
                if(packet.blocks!=null)foreach(var mesh in packet.blocks)
                    if(mesh)Resources.UnloadAsset(mesh);
                if(packet.roads)Resources.UnloadAsset(packet.roads);
                if(packet.coast)Resources.UnloadAsset(packet.coast);
                Resources.UnloadAsset(packet);
                packet=null;
            }
        }
#if UNITY_EDITOR
        internal static CoastPacket BuildCoast(MapData source,string recipe)
        {
            var island=new Island(source,null,null,null,true);
            try
            {
                island.SetupAprons(false);
                foreach(int percent in island.Sculpt(null,true)){}
                var result=ScriptableObject.CreateInstance<CoastPacket>();
                result.name="Basin-"+source.id;
                result.id=source.id;result.format=CoastPacket.Format;
                result.recipe=recipe;result.topology=CoastPacket.Signature(source);
                result.roads=island.route;result.coast=island.coast;
                result.blocks=island.relief.ToArray();result.lights=island.lanterns.ToArray();
                int serial=0;
                foreach(var block in result.blocks)
                {
                    block.name="岸线 "+source.id+" / "+(++serial).ToString("D3");
                    result.vertices+=block.vertexCount;
                }
                if(!result.Matches(source))throw new InvalidOperationException("静态地图生成失败 "+source.id);
                return result;
            }
            catch
            {
                foreach(var block in island.relief)UnityEngine.Object.DestroyImmediate(block);
                if(island.route)UnityEngine.Object.DestroyImmediate(island.route);
                if(island.coast)UnityEngine.Object.DestroyImmediate(island.coast);
                throw;
            }
            finally
            {
                island.setup?.Dispose();
                island.setup=null;
            }
        }
#endif
    }
}
