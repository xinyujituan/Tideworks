using Tide.Sim;
using System.Diagnostics;
using System.Text.Json;
using System.IO.Compression;

internal static partial class Program
{
    private sealed record MatchResult(int Game, int Map, int Seed, int Swap, int Gray, int Wind, int Winner, int Ticks,
        int Idle0, int Idle1, int Longest0, int Longest1, double AiMs, int Thinks, int Damage, int Hash, bool Verified, int Stall);

    private static void League(string output, int limitSeconds, int rounds = 1, int firstRound = 0, int onlyMap = -1)
    {
        if(rounds is < 1 or > 50)throw new ArgumentOutOfRangeException(nameof(rounds));
        if(firstRound is < 0 or > 10000)throw new ArgumentOutOfRangeException(nameof(firstRound));
        if(onlyMap is < -1 or > 5)throw new ArgumentOutOfRangeException(nameof(onlyMap));
        Directory.CreateDirectory(output);
        // The same warm-up is excluded for every seed matrix.
        Run(new World(Pair(0,1,3)),1200);
        var results = new List<MatchResult>();
        var timer = Stopwatch.StartNew();
        using var records = new StreamWriter(Path.Combine(output,"games.csv")) { AutoFlush = true };
        records.WriteLine("game,map,seed,swap,unionAI,accordAI,winnerFaction,ticks,creditsUnion,creditsAccord,maxGapUnion,maxGapAccord,aiMs,decisions,damage,hash,verified,maxInactiveTicks");
        for (int round = firstRound; round < firstRound + rounds; ++round)
        for (int map = 0; map < 6; map++)
        for (int g = 1; g <= 3; ++g)
        for (int f = 1; f <= 3; ++f)
        for (int swap = 0; swap < 2; ++swap)
        {
            if(onlyMap>=0&&onlyMap!=map)continue;
            int seed = 13921 + map * 101 + g * 13 + f * 3 + round * 104729;
            int game = results.Count + 1;
            var c = Pair(map,g,f,seed);
            c.timeLimit = limitSeconds;
            if (swap == 1) Array.Reverse(c.seats);
            var w = new World(c);
            int lastActive=0,maxInactive=0;
            long activity=0;
            while (!w.Ended)
            {
                w.Step();
                long now=w.VisionUpdates+w.Damage+w.Spawned;
                if(activity!=now){activity=now;lastActive=w.Tick;}
                maxInactive=Math.Max(maxInactive,w.Tick-lastActive);
            }
            var data = w.Replay();
            bool verified = false;
            try
            {
                var player = new ReplayPlayer(data);
                while (player.Step()) { }
                verified = player.Verified;
            }
            catch (Exception e)
            {
                File.WriteAllText(Path.Combine(output,$"replay-error-{game}.txt"),e.ToString());
            }
            if (w.Winner == -1 || !verified || maxInactive>=120*World.Hz || (game <=108 && (game - 1) % 18 == 0))
            {
                using var zipped = new GZipStream(File.Create(Path.Combine(output,$"replay-{game:D3}.json.gz")),CompressionLevel.Fastest);
                JsonSerializer.Serialize(zipped,data,JSON);
            }
            var states = w.View(-1).players;
            var row = new MatchResult(game,map,seed,swap,g,f,w.Winner,w.Tick,states[swap].credits,
                states[1-swap].credits,w.MaxSilence(swap),w.MaxSilence(1-swap),w.TimeAI*1000.0/Stopwatch.Frequency,
                (int)w.StepsAI,(int)w.Damage,w.StateHash(),verified,maxInactive);
            results.Add(row);
            records.WriteLine($"{game},{map},{seed},{swap},{g},{f},{w.Winner},{w.Tick},{row.Idle0},{row.Idle1},{row.Longest0},{row.Longest1},{row.AiMs:F4},{row.Thinks},{row.Damage},{row.Hash},{verified},{maxInactive}");
            if (game%18==0) Console.WriteLine($"games={game} time={timer.Elapsed.TotalSeconds:F1}s draws={results.Count(r=>r.Winner==-1)} failed={results.Count(r=>!r.Verified)}");
        }
        using var summary = new StreamWriter(Path.Combine(output,"summary.csv"));
        summary.WriteLine("map,faction,difficulty,seatGames,wins,losses,draws,winPercent,avgSeconds,avgCredits,meanLongestGapSeconds,worstGapSeconds,timeoutPercent,meanAiMsPerTick,meanAiMsPerDecision,replaysVerified,stallPercent");
        for (int map=-1; map<6; ++map)
        for (int faction=-1; faction<2; ++faction)
        for (int level=0;level<=3;++level)
        {
            if(onlyMap>=0&&map>=0&&onlyMap!=map)continue;
            var sides = results.Where(r=>map==-1||r.Map==map)
                .SelectMany(r=>Enumerable.Range(0,2).Select(side=>(match:r,side)))
                .Where(pair=>faction<0||pair.side==faction)
                .Where(pair=>level==0||(pair.side==0?pair.match.Gray:pair.match.Wind)==level).ToArray();
            int wins=sides.Count(a=>a.match.Winner==a.side),draws=sides.Count(a=>a.match.Winner==-1);
            double credits=sides.Average(a=>a.side==0?a.match.Idle0:a.match.Idle1);
            double gap=sides.Average(a=>a.side==0?a.match.Longest0:a.match.Longest1);
            int worst=sides.Max(a=>a.side==0?a.match.Longest0:a.match.Longest1);
            int timeout=sides.Count(a=>a.match.Ticks>=limitSeconds*World.Hz);
            int duration=sides.Sum(a=>a.match.Ticks);
            double costs=sides.Sum(a=>a.match.AiMs);
            summary.WriteLine($"{map},{faction},{level},{sides.Length},{wins},{sides.Length-wins-draws},{draws},{100.0*wins/sides.Length:F1},{duration/20.0/sides.Length:F1},{credits:F1},{gap/20:F1},{worst/20.0:F1},{100.0*timeout/sides.Length:F1},{costs/duration:F5},{costs/sides.Sum(a=>a.match.Thinks):F5},{sides.Count(a=>a.match.Verified)},{100.0*sides.Count(a=>a.match.Stall>=120*World.Hz)/sides.Length:F1}");
        }
        Console.WriteLine($"Done {results.Count} games, {results.Count(r=>r.Winner==0)} union, {results.Count(r=>r.Winner==1)} accord, {results.Count(r=>r.Winner==-1)} draws, {results.Count(r=>r.Verified)} verified");
        using var pairings = new StreamWriter(Path.Combine(output,"pairings.csv"));
        pairings.WriteLine("unionAI,accordAI,games,unionWins,accordWins,draws,meanSeconds");
        foreach(var pair in results.GroupBy(r=>(r.Gray,r.Wind)))
            pairings.WriteLine($"{pair.Key.Gray},{pair.Key.Wind},{pair.Count()},{pair.Count(r=>r.Winner==0)},{pair.Count(r=>r.Winner==1)},{pair.Count(r=>r.Winner<0)},{pair.Average(r=>r.Ticks)/World.Hz:F1}");
        Check(results.All(r=>r.Verified),"deterministic replay failed");
    }

    private static void Review(string file)
    {
        using var stream = new GZipStream(File.OpenRead(file),CompressionMode.Decompress);
        var data=JsonSerializer.Deserialize<ReplayData>(stream,JSON);
        var replay=new ReplayPlayer(data);
        int step=0;
        while(replay.Step())
        {
            if(++step % 1200==0)Print(replay.World);
        }
        Print(replay.World);
        var last=replay.World.View(-1);
        foreach(var e in last.entities)
            Console.WriteLine($"{e.id} {e.owner} {e.kind} ({e.x},{e.z}) {e.order} to ({e.dx},{e.dz}) hp={e.hp} last={e.lastAction} hit={e.lastHit} cargo={e.cargo}");
        Check(replay.Verified,"replay mismatch");
    }

    private static void RecheckFailures(string output,IEnumerable<string> files)
    {
        Directory.CreateDirectory(output);
        using var csv=new StreamWriter(Path.Combine(output,"recheck.csv")){AutoFlush=true};
        csv.WriteLine("seed,map,oldTicks,newTicks,oldWinner,newWinner,maxInactiveTicks,hash,verified");
        foreach(string file in files)
        {
            using var stream=new GZipStream(File.OpenRead(file),CompressionMode.Decompress);
            var old=JsonSerializer.Deserialize<ReplayData>(stream,JSON);
            var historical=new ReplayPlayer(old);
            while(historical.Step()){}
            Check(historical.Verified,"historical replay mismatch");
            var w=new World(old.config);
            long activity=0;
            int last=0,maxGap=0;
            while(!w.Ended)
            {
                w.Step();
                long now=w.VisionUpdates+w.Spawned+w.Damage;
                if(activity!=now){activity=now;last=w.Tick;}
                maxGap=Math.Max(maxGap,w.Tick-last);
            }
            var data=w.Replay();
            var player=new ReplayPlayer(data);
            while(player.Step()){}
            var row=$"{old.config.seed},{old.config.map},{old.tick},{w.Tick},{historical.World.Winner},{w.Winner},{maxGap},{data.hash},{player.Verified}";
            Console.WriteLine(row);
            csv.WriteLine(row);
            using var save=new GZipStream(File.Create(Path.Combine(output,$"seed-{old.config.seed}.json.gz")),CompressionLevel.Optimal);
            JsonSerializer.Serialize(save,data,JSON);
            Check(player.Verified,"recheck playback failed");
        }
    }
}
