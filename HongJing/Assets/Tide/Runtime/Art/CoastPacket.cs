using System;
using Tide.Sim;
using UnityEngine;

namespace Tide.Client
{
    // Public topography only. Fog, dynamic buildings, owned units, event
    // history, seats and per-game materials never enter a serialized packet.
    [PreferBinarySerialization]
    public sealed class CoastPacket:ScriptableObject
    {
        public const int Format=2;
        // SHA-256 of the geometry sources, normalized to UTF-8 and LF.
        // The Editor importer verifies this against the authored scripts.
        public const string TerrainSha="a195c0adc998071cf1a28d3b0cbc8e2be8c6dd29715eda8a82519057863b1de4";
        public static string Recipe=>"coast/"+Format.ToString(System.Globalization.CultureInfo.InvariantCulture)
            +"/"+World.RulesVersion+"/"+Application.version+"/"+Application.unityVersion+"/"+TerrainSha;
        public int format,id,vertices;
        public string topology,recipe;
        public Texture2D roads,coast;
        public Mesh[] blocks;
        public Matrix4x4[] lights;

        public static string Key(int number)=>"Tide/Islands/Basin-"+number;
        public static string Signature(MapData map)
        {
            // Stable across Mono and IL2CPP. Detect a changed terrain, spawn or
            // map before mounting an otherwise well-formed cached mesh.
            ulong hash=14695981039346656037UL;
            void Add(int n)
            {
                unchecked
                {
                    for(int i=0;i<4;i++)hash=(hash^(byte)(n>>(8*i)))*1099511628211UL;
                }
            }
            Add(Format);Add(map.id);Add(map.width);Add(map.height);Add(map.capacity);Add(map.tidal?1:0);
            foreach(int x in map.spawnX)Add(x);
            foreach(int z in map.spawnZ)Add(z);
            foreach(var cell in map.cells)Add((int)cell);
            return hash.ToString("x16",System.Globalization.CultureInfo.InvariantCulture);
        }

        public bool Matches(MapData map)
        {
            if(map==null||(uint)id>5||format!=Format||id!=map.id||recipe!=Recipe||topology!=Signature(map)||
                !roads||!coast||coast.width!=map.width||coast.height!=map.height||
                roads.width!=map.width*4||roads.height!=map.height*4||
                blocks==null||blocks.Length==0||blocks.Length>((map.width+17)/18)*((map.height+17)/18)||
                lights==null||lights.Length>map.capacity*8)return false;
            long count=0;
            foreach(var m in blocks)
            {
                if(!m||m.vertexCount<=0||m.subMeshCount!=1||m.GetIndexCount(0)==0||
                    m.GetIndexCount(0)%3!=0||m.GetTopology(0)!=MeshTopology.Triangles)return false;
                count+=m.vertexCount;
            }
            foreach(var light in lights)
            {
                for(int k=0;k<16;k++)if(float.IsNaN(light[k])||float.IsInfinity(light[k]))return false;
                Vector3 pos=light.GetColumn(3);
                if(!map.Inside(Mathf.RoundToInt(pos.x),Mathf.RoundToInt(pos.z)))return false;
            }
            return count==vertices;
        }

#if UNITY_EDITOR
        public static CoastPacket Build(int number,string recipe)
        {
            if(Application.isPlaying)throw new InvalidOperationException("请先退出运行模式再生成静态地图");
            if((uint)number>5||recipe!=Recipe)throw new ArgumentException("岛屿编号或岸线版本不匹配");
            return Island.BuildCoast(MapData.Create(number),recipe);
        }
#endif
    }
}
