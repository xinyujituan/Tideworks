using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Tide.Client;
using Tide.Sim;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Tide.Editor
{
    // A tiny, immutable source file owns a stable GUID. Unity regenerates its
    // subassets in Library. We never replace a .asset, a .meta, or an old seed.
    [ScriptedImporter(1,"tidecoast")]
    public sealed class CoastPacketImporter : ScriptedImporter
    {
        const string Root="Assets/Tide/Resources/Tide/Islands";
        const string Runtime="Assets/Tide/Runtime/";
        static readonly string[] Sources={
            "Palette.cs","Art/AuxiliaryWing.cs","Art/BasinLandmarks.cs","Art/Breakwater.cs",
            "Art/CargoTerminal.cs","Art/HarborRoute.cs","Art/HarborWorks.cs","Art/HardSurface.cs",
            "Art/Hull.cs","Art/IslandCache.cs","Art/IslandTerrain.cs","Art/LoadingApron.cs"
        };
        static readonly int[] All={0,1,2,3,4,5};
        static string Source(int id)=>Root+"/Basin-"+id+".tidecoast";
        static string Seed(int id)=>"tide-coast 1\nmap "+id.ToString(CultureInfo.InvariantCulture)+"\n";
        static void Require(bool ok,string what)
        {
            if(!ok)throw new InvalidDataException("岸线缓存检查失败 · "+what);
        }
        public static string SourceHash()
        {
            var text=new StringBuilder();
            foreach(string file in Sources)
            {
                string value=File.ReadAllText(Runtime+file,Encoding.UTF8).Replace("\r\n","\n").Replace('\r','\n');
                text.Append(file).Append('\n').Append(value).Append('\n');
            }
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString())))
                    .Replace("-","").ToLowerInvariant();
        }
        static void CheckSource()
        {
            string actual=SourceHash();
            Require(actual==CoastPacket.TerrainSha,"生成代码已变化，请检查后更新 TerrainSha · "+actual);
        }
        public override void OnImportAsset(AssetImportContext ctx)
        {
            int id=Array.FindIndex(All,n=>ctx.assetPath==Source(n));
            Require(id>=0&&File.ReadAllText(ctx.assetPath,Encoding.UTF8)==Seed(id),"输入文件 "+ctx.assetPath);
            foreach(string file in Sources)ctx.DependsOnSourceAsset(Runtime+file);
            ctx.DependsOnSourceAsset(Runtime+"Art/CoastPacket.cs");
            ctx.DependsOnSourceAsset("Packages/com.tide.sim/Runtime/MapData.cs");
            ctx.DependsOnSourceAsset("Packages/com.tide.sim/Runtime/Replay.cs");
            CheckSource();
            var packet=CoastPacket.Build(id,CoastPacket.Recipe);
            ctx.AddObjectToAsset("packet",packet);
            ctx.AddObjectToAsset("surface",packet.coast);
            ctx.AddObjectToAsset("roads",packet.roads);
            for(int i=0;i<packet.blocks.Length;i++)
            {
                Mesh block=packet.blocks[i];
                // Geometry is final. The player uses only bounds, vertex /
                // index counts and draw submissions, never CPU vertices.
                block.UploadMeshData(true);
                ctx.AddObjectToAsset("block-"+i.ToString("D3",CultureInfo.InvariantCulture),block);
            }
            ctx.SetMainObject(packet);
        }

        static int[] Validate(int[] ids,bool writing)
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode&&!EditorApplication.isCompiling&&
                    !BuildPipeline.isBuildingPlayer,"请在空闲编辑模式运行");
            CheckSource();
            if(ids==null||ids.Length==0)ids=All;
            var seen=new HashSet<int>();
            var paths=AssetDatabase.GetAllAssetPaths();
            foreach(int id in ids)
            {
                Require((uint)id<=5&&seen.Add(id),"编号越界或重复 "+id);
                string path=Source(id);
                if(File.Exists(path))Require(File.ReadAllText(path,Encoding.UTF8)==Seed(id),"保留已有文件 "+path);
                else Require(writing&&!File.Exists(path+".meta"),"缺少源文件或存在孤立 .meta "+path);
                string suffix="/Resources/"+CoastPacket.Key(id);
                foreach(var other in paths)
                {
                    if(other==path)continue;
                    int dot=other.LastIndexOf('.');
                    if(dot>0&&other.Substring(0,dot).EndsWith(suffix,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("同名 Resources 路径 "+other);
                }
            }
            return ids;
        }

        // Call with no arguments for all six public coast maps. A map that
        // has no seed simply takes the existing live terrain path.
        public static string Bake(params int[] ids)
        {
            ids=Validate(ids,true);
            if(!AssetDatabase.IsValidFolder(Root))
            {
                const string parent="Assets/Tide/Resources/Tide";
                Require(AssetDatabase.IsValidFolder(parent)&&!Directory.Exists(Root)&&
                        !File.Exists(Root+".meta"),"资源目录未就绪");
                Require(AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(parent,"Islands"))==Root,"目录创建");
            }
            foreach(int id in ids)
            {
                string path=Source(id);
                if(!File.Exists(path))
                {
                    byte[] bytes=Encoding.UTF8.GetBytes(Seed(id));
                    using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        stream.Write(bytes,0,bytes.Length);
                }
                // ForceUpdate handles bundle version changes that would not
                // otherwise alter a seed or one of its asset dependencies.
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
            }
            return Verify(ids);
        }

        public static string Verify(params int[] ids)
        {
            ids=Validate(ids,false);
            var result=new StringBuilder(CoastPacket.Recipe);
            var legacyFactory=typeof(MapData).GetMethod("Create",BindingFlags.NonPublic|BindingFlags.Static,
                null,new[]{typeof(int),typeof(bool)},null);
            Require(legacyFactory!=null,"旧版地图工厂");
            foreach(int id in ids)
            {
                string path=Source(id);
                var current=MapData.Create(id);
                var packet=AssetDatabase.LoadAssetAtPath<CoastPacket>(path);
                Require(packet&&packet.Matches(current)&&Resources.Load<CoastPacket>(CoastPacket.Key(id))==packet,
                    "导入资源与运行时入口 "+id);
                var children=new HashSet<UnityEngine.Object>(AssetDatabase.LoadAllAssetsAtPath(path));
                Require(children.Remove(packet)&&children.Remove(packet.coast)&&children.Remove(packet.roads),
                    "纹理归属 "+id);
                foreach(var mesh in packet.blocks)Require(children.Remove(mesh),"区块独立且同源 "+id);
                Require(children.Count==0,"包含非地形子资源 "+id);
                // Sim <= 1.2.0 uses the pre-ridge coastline on Salt Harbor.
                // Check the exact MapData used by the old replay code.
                var legacy=(MapData)legacyFactory.Invoke(null,new object[]{id,true});
                bool same=CoastPacket.Signature(legacy)==CoastPacket.Signature(current);
                Require(packet.Matches(legacy)==same&&(id!=0||!same),"旧回放岸线 "+id);
                var probe=UnityEngine.Object.Instantiate(packet);
                try
                {
                    probe.format--;Require(!probe.Matches(current),"错误格式 "+id);probe.format=packet.format;
                    probe.recipe+="/stale";Require(!probe.Matches(current),"错误版本 "+id);probe.recipe=packet.recipe;
                    probe.topology="";Require(!probe.Matches(current),"错误地形 "+id);probe.topology=packet.topology;
                    probe.id=(id+1)%6;Require(!probe.Matches(current),"错误地图 "+id);probe.id=id;
                    probe.vertices++;Require(!probe.Matches(current),"错误顶点数 "+id);
                }
                finally { UnityEngine.Object.DestroyImmediate(probe); }
                result.Append("\n").Append(id).Append(" · ").Append(current.name)
                    .Append(" · topology=").Append(packet.topology).Append(" · blocks=").Append(packet.blocks.Length)
                    .Append(" · vertices=").Append(packet.vertices).Append(" · legacy=").Append(same?"shared":"live");
            }
            return result.ToString();
        }
    }
}
