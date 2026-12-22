using System;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tide.Editor
{
    [ScriptedImporter(1,"frostmesh")]
    public sealed class FrostMeshImporter:ScriptedImporter
    {
        // FRS2 appends four bytes of joint attributes to each FRS1 vertex.
        // Validate its dimensions and indices during import, never at runtime.
        public override void OnImportAsset(AssetImportContext ctx)
        {
            string path=ctx.assetPath;
            var raw=File.ReadAllBytes(path);
            uint tag=raw.Length<12?0:BitConverter.ToUInt32(raw,0);
            bool articulated=tag==0x32535246;
            if(!BitConverter.IsLittleEndian||(!articulated&&tag!=0x31535246))
                throw new InvalidDataException("FRS header");
            int span=articulated?32:28;
            int n=BitConverter.ToInt32(raw,4),count=BitConverter.ToInt32(raw,8);
            int stride=n>65535?4:2;
            if(n<3||count<3||count%3!=0||12+(long)span*n+(long)stride*count!=raw.Length)
                throw new InvalidDataException("FRS1 buffer length");
            var bounds=new Bounds();
            for(int i=0;i<n;i++)
            {
                int b=12+i*span;
                if(articulated&&(raw[b+28]>=32||raw[b+29]>=32||raw[b+31]!=0))
                    throw new InvalidDataException("FRS2 joint "+i);
                Vector3 v=Position(raw,b);float sq=Position(raw,b+12).sqrMagnitude;
                if(!(v.sqrMagnitude<4096&&sq>.97f&&sq<1.03f))
                    throw new InvalidDataException("FRS1 non-finite vertex or normal "+i);
                if(i==0)bounds=new Bounds(v,Vector3.zero);else bounds.Encapsulate(v);
            }
            int indices=12+span*n;
            if(articulated)bounds.Expand(new Vector3(.195f,.12f,.36f));
            for(int i=indices;i<raw.Length;i+=stride)
            {
                int ix=stride==2?BitConverter.ToUInt16(raw,i):BitConverter.ToInt32(raw,i);
                if((uint)ix>=(uint)n)throw new InvalidDataException("FRS1 index");
            }
            var mesh=new Mesh{name=Path.GetFileNameWithoutExtension(path)};
            var format=new VertexAttributeDescriptor[]{
                new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
                new VertexAttributeDescriptor(VertexAttribute.Normal,VertexAttributeFormat.Float32,3),
                new VertexAttributeDescriptor(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4)};
            if(articulated)
            {
                Array.Resize(ref format,4);
                format[3]=new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.UNorm8,4);
            }
            mesh.SetVertexBufferParams(n,format);
            mesh.SetVertexBufferData(raw,12,0,n*span);
            mesh.SetIndexBufferParams(count,stride==2?IndexFormat.UInt16:IndexFormat.UInt32);
            mesh.SetIndexBufferData(raw,indices,0,count*stride);
            mesh.subMeshCount=1;
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,count){bounds=bounds,vertexCount=n},MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds=bounds;
            mesh.UploadMeshData(true);
            ctx.AddObjectToAsset("mesh",mesh);
            ctx.SetMainObject(mesh);
        }
        static Vector3 Position(byte[] raw,int b)=>new Vector3(BitConverter.ToSingle(raw,b),BitConverter.ToSingle(raw,b+4),BitConverter.ToSingle(raw,b+8));
    }
}
