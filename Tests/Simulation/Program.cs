using Tide.Sim;
using System.Diagnostics;
using System.Text.Json;
using System.Globalization;

internal static partial class Program
{
    private static readonly JsonSerializerOptions JSON = new() { IncludeFields = true };
    static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string command = args.FirstOrDefault() ?? "test";
        switch (command)
        {
            case "smoke": Smoke(args.Length > 1 ? int.Parse(args[1]) : 7200); break;
            case "bench": Bench(args.Length > 1 ? int.Parse(args[1]) : 300, args.Length > 2 ? int.Parse(args[2]) : -1); break;
            case "plannerload": PlannerLoad(args[1],args.Length>2?int.Parse(args[2]):900); break;
            case "test": return Test(args.Skip(1).ToArray());
            case "continuity": Continuity(args[1],args.Length>2?args[2]:"-",args.Length>3&&args[3]=="smoke");break;
            case "teams": TeamTrials(args.Length>1?args[1]:"Docs/SimulationEvidence/teams"); break;
            case "technology": TechnologyEvidence(args.Length>1?args[1]:"Docs/SimulationEvidence/technology"); break;
            case "frontier": FrontierSurvey(args.Length>1?args[1]:"Docs/SimulationEvidence/frontier"); break;
            case "openingaudit": OpeningAudit(args[1]); break;
            case "portaudit": PortAudit(args[1]); break;
            case "pilotmetrics": PilotMetrics(args[1],args.Length>2?int.Parse(args[2]):0,args.Length>3?int.Parse(args[3]):1,
                args.Length>4?int.Parse(args[4]):0,args.Length>5&&args[5]=="mixed"); break;
            case "paceaudit": PaceAudit(args[1],args.Length>2?int.Parse(args[2]):300); break;
            case "sorties": Sorties(args.Length>1?args[1]:"Docs/SimulationEvidence/sorties"); break;
            case "spacing": Spacing(args.Length>1?args[1]:"Docs/SimulationEvidence/spacing"); break;
            case "spacingcost": SpacingCost(args.Length>1?int.Parse(args[1]):600); break;
            case "crossover": Crossover(args[1],args.Length>2?int.Parse(args[2]):0,args.Length>3?int.Parse(args[3]):1,args.Length>4?int.Parse(args[4]):0); break;
            case "duels": Duels(args.Length>1?args[1]:"Docs/SimulationEvidence/duels",args.Length>2?int.Parse(args[2]):0,args.Length>3?int.Parse(args[3]):3,args.Length>4?int.Parse(args[4]):0); break;
            case "league": League(args.Length > 1 ? args[1] : "Docs/SimulationEvidence/league", args.Length > 2 ? int.Parse(args[2]) : 1800,args.Length>3?int.Parse(args[3]):1,args.Length>4?int.Parse(args[4]):0,args.Length>5?int.Parse(args[5]):-1); break;
            case "review": Review(args[1]); break;
            case "trace": TraceAudit(args[1],args[2]); break;
            case "recheck": RecheckFailures(args[1],args.Skip(2)); break;
            case "fixture": SaveFixture(args[1]); break;
            case "first": FirstPlay(args.Length>1?args[1]:"Docs/SimulationEvidence/first-play"); break;
            case "groups": Formations(args.Length>1?args[1]:"Docs/SimulationEvidence/first-play"); break;
            case "soak": Soak(args.Length>1?int.Parse(args[1]):1800, args.Length>2?int.Parse(args[2]):1000, args.Length>3?args[3]:"Docs/SimulationEvidence/soak",args.Length>4?int.Parse(args[4]):0,args.Length>5&&args[5]=="pooled"); break;
            case "pressure": Pressure(args.Length>1?int.Parse(args[1]):600, args.Length>2?int.Parse(args[2]):1000, args.Length>3?int.Parse(args[3]):0); break;
            case "floor": PopulationFloor(args[1],int.Parse(args[2]),int.Parse(args[3])); break;
            case "allocation": AllocationProbe(args.Length>1?int.Parse(args[1]):600,args.Length>2&&args[2]=="pooled"); break;
            default: Console.Error.WriteLine("Unsupported command"); return 1;
        }
        return 0;
    }

    private static MatchConfig Pair(int map = 0, int level = 2, int foe = 2, int seed = 42)
        => new() { map = map, seed = seed, credits = 1200, seats = new[] {
            new Seat { name = "灰堤", team = 0, faction = 0, ai = level },
            new Seat { name = "逐风", team = 1, faction = 1, ai = foe }
        } };

    private static void SaveFixture(string path)
    {
        var w=Open(1,0,2,1200);
        int[] guards=w.View(0).entities.Where(e=>e.kind==Kind.Guard).Select(e=>e.id).ToArray();
        Send(w,new Cmd{op=Op.Move,ids=guards,x=57,z=22,seq=1});
        Send(w,new Cmd{op=Op.Patrol,ids=guards,x=10,z=53,append=true,seq=2});
        Run(w,300);
        w.SetAI(0,2);
        Run(w,875);
        w.SetAI(0,0);
        var data=w.Replay();
        if (File.Exists(path)) throw new InvalidOperationException("fixture exists");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using var zip = new System.IO.Compression.GZipStream(File.Create(path),System.IO.Compression.CompressionLevel.Optimal);
        JsonSerializer.Serialize(zip,data,JSON);
        Console.WriteLine($"Recorded {data.simulation} tick={data.tick} hash={data.hash} actions={data.actions.Length}");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Smoke(int steps)
    {
        Check(Catalog.Validate().Length == 0, Catalog.Validate());
        World w = new(Pair());
        w.DecisionLog = Console.WriteLine;
        for (int i = 0; i < steps && !w.Ended; ++i)
        {
            w.Step();
            if (i % 600 == 0) Print(w);
        }
        Print(w);
        Console.WriteLine($"winner={w.Winner} ended={w.Ended} hash={w.StateHash()}");
        var player = new ReplayPlayer(JsonSerializer.Deserialize<ReplayData>(JsonSerializer.Serialize(w.Replay(), JSON), JSON));
        while (player.Step()) { }
        Check(player.Verified, "replay mismatch");
        Console.WriteLine("Replay verified");
    }

    private static void Print(World w)
    {
        var v = w.View(-1);
        Console.WriteLine($"tick={v.tick} movement={w.Movement} damage={w.Damage} visible={v.entities.Length} actors={w.Count} deadlocks={w.Deadlocks} routes={w.RouteCells}");
        foreach (var p in v.players)
            Console.WriteLine($"{p.name} · units {p.units} · buildings {p.buildings} · credits {p.credits} +{p.gathered} -{p.spent} · energy {p.power}/{p.used} · kills {p.kills}");
    }

    private static void Bench(int steps, int scenario)
    {
        Console.WriteLine("units,buildings,scenario,steps,initialUnits,initialBuildings,finalUnits,finalBuildings,p50_ms,p95_ms,p99_ms,max_ms,gcBytes,movement,damage,gathered,produced,vision,routeCells,deadlocks,ai_ms,hash");
        World warm = World.Benchmark(250,50);
        for (int i = 0; i < 100; ++i) warm.Step();
        foreach (var n in new[] { 250,500,1000,2000 })
        for (int mode = 0; mode < 4; mode++)
        {
            if (scenario >= 0 && scenario != mode) continue;
            World w = World.Benchmark(n, n / 5, 42, mode);
            var v = w.View(-1);
            int born = v.players.Sum(p => p.units), initial = v.players.Sum(p => p.buildings);
            long[] ticks = new long[steps];
            long before = GC.GetAllocatedBytesForCurrentThread();
            int done = 0;
            while (!w.Ended && done < steps)
            {
                long start = Stopwatch.GetTimestamp();
                w.Step();
                ticks[done++] = Stopwatch.GetTimestamp() - start;
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Array.Sort(ticks, 0, done);
            double Measure(int percent) => ticks[(int)Math.Ceiling(done * (double)percent / 100) - 1] * 1000.0 / Stopwatch.Frequency;
            v = w.View(-1);
            Console.WriteLine($"{n},{n/5},{mode},{done},{born},{initial},{v.players.Sum(p => p.units)},{v.players.Sum(p => p.buildings)},{Measure(50):F4},{Measure(95):F4},{Measure(99):F4},{Measure(100):F4},{bytes},{w.Movement},{w.Damage},{v.players.Sum(p => p.gathered)},{v.players.Sum(p => p.produced)},{w.VisionUpdates},{w.RouteCells},{w.Deadlocks},{w.TimeAI * 1000.0 / Stopwatch.Frequency:F4},{w.StateHash()}");
        }
    }
}
