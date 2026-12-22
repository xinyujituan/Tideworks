using System;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tide.Editor
{
    // FRS3 retains the common 28-byte position, normal, colour prefix.
    // UV0 is the original atlas. UV1 encodes wheel pivots or belt key deltas.
    [ScriptedImporter(2,"tmarmour")]
    public sealed class TidemarkImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            byte[] raw=File.ReadAllBytes(ctx.assetPath);
            if(!BitConverter.IsLittleEndian||raw.Length<12||BitConverter.ToUInt32(raw,0)!=0x33535246)
                throw new InvalidDataException("FRS3 header");
            const int span=52;
            int n=BitConverter.ToInt32(raw,4),count=BitConverter.ToInt32(raw,8);
            int stride=n>65535?4:2;
            if(n<3||count<3||count%3!=0||12+(long)n*span+(long)count*stride!=raw.Length)
                throw new InvalidDataException("FRS3 buffer length");
            var bounds=new Bounds();
            bool moving=false;
            for(int i=0,b=12;i<n;i++,b+=span)
            {
                var p=At(raw,b);
                float sq=At(raw,b+12).sqrMagnitude;
                if(!(p.sqrMagnitude<4096&&sq>.97f&&sq<1.03f&&raw[b+27]<=8))
                    throw new InvalidDataException("FRS3 vertex "+i);
                for(int k=28;k<span;k+=4)
                    if(!(Math.Abs(BitConverter.ToSingle(raw,b+k))<64))
                        throw new InvalidDataException("FRS3 UV "+i);
                if(i==0)bounds=new Bounds(p,Vector3.zero);
                else bounds.Encapsulate(p);
                moving|=raw[b+27] is 3 or 4 or 5;
            }
            int start=12+span*n;
            for(int b=start;b<raw.Length;b+=stride)
            {
                int ix=stride==2?BitConverter.ToUInt16(raw,b):BitConverter.ToInt32(raw,b);
                if((uint)ix>=(uint)n)throw new InvalidDataException("FRS3 index");
            }
            if(moving)bounds.Expand(new Vector3(0,.062f,.062f));
            var mesh=new Mesh{name=Path.GetFileNameWithoutExtension(ctx.assetPath)};
            mesh.SetVertexBufferParams(n,
                new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
                new VertexAttributeDescriptor(VertexAttribute.Normal,VertexAttributeFormat.Float32,3),
                new VertexAttributeDescriptor(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1,VertexAttributeFormat.Float32,4));
            mesh.SetVertexBufferData(raw,12,0,n*span);
            mesh.SetIndexBufferParams(count,stride==2?IndexFormat.UInt16:IndexFormat.UInt32);
            mesh.SetIndexBufferData(raw,start,0,count*stride);
            mesh.subMeshCount=1;
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,count){bounds=bounds,vertexCount=n},MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds=bounds;
            mesh.UploadMeshData(true);
            ctx.AddObjectToAsset("mesh",mesh);
            ctx.SetMainObject(mesh);
        }
        static Vector3 At(byte[] b,int i)=>new Vector3(BitConverter.ToSingle(b,i),BitConverter.ToSingle(b,i+4),BitConverter.ToSingle(b,i+8));
    }
}
