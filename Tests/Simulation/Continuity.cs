using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Tide.Sim;

internal static partial class Program
{
    // A continuation deliberately starts fresh AI plans. The control and
    // candidate both load the same bytes, receive identical changes of
    // control and must agree on each following action, state and team view.
    private static void Continuity(string destination,string control,bool smoke)
    {
        const string title="archive,rules,map,seats,savedAt,finish,actionsBefore,actionsAfter,keysBefore,keysAfter,views,duplicates,states,saveSha256,traceSha256,resumedSha256";
        string dir=Path.GetFullPath(destination),baseline=control=="-"?null:Path.GetFullPath(control);
        Directory.CreateDirectory(dir);
        string table=Path.Combine(dir,"checks.csv");
        if(File.Exists(table))throw new IOException("Choose a fresh output folder for continuity checks");
        string[] expected=baseline==null?null:File.ReadAllLines(Path.Combine(baseline,"checks.csv"));
        if(expected!=null)Check(expected[0]==title,"continuity file format");
        using var report=new StreamWriter(table){AutoFlush=true};
        report.WriteLine(title);
        int count=0,views=0,duplicates=0,states=0,periodic=0,accepted=0,reshuffles=0;
        byte[] Encode<T>(T x)=>JsonSerializer.SerializeToUtf8Bytes(x,JSON);
        string Digest(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
        void Sample(string name,Func<ReplayData> make)
        {
            string file=name+".json.gz";
            if(baseline==null)
            {
                using var output=File.Open(Path.Combine(dir,file),FileMode.CreateNew);
                using var zip=new GZipStream(output,CompressionLevel.Fastest);
                JsonSerializer.Serialize(zip,make(),JSON);
            }
            ReplayData checkpoint;
            using(var input=File.OpenRead(Path.Combine(baseline??dir,file)))
            using(var zip=new GZipStream(input,CompressionMode.Decompress))
                checkpoint=JsonSerializer.Deserialize<ReplayData>(zip,JSON);
            byte[] original=Encode(checkpoint);
            int seats=checkpoint.config.seats.Length;
            var w=World.Restore(checkpoint);
            Check(!w.Ended&&w.Tick==checkpoint.tick&&w.StateHash()==checkpoint.hash,"starting state "+file);
            var roundTrip=w.Replay();
            Check(roundTrip.simulation==checkpoint.simulation,"rules changed on restore "+file);
            Check(Encode(roundTrip.actions).SequenceEqual(Encode(checkpoint.actions)),"command history "+file);
            if(checkpoint.keys?.Length>0)
                Check(Encode(roundTrip.keys).SequenceEqual(Encode(checkpoint.keys)),"key history "+file);
            using var trace=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            void Number(int n)
            {
                Span<byte> b=stackalloc byte[4];
                BinaryPrimitives.WriteInt32LittleEndian(b,n);
                trace.AppendData(b);
            }
            int frames=0,denied=0,ticks=0;
            int seat=Array.FindIndex(w.View(-1).players,p=>!p.eliminated);
            Check(seat>=0,"no survivor");
            int seq=checkpoint.actions.Where(x=>x.seat==seat&&x.cmd!=null).Select(x=>x.cmd.seq).DefaultIfEmpty(0).Max();
            void Cycle(int level)
            {
                w.SetAI(seat,0);
                var ping=new Cmd{op=Op.Ping,seq=++seq,tick=w.Tick,x=10,z=11};
                Check(w.Submit(seat,ping).Length==0,"resumed sequence rejected");
                int withPing=w.StateHash();
                Check(w.Submit(seat,ping).Length>0&&withPing==w.StateHash(),"duplicate after change of control");
                w.SetAI(seat,level);
                ++denied;++reshuffles;
            }
            int limit=smoke?64:240;
            for(int i=0;i<=limit;i++)
            {
                if((i==0||i==12||i==22||i==56)&&!w.Ended&&!w.View(seat).players[seat].eliminated)
                {
                    if(i==0)Cycle(3);
                    if(i==12)Cycle(0);
                    if(i==22)Cycle(2);
                    if(i==56)Cycle(3);
                }
                if(i==32)
                {
                    var middle=w.Replay();
                    w=World.Restore(middle);
                    Check(middle.simulation==checkpoint.simulation&&middle.hash==w.StateHash(),"second resume "+file);
                }
                Number(w.Tick);Number(w.StateHash());++ticks;
                if(i%20==0||i==32||i==limit||w.Ended)
                {
                    for(int s=-1;s<seats;s++)
                    {
                        byte[] payload=FrameCodec.Encode(w.View(s));
                        Number(s);Number(payload.Length);trace.AppendData(payload);
                        ++frames;
                    }
                }
                if(w.Ended||i==limit)break;
                w.Step();
            }
            var end=w.Replay();
            Check(end.simulation==checkpoint.simulation&&end.tick>checkpoint.tick,"stopped resumption");
            Check(Encode(checkpoint).SequenceEqual(original),"source was mutated");
            var replay=new ReplayPlayer(end);
            while(replay.Step()){}
            Check(replay.Verified,"resumed replay "+file);
            Check(end.actions.Length>=checkpoint.actions.Length+denied,"new command disappeared");
            string signature=Convert.ToHexString(trace.GetHashAndReset());
            string line=string.Join(",",file,end.simulation,end.config.map,seats,checkpoint.tick,end.tick,checkpoint.actions.Length,
                end.actions.Length,checkpoint.keys?.Length??0,end.keys.Length,frames,denied,ticks,Digest(original),signature,Digest(Encode(end)));
            report.WriteLine(line);
            ++count;views+=frames;duplicates+=denied;states+=ticks;
            accepted+=end.actions.Length-checkpoint.actions.Length;
            periodic+=end.keys.Count(k=>k.tick>0&&k.tick%1200==0&&k.tick<end.tick);
            if(expected!=null)Check(count<expected.Length&&line==expected[count],"continuation disagrees with "+file);
        }

        foreach(string version in smoke?new[]{"1.2.3"}:new[]{"1","1.1","1.1.1","1.2.0","1.2.1","1.2.2","1.2.3"})
        {
            Sample("v"+version+"-save",()=>{
                string file="v"+version+"-save.json.gz";
                string path=Path.Combine("Tests","Simulation","Fixtures",file);
                if(!File.Exists(path))path=Path.Combine(AppContext.BaseDirectory,"Fixtures",file);
                using var input=File.OpenRead(path);
                using var zip=new GZipStream(input,CompressionMode.Decompress);
                return JsonSerializer.Deserialize<ReplayData>(zip,JSON);
            });
        }

        foreach(int map in Enumerable.Range(0,smoke?1:6))
        foreach(int tick in smoke?new[]{1200}:new[]{139,1199,1200,1201})
        {
            Sample($"map-{map}-{tick:0000}",()=>{
                int seats=MapData.Capacities[map];
                var roster=Enumerable.Range(0,seats).Select(s=>new Seat{
                    team=s%2,faction=(s/2+map)%2,style=(s+1)%4,name="续局"+s}).ToArray();
                var w=new World(new MatchConfig{map=map,timeLimit=300,credits=1800,seed=13019+map,seats=roster});
                Send(w,new Cmd{op=Op.Ping,x=11,z=11,seq=17});
                Send(w,new Cmd{op=Op.Train,ids=new[]{Find(w,0,Kind.Core)},kind=Kind.Harvester,seq=18});
                Run(w,tick-62);
                for(int seat=0;seat<seats;seat++)w.SetAI(seat,seat%3==1?2:3);
                Run(w,62);
                Check(w.Tick==tick&&!w.Ended,"premature stop");
                // The periodic key at 1200 was taken before these same-tick
                // actions. Replay requires the exact key and command order.
                w.SetAI(0,0);
                Send(w,new Cmd{op=Op.Ping,x=12,z=11,seq=19,tick=w.Tick});
                w.SetAI(0,3);
                var data=w.Replay();
                if(tick==1200)Check(data.keys.Length>=3&&data.keys[^2].tick==tick&&
                    data.keys[^2].actionCount<data.keys[^1].actionCount,"same-tick checkpoint not retained");
                return data;
            });
        }
        if(expected!=null)Check(count+1==expected.Length,"missing continuation cases");
        var summary=new{engine=World.RulesVersion,reference=baseline==null?"self":control,smoke,
            count,states,views,duplicates,periodic,accepted,reshuffles};
        var doc=JsonSerializer.Serialize(summary,new JsonSerializerOptions{WriteIndented=true});
        File.WriteAllText(Path.Combine(dir,"summary.json"),doc);
        Console.WriteLine(doc);
    }
}
