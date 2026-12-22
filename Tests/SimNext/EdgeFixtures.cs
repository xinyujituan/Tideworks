using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Tide.Sim;

internal static partial class Program
{
    static partial void AddPlacementTests(List<(string name,Action run)> tests)
    {
        tests.Add(("boundary",EdgeChecks));
        tests.Add(("edgecodec",EdgeLimits));
    }

    // Independent reference assembled from the frozen 1.2.2 writer and
    // BinaryWriter's own positive 7-bit encoding. No new transport methods.
    private static byte[] EdgeSuffix(int[] cells,bool explicitClear=false)
    {
        if(cells.Length==0&&!explicitClear)return Array.Empty<byte>();
        using var stream=new MemoryStream();
        using var write=new BinaryWriter(stream,Encoding.UTF8,true);
        write.Write((byte)0xb3);
        write.Write7BitEncodedInt(cells.Length);
        int prior=-1;
        foreach(int cell in cells)
        {
            write.Write7BitEncodedInt(cell-prior);
            prior=cell;
        }
        return stream.ToArray();
    }

    private static void EdgeLimits()
    {
        int cells=0;
        for(int map=0;map<MapData.Widths.Length;map++)
        {
            // Synthetic maximum-size extension. It tests the transport limits
            // only, never represents a legal all-visible game state.
            var world=new World(FrontierConfig(map));
            var view=world.View(0);
            Array.Fill(view.fog,(byte)2);
            int cap=MapData.Widths[map]*MapData.Widths[map];
            view.blockedCells=null;
            var initial=FrameCodec.Encode(view);
            var plain=FrameCodec.Decode(initial);
            Check(plain.blockedCells.Length==0&&plain.fog.Length==cap,"legacy-tail defaults");
            view.blockedCells=Enumerable.Range(0,cap).ToArray();
            var bytes=FrameCodec.Encode(view);
            Check(bytes.SequenceEqual(initial.Concat(EdgeSuffix(view.blockedCells))),"maximum cell list differs from independent writer");
            var current=FrameCodec.DecodeInto(bytes,new Snapshot());
            Check(current.blockedCells.SequenceEqual(view.blockedCells),"maximum cell list truncated");
            cells+=cap;
            var oversized=world.View(0);
            oversized.fog=new byte[cap+1];
            oversized.fog[cap]=2;
            oversized.blockedCells=new[]{cap};
            ExpectInvalid(()=>FrameCodec.Encode(oversized),"oversized map accepted");
            ExpectInvalid(()=>FrameCodec.Encode(plain,oversized),"invalid baseline fog accepted");
            ExpectInvalid(()=>FrameCodec.Decode(FrameCodec.Encode(plain,current),oversized),"invalid baseline fog decoded");
            var reset=FrameCodec.Encode(plain,current);
            Check(reset[^2]==0xb3&&reset[^1]==0,"explicit empty occupancy missing");
            var clean=FrameCodec.DecodeInto(reset,new Snapshot(),current);
            Check(clean.blockedCells.Length==0,"previous maximum list retained");
            view.blockedCells=new[]{0,cap-1};
            var sparse=FrameCodec.DecodeBase64Into(FrameCodec.EncodeBase64(view,clean),current,clean);
            Check(sparse.blockedCells.SequenceEqual(view.blockedCells),"boundary cells missing");
            view.blockedCells=new[]{cap};
            ExpectInvalid(()=>FrameCodec.Encode(view),"one cell beyond index accepted");
            ExpectInvalid(()=>FrameCodec.Decode(initial.Concat(EdgeSuffix(view.blockedCells)).ToArray()),"one cell beyond index decoded");
            view.blockedCells=Enumerable.Range(0,cap+1).ToArray();
            ExpectInvalid(()=>FrameCodec.Encode(view),"one cell beyond cap accepted");
            ExpectInvalid(()=>FrameCodec.Decode(initial.Concat(EdgeSuffix(view.blockedCells)).ToArray()),"one cell beyond cap decoded");
            view.blockedCells=new[]{cap-1,0};
            ExpectInvalid(()=>FrameCodec.Encode(view),"unsorted cells accepted");
            ExpectInvalid(()=>FrameCodec.DecodeInto(bytes[..^1],clean),"truncated region decoded");
            Check(clean.EntityCount==0&&clean.blockedCells.Length==0,"truncated frame retained data");
            FrameCodec.DecodeInto(initial,clean);
            Check(FrameCodec.Encode(clean).SequenceEqual(initial),"could not recover clean full frame");
        }
        Console.WriteLine($"mapCaps={MapData.Widths.Length} decodedCells={cells}");
    }

    internal static void EdgeChecks()
    {
        var world=new World(FrontierConfig(4));
        Send(world,new Cmd{op=Op.Build,kind=Kind.Beacon,x=47,z=11},1);
        Send(world,new Cmd{op=Op.Move,seq=1,x=17,z=12,ids=new[]{6}},0);
        Send(world,new Cmd{op=Op.Move,seq=1,x=40,z=12,ids=new[]{15}},1);
        Run(world,150);
        var before=world.View(0);
        var preparation=world.Replay();
        var claim=new Cmd{op=Op.Build,kind=Kind.Beacon,x=28,z=8,seq=2};
        var blind=new Cmd{op=Op.Build,kind=Kind.Beacon,x=30,z=7,seq=2};
        int width=world.Map.width;
        Check(Rules.CanBuild(world.Map,before,Kind.Beacon,28,8)=="","clean site rejected");
        Check(before.fog[7*width+30]!=2,"opposing centre already visible");
        Send(world,blind,1);
        var shadow=world.View(0);
        int id=world.View(1).entities.Single(e=>e.owner==1&&e.kind==Kind.Beacon&&e.x==30).id;
        int[] expected=(from z in Enumerable.Range(6,3) from x in Enumerable.Range(29,3)
            let k=z*width+x where before.fog[k]==2 select k).ToArray();
        Check(expected.Length>=2&&shadow.blockedCells.Except(before.blockedCells).SequenceEqual(expected),"visible footprint cells mismatch");
        Check(shadow.Find(id).id==0&&shadow.blockedCells.All(k=>shadow.fog[k]==2),"hidden site disclosed");
        Check(shadow.entities.Select(e=>e.id).SequenceEqual(before.entities.Select(e=>e.id)),"new identity appeared");
        Check(world.View(-1).blockedCells.Length==0,"unnecessary spectator extension");
        var preview=Rules.CanBuild(world.Map,shadow,Kind.Beacon,28,8);
        int hash=world.StateHash();
        Check(preview!=""&&world.Submit(0,claim)==preview&&world.StateHash()==hash,"authority and prediction differ");
        Send(world,new Cmd{op=Op.Cancel,ids=new[]{id},seq=3},1);
        var after=world.View(0);
        Check(before.blockedCells.SequenceEqual(after.blockedCells),"cancel retained stale occupancy");
        Check(Rules.CanBuild(world.Map,after,Kind.Beacon,28,8)=="","cancel did not release site");
        var full=FrameCodec.Encode(shadow);
        // These twin boards are privacy controls only. Their occupancy comes
        // from the same legal board fixture. Swap the hidden type and owner
        // directly, without advancing the simulation or changing public input.
        foreach(int hiddenOwner in new[]{1,2,7})
        foreach(var hiddenType in new[]{Kind.Turbine,Kind.Depot,Kind.Spire})
        {
            var twin=World.Restore(preparation);
            twin.Spawn(hiddenOwner,hiddenType,30,7,false);
            var twinView=twin.View(0);
            Check(FrameCodec.Encode(twinView).SequenceEqual(full),"hidden owner or type changed the public frame");
            Check(Rules.CanBuild(twin.Map,twinView,Kind.Beacon,28,8)==preview&&twin.Submit(0,claim)==preview,
                "hidden owner or type changed the rejection");
        }
        var set=FrameCodec.Encode(shadow,before);
        var clear=FrameCodec.Encode(after,shadow);
        if(after.blockedCells.Length==0)Check(clear[^2]==0xb3&&clear[^1]==0,"missing explicit clear");
        var pool=new[]{new Snapshot(),new Snapshot()};
        var original=FrameCodec.DecodeInto(FrameCodec.Encode(before),pool[0]);
        var updated=FrameCodec.DecodeInto(set,pool[1],original);
        Check(FrameCodec.Encode(updated).SequenceEqual(full),"compressed occupancy lost");
        ExpectInvalid(()=>FrameCodec.DecodeInto(clear,new Snapshot{blockedCells=updated.blockedCells},updated),"aliased occupancy allowed");
        var empty=FrameCodec.DecodeBase64Into(Convert.ToBase64String(clear),pool[0],updated);
        Check(empty.blockedCells.SequenceEqual(after.blockedCells)&&updated.blockedCells.SequenceEqual(shadow.blockedCells),"aliased baseline");
        var reusable=new Snapshot();
        world.FillNetworkView(0,reusable);
        Check(reusable.blockedCells.SequenceEqual(after.blockedCells),"pooled clear mismatch");
        int concurrent=Environment.GetEnvironmentVariable("TIDE_AUDIT_THREADS")=="1"?1:2;
        Parallel.For(0,64,new ParallelOptions{MaxDegreeOfParallelism=concurrent},i=>{
            var first=FrameCodec.DecodeBase64Into(FrameCodec.EncodeBase64(shadow,before),new Snapshot(),before);
            var second=FrameCodec.DecodeInto(FrameCodec.Encode(after,first),new Snapshot(),first);
            Check(FrameCodec.Encode(first).SequenceEqual(full)&&second.blockedCells.SequenceEqual(before.blockedCells),"parallel occupancy mismatch");
        });
        var wrong=world.View(0);
        wrong.blockedCells=new[]{7*width+30};
        ExpectInvalid(()=>FrameCodec.Encode(wrong),"hidden cell accepted");
        wrong.blockedCells=new[]{expected[0],expected[0]};
        ExpectInvalid(()=>FrameCodec.Encode(wrong),"duplicate cell accepted");
        var clean=world.View(0);clean.blockedCells=null;
        var absent=FrameCodec.Encode(clean);
        var inherited=FrameCodec.DecodeInto(absent,new Snapshot{blockedCells=new[]{expected[0]}});
        Check(inherited.blockedCells.Length==0,"missing extension retained cells");
        ExpectInvalid(()=>FrameCodec.Decode(absent.Concat(EdgeSuffix(new[]{7*width+30})).ToArray()),"hidden cell decoded");
        ExpectInvalid(()=>FrameCodec.Decode(absent.Concat(EdgeSuffix(new[]{expected[0],expected[0]})).ToArray()),"duplicate cell decoded");
        ExpectInvalid(()=>FrameCodec.Decode(absent.Concat(new byte[]{0xb3,0,0}).ToArray()),"trailing data accepted");
        var bare=FrameCodec.Encode(world.View(-1));
        ExpectInvalid(()=>FrameCodec.Decode(bare.Concat(new byte[]{0xb3,1,0}).ToArray()),"zero gap accepted");
        ExpectInvalid(()=>FrameCodec.Decode(bare.Concat(new byte[]{0xb3,1,255,255,7}).ToArray()),"out-of-bounds cell accepted");
        ExpectInvalid(()=>FrameCodec.Decode(bare.Concat(new byte[]{0xb3,255,255,7}).ToArray()),"excess count accepted");
        blind.seq=4;
        Send(world,blind,1);
        int nextId=world.View(1).entities.Single(e=>e.owner==1&&e.kind==Kind.Beacon&&e.x==30).id;
        world.FillNetworkView(0,reusable);
        Check(reusable.blockedCells.SequenceEqual(shadow.blockedCells),"pooled set mismatch");
        var toggled=new Snapshot();
        world.FillNetworkView(0,toggled);
        Check(toggled.blockedCells.SequenceEqual(shadow.blockedCells),"seat bind mismatch");
        world.FillNetworkView(-1,toggled);
        Check(toggled.blockedCells.Length==0,"spectator inherited stale cells");
        world.FillNetworkView(0,toggled);
        Check(FrameCodec.Encode(toggled).SequenceEqual(FrameCodec.Encode(reusable)),"seat switch retained spectator state");

        // A scout can leave the area before ever observing the centre.
        // Unknown ground must not carry a remembered footprint.
        var retreat=World.Restore(world.Replay());
        Send(retreat,new Cmd{op=Op.Move,seq=2,x=5,z=7,ids=new[]{6}});
        Run(retreat,125);
        var covered=retreat.View(0);
        Check(covered.Find(nextId).id==0&&expected.All(k=>covered.fog[k]!=2)&&
            !covered.blockedCells.Intersect(expected).Any(),"withdrawal disclosed a hidden building");
        var fogDelta=FrameCodec.Encode(covered,reusable);
        var current=FrameCodec.DecodeInto(fogDelta,toggled,reusable);
        Check(FrameCodec.Encode(current).SequenceEqual(FrameCodec.Encode(covered)),"fog withdrawal delta mismatch");

        Send(world,new Cmd{op=Op.Move,seq=2,x=22,z=11,ids=new[]{6}});
        Run(world,100);
        var visible=world.View(0);
        Check(visible.Find(nextId).id==nextId&&!visible.blockedCells.Intersect(expected).Any(),"centre reveal left partial fringe");
        var revealed=FrameCodec.Decode(FrameCodec.Encode(visible,reusable),reusable);
        Check(FrameCodec.Encode(revealed).SequenceEqual(FrameCodec.Encode(visible)),"reveal delta mismatch");
        var replay=new ReplayPlayer(world.Replay());
        while(replay.Step()){}
        Check(replay.Verified,"new replay");
        string file=Path.Combine("Tests","Simulation","Fixtures","v1.2.2-frontier.json.gz");
        if(!File.Exists(file))file=Path.Combine(AppContext.BaseDirectory,"Fixtures",Path.GetFileName(file));
        using var gzip=new GZipStream(File.OpenRead(file),CompressionMode.Decompress);
        var old=new ReplayPlayer(JsonSerializer.Deserialize<ReplayData>(gzip,JSON));
        while(old.Step()){}
        Check(old.Verified&&old.World.View(-1).entities.Count(e=>e.kind==Kind.Beacon)==3,"old placement replay changed");
        Console.WriteLine($"PASS {World.RulesVersion} legacyOverlap={old.Verified} predictionMatches=True twins=9 set={set.Length} clear={clear.Length} fringe={string.Join(',',expected)} allBefore={before.blockedCells.Length} allAfter={after.blockedCells.Length} centre={nextId} iterations=64 workers={concurrent}");
    }
}
