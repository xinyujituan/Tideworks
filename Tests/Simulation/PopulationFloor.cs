using Tide.Sim;
using System.Diagnostics;
using System.Text.Json;

internal static partial class Program
{
    // Accelerated same-input supply check. Only a rendered build can verify
    // visibility after camera, viewport and render-layer culling.
    static void PopulationFloor(string directory,int target,int steps)
    {
        Directory.CreateDirectory(directory);
        var timer=Stopwatch.StartNew();
        var w=World.Benchmark(target,target/5,42,0);
        w.MaintainBenchmark=true;
        int min=target,max=target,minB=target/5,maxB=target/5,under=0,firstMinimum=0,minuteMin=target,minuteMax=target;
        long total=0;
        var samples=new SortedDictionary<int,int>();
        using var stream=new StreamWriter(Path.Combine(directory,"minutes.csv")){AutoFlush=true};
        stream.WriteLine("tick,units,buildings,minimum,maximum,minAll,under1000,damage,movement,produced,gathered,vision,reinforcements,hash");
        for(int i=1;i<=steps;i++)
        {
            w.Step();
            Check(w.Tick==i,"benchmark ended early");
            int units=w.LivingUnits,buildings=w.LivingBuildings;
            if(units<min){min=units;firstMinimum=i;}
            if(units<1000)under++;
            total+=units;
            samples[units]=samples.GetValueOrDefault(units)+1;
            minuteMin=Math.Min(minuteMin,units);minuteMax=Math.Max(minuteMax,units);
            max=Math.Max(max,units);
            minB=Math.Min(minB,buildings);maxB=Math.Max(maxB,buildings);
            if(i%(60*World.Hz)==0||i==steps)
            {
                stream.WriteLine($"{i},{units},{buildings},{minuteMin},{minuteMax},{min},{under},{w.Damage},{w.Movement},{w.Produced},{w.Gathered},{w.VisionUpdates},{w.BenchmarkReinforcements},{w.StateHash()}");
                minuteMin=int.MaxValue;minuteMax=0;
            }
            if(i%(300*World.Hz)==0)
                Console.WriteLine($"step={i} min={min} first={firstMinimum} under1000={under} elapsed={timer.Elapsed.TotalSeconds:F2}");
        }
        string json=JsonSerializer.Serialize(new{version=World.RulesVersion,target,steps,seed=42,scenario=0,
            simulatedSeconds=steps/(double)World.Hz,elapsedSeconds=timer.Elapsed.TotalSeconds,
            min,max,average=total/(double)steps,firstMinimum,minB,maxB,under1000=under,
            w.Damage,w.Movement,w.VisionUpdates,w.Produced,w.Gathered,w.BenchmarkReinforcements,
            w.BenchmarkRebuilds,w.BenchmarkOreRefills,w.Deadlocks,hash=w.StateHash(),samples,
            scope="Every simulation step, maintained roster. No renderer, not proof of displayed counts."},
            new JsonSerializerOptions{WriteIndented=true});
        File.WriteAllText(Path.Combine(directory,"summary.json"),json);
        Console.WriteLine($"steps={steps} min={min} max={max} mean={total/(double)steps:F2} buildings={minB}..{maxB} under1000={under} produced={w.Produced} damage={w.Damage} hash={w.StateHash()}");
    }
}
