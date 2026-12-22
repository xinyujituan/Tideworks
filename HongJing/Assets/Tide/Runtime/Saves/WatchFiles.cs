using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Tide.Sim;
using UnityEngine;

// Save files are offline replays plus a small camera/selection header. Neither a save
// nor a camera file is ever used to construct a multiplayer world or its sequence number.
namespace Tide.Client
{
    [Serializable] sealed class Detachment
    {
        public int[] members;
    }
    [Serializable] sealed class ChartMemory
    {
        public int schema=1,map,seat,tick,primary,mission;
        public float x,z,size;
        public int[] selected;
        public Detachment[] groups;
        public bool tutorial,harbor,column,district,raid;
        public int lesson,speed,commands,teamCount,faction;
        public long written;
        public string slot,rules;
        bool UsesOperations => rules is "1.14.0" or World.RulesVersion;
        public bool UsesNations => UsesOperations || rules is "1.13.0" or "1.12.1" or "1.12.0" or "1.11.0" or "1.10.1" or "1.10.0" or "1.9.0" or "1.8.0" or "1.7.0" or "1.6.0" or "1.5.0";

        public ChartMemory() {}
        public ChartMemory(CommandPost cmd)
        {
            var b=cmd.Battle;
            var a=cmd.Camera;
            map=b.View.map;seat=b.Self;tick=b.View.tick;mission=b.View.story.id;
            if(b.View.UsesOperations)rules=b.View.UsesLogistics?World.RulesVersion:"1.14.0";
            x=a.Center.x;z=a.Center.y;size=a.Size;
            speed=b.Speed;commands=b.Commands;harbor=b.Harbor;column=b.Column;district=b.District;raid=b.AirRaid;
            teamCount=b.View.players.Length;faction=b.Me.faction;
            written=DateTime.UtcNow.Ticks;
            primary=cmd.Primary;
            var ids=new List<int>(cmd.Selected.Count);
            foreach(int id in cmd.Selected)
            {
                var e=cmd.Frame.Find(id);
                if(e.id>0&&e.owner==seat)ids.Add(id);
            }
            selected=ids.ToArray();
            groups=new Detachment[cmd.Groups.Length];
            for(int i=0;i<groups.Length;i++)groups[i]=new Detachment{members=cmd.Groups[i].ToArray()};
        }
        public bool Valid()
        {
            if(mission!=0 && ((uint)(mission-1)>=Campaign.Count||!UsesOperations||seat!=0||
                teamCount!=2||tutorial||column||harbor||district||raid||map!=Campaign.Get(mission).map||
                faction!=Campaign.Get(mission).country))return false;
            if(column&&(harbor||tutorial||map!=SnowTown.Id))return false;
            if(raid&&!district)return false;
            if(district&&(column||harbor||tutorial||map!=Frontier.Id||teamCount!=2))return false;
            if(schema!=1||(uint)map>=MapData.Names.Length||seat<0||seat>7||tick<0||tick>7200*World.Hz||
               size<.1f||size>90||!(x>=0&&x<=MapData.Widths[map])||!(z>=0&&z<=MapData.Widths[map])||
               float.IsNaN(size)||groups==null||groups.Length!=10||selected==null||selected.Length>4096||
               (uint)faction>=Nations.Limit(UsesOperations)||!string.IsNullOrEmpty(rules)&&!UsesNations&&faction>=2||teamCount<2||teamCount>8||written<1||written>DateTime.MaxValue.Ticks)return false;
            foreach(var group in groups)if(group?.members==null||group.members.Length>4096)return false;
            return true;
        }
        public bool Restore(CommandPost cmd)
        {
            var b=cmd.Battle;
            if(!Valid()||seat!=b.Self||mission!=b.View.story.id||map!=b.View.map||tick>b.View.tick||teamCount!=b.View.players.Length||
               faction!=b.Me.faction||(b.Spectating&&!b.WatchingTeam)||b.Benchmark)return false;
            var rig=cmd.Camera;
            rig.SetSize(size,true);rig.Seek(new Vector2(x,z),true);
            if(!b.WatchingTeam)cmd.RestoreSelection(primary,selected,groups);
            return true;
        }
    }

    internal static class WatchFiles
    {
        // Fixed magic and bounded lengths also let the continue menu enumerate
        // headers without inflating two hours of orders on the render thread.
        const int Magic=0x31565754;
        const int HeaderMax=512*1024;
        const int ReplayMax=192*1024*1024;
        static UTF8Encoding Utf8=>new UTF8Encoding(false,true);
        public sealed class Entry
        {
            public ChartMemory header;
            public string file;
            public bool backup;
        }
        public sealed class Loaded
        {
            public ChartMemory header;
            public World world;
            public MatchConfig config;
            public bool backup;
        }
        internal static void Publish(string path,Action<FileStream> write,bool keepBackup=false)
        {
            string folder=Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            // Appending a GUID to an account + match digest produced a 267-byte
            // path, truncated by the Android file backend on LDPlayer. Keep the
            // full identifiers for published saves and use a short sibling for
            // the atomic move. Only clean up a file we actually created.
            string pending=Path.Combine(folder,Guid.NewGuid().ToString("N")+".pending");
            var file=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None,32768);
            try
            {
                using(file)
                {
                    write(file);
                    file.Flush(true);
                }
                if(File.Exists(path))File.Replace(pending,path,keepBackup?path+".damaged-"+Guid.NewGuid().ToString("N").Substring(0,8):path+".prev");
                else File.Move(pending,path);
            }
            finally{ if(File.Exists(pending))File.Delete(pending); }
        }
        public static void WriteViewport(string path,ChartMemory header)
        {
            byte[] data=Utf8.GetBytes(JsonUtility.ToJson(header));
            if(data.Length>HeaderMax)throw new InvalidDataException();
            Publish(path,file=>file.Write(data,0,data.Length));
        }
        public static ChartMemory ReadViewport(string path)
        {
            foreach(var candidate in new[]{path,path+".prev"})
            {
                try
                {
                    var file=new FileInfo(candidate);
                    if(!file.Exists||file.Length>HeaderMax)continue;
                    var m=JsonUtility.FromJson<ChartMemory>(File.ReadAllText(file.FullName,Utf8));
                    if(m!=null&&m.Valid())return m;
                }
                catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException){}
            }
            return null;
        }
        public static void Save(string path,ChartMemory header,ReplayData replay)
        {
            if(!header.Valid()||header.tick!=replay.tick||header.map!=replay.config.map||header.mission!=replay.config.mission)throw new InvalidDataException();
            byte[] data=Utf8.GetBytes(JsonUtility.ToJson(header));
            byte[] actions=Utf8.GetBytes(JsonUtility.ToJson(replay));
            if(data.Length>HeaderMax||actions.Length>ReplayMax)throw new InvalidDataException();
            Publish(path,file=>{
                using(var head=new BinaryWriter(file,Utf8,true))
                {
                    head.Write(Magic);
                    head.Write(data.Length);
                    head.Write(data);
                    head.Write(actions.Length);
                }
                using(var zip=new GZipStream(file,System.IO.Compression.CompressionLevel.Fastest,true))
                    zip.Write(actions,0,actions.Length);
            });
        }
        static ChartMemory Header(BinaryReader stream,string id)
        {
            if(stream.ReadInt32()!=Magic)throw new InvalidDataException();
            int len=stream.ReadInt32();
            if(len<2||len>HeaderMax)throw new InvalidDataException();
            var bytes=stream.ReadBytes(len);
            if(bytes.Length!=len)throw new EndOfStreamException();
            var m=JsonUtility.FromJson<ChartMemory>(Utf8.GetString(bytes));
            if(m==null||!m.Valid()||m.slot!=id||m.seat!=0)throw new InvalidDataException();
            return m;
        }
        public static List<Entry> List(string directory,out int damaged)
        {
            var entries=new List<Entry>();
            damaged=0;
            if(!Directory.Exists(directory))return entries;
            var ids=new HashSet<string>();
            foreach(var path in Directory.GetFiles(directory,"*.twv*"))
            {
                string name=Path.GetFileName(path);
                if(!name.EndsWith(".twv",StringComparison.Ordinal)&&!name.EndsWith(".twv.prev",StringComparison.Ordinal))continue;
                var id=name.Split('.')[0];
                if(Guid.TryParseExact(id,"N",out _))ids.Add(id);
            }
            foreach(var id in ids)
            {
                string path=Path.Combine(directory,id+".twv");
                if(File.Exists(path+".closed"))continue;
                bool ok=false;
                for(int j=0;j<2&&!ok;j++)
                {
                    try
                    {
                        using(var head=new BinaryReader(File.OpenRead(path+(j==1?".prev":"")),Utf8))
                        {
                            var h=Header(head,id);
                            entries.Add(new Entry{file=path,header=h,backup=j==1});
                            ok=true;
                        }
                    }
                    catch(Exception e) when(e is IOException || e is InvalidDataException || e is ArgumentException || e is UnauthorizedAccessException){}
                }
                if(!ok)damaged++;
            }
            entries.Sort((a,b)=>b.header.written.CompareTo(a.header.written));
            return entries;
        }
        public static Loaded Load(string path)
        {
            string id=Path.GetFileNameWithoutExtension(path);
            if(!Guid.TryParseExact(id,"N",out _))throw new InvalidDataException();
            for(int j=0;j<2;j++)
            {
                try
                {
                    using(var input=File.OpenRead(path+(j==1?".prev":"")))
                    using(var reader=new BinaryReader(input,Utf8,true))
                    {
                        var header=Header(reader,id);
                        int len=reader.ReadInt32();
                        if(len<2||len>ReplayMax||input.Length>ReplayMax+HeaderMax+65536)throw new InvalidDataException();
                        var bytes=new byte[len];
                        using(var zip=new GZipStream(input,CompressionMode.Decompress))
                        {
                            int n=0;
                            while(n<len)
                            {
                                int got=zip.Read(bytes,n,len-n);
                                if(got==0)throw new EndOfStreamException();
                                n+=got;
                            }
                            if(zip.ReadByte()!=-1)throw new InvalidDataException();
                        }
                        var data=JsonUtility.FromJson<ReplayData>(Utf8.GetString(bytes));
                        if(data?.config==null||data.config.Validate()!=""||data.tick!=header.tick||
                           data.config.map!=header.map||data.config.mission!=header.mission||data.simulation!=header.rules||
                           data.config.seats.Length!=header.teamCount||data.config.seats[0].ai!=0||
                           data.config.seats[0].faction!=header.faction)throw new InvalidDataException();
                        World restored=World.Restore(data);
                        if(restored.Ended)throw new InvalidDataException();
                        return new Loaded{header=header,config=data.config,world=restored,backup=j>0};
                    }
                }
                catch(Exception e) when(!(e is OutOfMemoryException))
                {
                    if(j==1)throw new InvalidDataException("本局及上一次存档都未通过校验。原文件已保留。",e);
                }
            }
            throw new InvalidDataException();
        }
    }
}
