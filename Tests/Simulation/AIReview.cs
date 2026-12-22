using Tide.Sim;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

internal static partial class Program
{
    // Replay commands against the precise pre-command view. The audit observes
    // both sides offline, but the controller can only act on its own public data.
    private static void AIBudgetTest()
    {
        var cfg=new MatchConfig{
            map=4,seed=7519,timeLimit=270,credits=1400,
            seats=Enumerable.Range(0,8).Select(i=>new Seat{
                team=i%2,ai=1+(i%3),faction=(i/2)%2,style=i%4,name="编队 "+i
            }).ToArray()
        };
        var world=new World(cfg);
        int lines=0,changes=0;
        world.DecisionLog=message=>
        {
            lines++;
            if(message.Contains("可见敌军"))changes++;
        };
        Run(world,270*World.Hz);
        var record=world.Replay();
        Check(record.actions.Length>50&&lines>=record.actions.Length&&changes>0,"AI log did not expose reasons");
        var counts=new int[8];
        var last=Enumerable.Repeat(-2000,8).ToArray();
        var verifier=new World(cfg,record.simulation);
        verifier.BeginReplay();
        int burst=0,focus=0,largest=0,retreats=0;
        foreach(var step in record.actions.GroupBy(a=>a.tick))
        {
            while(verifier.Tick<step.Key&&!verifier.Ended)verifier.Step();
            Check(verifier.Tick==step.Key,"AI command beyond the last simulation tick");
            int index=step.First().seat;
            int level=cfg.seats[index].ai;
            Check(step.All(a=>a.seat==index),"more than one seat planned in the same step");
            int minimum=level==1?54:level==2?24:15;
            Check(step.Key-last[index]>=minimum,"AI planner ran faster than its reaction interval");
            last[index]=step.Key;
            burst=step.Count();
            largest=Math.Max(largest,burst);
            counts[index]+=burst;
            Check(burst<=level+1,"per-decision command allowance exceeded");
            foreach(var a in step)
            {
                var view=verifier.View(index);
                var command=a.cmd;
                Check(command!=null&&command.tick==step.Key,"missing AI command timestamp");
                if(command.ids!=null)
                    foreach(int id in command.ids)
                    {
                        var actor=view.Find(id);
                        Check(actor.id!=0&&actor.owner==index,"AI selected a hidden or foreign entity");
                    }
                if(command.op is Op.Attack or Op.Harvest or Op.Follow)
                {
                    var target=view.Find(command.target);
                    Check(target.id!=0&&view.fog[Rules.Snap(target.z)*verifier.Map.width+Rules.Snap(target.x)]==2,
                        "AI directly targeted a hidden object");
                    if(command.op==Op.Attack)focus++;
                }
                if(command.op==Op.Retreat)retreats++;
                verifier.Play(a);
                var p=verifier.View(index).players[index];
                Check(p.credits==cfg.credits+p.gathered-p.spent&&p.credits>=0,"AI resource conservation after order");
            }
        }
        Run(verifier,record.tick-verifier.Tick);
        Check(verifier.StateHash()==record.hash&&counts.All(n=>n>=2),"AI fairness replay mismatch");
        Console.WriteLine($"8 planners commands={record.actions.Length} decisions={world.StepsAI} peakBurst={largest} focus={focus} retreats={retreats} strategyChanges={changes} minimumOrders={counts.Min()}");
    }

    private static void HiddenEconomyTest()
    {
        foreach(int level in new[]{1,2,3})
        {
            var left=Open(5,level,0,1300);
            var right=Open(5,level,0,1300);
            var view=left.View(1);
            var core=view.entities.Single(e=>e.owner==1&&e.kind==Kind.Core);
            bool placed=false;
            for(int z=-10;z<=10&&!placed;z++)
            for(int x=-10;x<=10&&!placed;x++)
            {
                var cx=core.x+x;var cz=core.z+z;
                if(Rules.CanBuild(left.Map,view,Kind.Relay,cx,cz)!=""||Rules.CanBuild(left.Map,view,Kind.Depot,cx,cz)!="")continue;
                Send(left,new Cmd{op=Op.Build,kind=Kind.Relay,x=cx,z=cz},1);
                Send(right,new Cmd{op=Op.Build,kind=Kind.Depot,x=cx,z=cz},1);
                placed=true;
            }
            Check(placed,"missing hidden build site");
            for(int i=0;i<260;++i)
            {
                left.Step();right.Step();
                if(i%20!=19)continue;
                var a=left.View(0);var b=right.View(0);
                Check(!a.entities.Any(e=>e.owner==1)&&!b.entities.Any(e=>e.owner==1),"hidden economy experiment observed its opponent");
                Check(FrameCodec.Encode(a).SequenceEqual(FrameCodec.Encode(b)),"unobserved economy affected the public frame");
            }
            var first=left.Replay();var second=right.Replay();
            Check(first.hash!=second.hash,"hidden economy experiment did not change the underlying world");
            Check(JsonSerializer.Serialize(first.actions.Where(a=>a.seat==0),JSON)==
                  JsonSerializer.Serialize(second.actions.Where(a=>a.seat==0),JSON),"AI reacted to undiscovered economy");
            foreach(var data in new[]{first,second})
            {
                var player=new ReplayPlayer(data);
                while(player.Step()){}
                Check(player.Verified,"hidden economy replay mismatch");
            }
        }
    }

    // Head-to-head comparisons use the exact seed, faction, side swaps and
    // timer from the full league. Training and held-out rounds can be separated.
    private static (int won,int lost,int draws,double seconds) Duels(string output,int firstRound,int rounds,
        int style=0,bool replay=true,int maxGames=0)
    {
        if(firstRound<0||firstRound>10000||rounds is <1 or >50||style is <0 or >3)throw new ArgumentOutOfRangeException();
        Directory.CreateDirectory(output);
        var started=Stopwatch.StartNew();
        using var games=new StreamWriter(Path.Combine(output,"duels.csv")){AutoFlush=true};
        using var plans=new StreamWriter(Path.Combine(output,"activity.csv"));
        using var roster=new StreamWriter(Path.Combine(output,"unit-use.csv"));
        roster.WriteLine(DuelManifest.Header);
        games.WriteLine("game,round,map,seed,hardFaction,hardSeat,style,winner,hardWon,ticks,damage,aiMs,hash,verified");
        plans.WriteLine("game,level,faction,seat,won,credits,gathered,spent,produced,kills,losses,firstWaveSec,firstWaveSize,attacks,defences,retreats,focusOrders,coreFocus,workers,guards,lancers,menders,heavy,area,air,support,spires,workshops,yards,labs,research,firstResearchSec,maxSilenceSec");
        int game=0,won=0,lost=0,draws=0;
        int[] failureSaved=new int[6];
        for(int round=firstRound;round<firstRound+rounds;round++)
        for(int map=0;map<6;map++)
        for(int hardFaction=0;hardFaction<=1;hardFaction++)
        for(int swap=0;swap<2;swap++)
        {
            if(maxGames>0&&game>=maxGames)continue;
            int gray=hardFaction==0?3:2,wind=5-gray;
            int seed=13921+map*101+gray*13+wind*3+round*104729;
            var config=Pair(map,gray,wind,seed);
            if(swap==1)Array.Reverse(config.seats);
            foreach(var seat in config.seats)seat.style=style;
            var world=new World(config);
            var view=world.View(-1);
            var homes=Enumerable.Range(0,2).Select(s=>view.entities.Single(e=>e.owner==s&&e.kind==Kind.Core)).ToArray();
            int hardSeat=Array.FindIndex(config.seats,s=>s.ai==3);
            Run(world,config.timeLimit*World.Hz);
            var final=world.View(-1);
            var data=world.Replay();
            bool verified=false;
            DuelManifest manifest;
            if(replay)
            {
                var verifier=new ReplayPlayer(data);
                manifest=new DuelManifest(verifier.World);
                while(verifier.Step())manifest.Read(verifier.World);
                verified=verifier.Verified;
            }
            else manifest=new DuelManifest(world);
            bool success=world.Winner==hardFaction;
            if(success)won++;else if(world.Winner<0)draws++;else lost++;
            game++;
            games.WriteLine($"{game},{round},{map},{seed},{hardFaction},{hardSeat},{style},{world.Winner},{success},{world.Tick},{world.Damage},{world.TimeAI*1000d/Stopwatch.Frequency:F4},{data.hash},{(replay?verified.ToString():"skipped")}");
            for(int s=0;s<2;s++)
            {
                var p=final.players[s];
                var home=homes[s];var foe=homes[1-s];
                var orders=data.actions.Where(a=>a.seat==s&&a.cmd!=null).ToArray();
                var builds=new int[(int)Kind.Barracks+1];
                var trained=new int[builds.Length];
                int first=-1,initial=0,assault=0,defence=0,withdraw=0,focus=0,coreFocus=0,researchDue=-1,tech=0;
                foreach(var row in orders)
                {
                    var c=row.cmd;
                    switch(c.op)
                    {
                        case Op.AttackMove:
                            if((c.x-home.x)*(c.x-home.x)+(c.z-home.z)*(c.z-home.z)<17*17)defence++;
                            else
                            {
                                if(first<0){first=row.tick;initial=c.ids.Length;}
                                assault++;
                            }
                            break;
                        case Op.Retreat: withdraw++; break;
                        case Op.Attack: if(c.target==foe.id)coreFocus++;else focus++; break;
                        case Op.Build: builds[(int)c.kind]++; break;
                        case Op.Train: trained[(int)c.kind]++; break;
                        case Op.Research: if(researchDue<0)researchDue=row.tick;tech=c.index; break;
                    }
                }
                int airborne=trained[(int)Kind.Glider]+trained[(int)Kind.Tempest]+trained[(int)Kind.Wisp];
                int support=trained[(int)Kind.Weaver]+trained[(int)Kind.Rook];
                manifest.Write(roster,game,s,p,trained,verified);
                plans.WriteLine($"{game},{p.ai},{p.faction},{s},{world.Winner==p.faction},{p.credits},{p.gathered},{p.spent},{p.produced},{p.kills},{p.losses},{(first<0?-1:first/20d):F2},{initial},{assault},{defence},{withdraw},{focus},{coreFocus},{trained[(int)Kind.Harvester]},{trained[(int)Kind.Guard]},{trained[(int)Kind.Lancer]},{trained[(int)Kind.Mender]},{trained[(int)Kind.Bastion]},{trained[(int)Kind.Surge]},{airborne},{support},{builds[(int)Kind.Spire]},{builds[(int)Kind.Workshop]},{builds[(int)Kind.Yard]},{builds[(int)Kind.Lab]},{tech},{(researchDue<0?-1:researchDue/20d):F2},{world.MaxSilence(s)/20d:F2}");
                Check(p.credits==config.credits+p.gathered-p.spent&&p.credits>=0,"AI duel budget mismatch");
            }
            if(replay&&(world.Winner<0||!verified||!success&&failureSaved[map]++<2))
            {
                using var zip=new GZipStream(File.Create(Path.Combine(output,$"game-{game:D3}.json.gz")),CompressionLevel.Fastest);
                JsonSerializer.Serialize(zip,data,JSON);
            }
            Check(!replay||verified,"AI duel replay mismatch");
            if(game%24==0)Console.WriteLine($"round={round} games={game} hardWins={won} losses={lost} draws={draws} elapsed={started.Elapsed.TotalSeconds:F1}s");
        }
        return (won,lost,draws,started.Elapsed.TotalSeconds);
    }
}
