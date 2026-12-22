using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Tide.Sim;

namespace Tide.Wire;

// The archive is still ordinary gzip of the exact ReplayData JSON consumed by Unity.
// Large late-game journals should not allocate a second full uncompressed byte[] on
// either the simulation node or the settlement route. Count both representations
// explicitly. A new node remains able to submit to a lobby with the same protocol.
public static class ReplayArchive
{
    public const int RawLimit = 192 * 1024 * 1024;
    public const int PackedLimit = 48 * 1024 * 1024;
    public const int RequestLimit = PackedLimit / 3 * 4 + 8192;

    public static byte[] Pack(ReplayData replay)
    {
        using var packed=new MemoryStream();
        using var output=new CountingStream(packed,PackedLimit);
        using (var gzip=new GZipStream(output,CompressionLevel.Fastest,true))
        using (var json=new CountingStream(gzip,RawLimit))
            JsonSerializer.Serialize(json,replay,Wire.Json);
        return packed.ToArray();
    }

    private static T Read<T>(byte[] packed,Func<Stream,T> read,int limit=RawLimit)
    {
        if (packed.Length is 0 or >PackedLimit) throw new InvalidDataException("回放压缩长度超限");
        using var source=new MemoryStream(packed,false);
        using var gzip=new GZipStream(source,CompressionMode.Decompress);
        using var bounded=new CountingStream(gzip,limit);
        return read(bounded);
    }

    public static ReplayData Decode(byte[] packed) =>
        Read(packed,input=>JsonSerializer.Deserialize<ReplayData>(input,Wire.Json)
            ?? throw new InvalidDataException("回放缺失"));

    public static string Text(byte[] packed) => Read(packed,input=>
    {
        using var text=new StreamReader(input,Encoding.UTF8,false,16384,true);
        return text.ReadToEnd();
    });

    public static byte[] Bytes(byte[] packed,int limit=RawLimit) => Read(packed,input=>
    {
        using var output=new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    },Math.Min(limit,RawLimit));

    // The caller owns the resource. The wrapper never changes position or seeks.
    private sealed class CountingStream(Stream stream,int limit) : Stream
    {
        private long _remaining=limit;
        private void Use(int count)
        {
            _remaining-=count;
            if (_remaining<0) throw new InvalidDataException("回放长度超限");
        }
        public override int Read(Span<byte> buffer)
        {
            int count=stream.Read(buffer);
            Use(count);
            return count;
        }
        public override int Read(byte[] buffer,int offset,int count)=>Read(buffer.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Use(buffer.Length);
            stream.Write(buffer);
        }
        public override void Write(byte[] buffer,int offset,int count)=>Write(buffer.AsSpan(offset,count));
        public override bool CanRead=>stream.CanRead;
        public override bool CanWrite=>stream.CanWrite;
        public override bool CanSeek=>false;
        public override void Flush()=>stream.Flush();
        public override long Length=>throw new NotSupportedException();
        public override long Position { get=>throw new NotSupportedException(); set=>throw new NotSupportedException(); }
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long length)=>throw new NotSupportedException();
    }
}
