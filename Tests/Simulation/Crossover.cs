using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using Tide.Sim;

internal static partial class Program
{
    // Hold map, seat, factions, opponent difficulty, styles and seed fixed
    // while changing only one controller. In every block each level and each
    // faction appears on both sides, with both identical and mixed opponents.
    private static void Crossover(string folder,int first,int rounds,int style)
    {
        if(first<0||first>10000||rounds<1||rounds>50||style<0||style>3)
            throw new ArgumentOutOfRangeException();
        Directory.CreateDirectory(folder);
        using var games=new StreamWriter(Path.Combine(folder,"games.csv")){AutoFlush=true};
        using var sides=new StreamWriter(Path.Combine(folder,"sides.csv")){AutoFlush=true};
        using var archive=new StreamWriter(Path.Combine(folder,"reversals.csv")){AutoFlush=true};
        games.WriteLine("game,round,map,seed,style,faction0,faction1,level0,level1,winner,ticks,idleTicks,orders,aiMs,hash,verified");
        sides.WriteLine("game,seat,faction,level,foe,foeLevel,score,income60,produced60,army60,research60,workers60,firstWaveTick,firstWaveSize,issued,focus,waves,withdrawals,air,trades,finalTech,finalIncome,spent,finalCredits,produced,kills,losses,maxSilentTicks");
        archive.WriteLine("map,seat,faction,foe,foeLevel,normalGame,hardGame,normalReplay,hardReplay");
        var saved=new bool[6,2];
        int game=0,pairs=0,improved=0,regressed=0,tied=0,archived=0;
        var timer=Stopwatch.StartNew();
        static int Rating(int winner,int seat)=>winner<0?1:winner==seat?2:0;
        string Save(ReplayData record,int ordinal)
        {
            var file="case-"+ordinal.ToString("0000")+".json.gz";
            using var output=File.Create(Path.Combine(folder,file));
            using var compressed=new GZipStream(output,CompressionLevel.Fastest);
            JsonSerializer.Serialize(compressed,record,JSON);
            return file;
        }
        for(int round=first;round<first+rounds;round++)
        for(int map=0;map<6;map++)
        {
            int seed=924611+map*743+round*120011;
            for(int a=0;a<2;a++)
            for(int b=0;b<2;b++)
            {
                var references=new ReplayData[2,2];
                var winners=new int[2,2];
                var rows=new int[2,2];
                for(int left=2;left<=3;left++)
                for(int right=2;right<=3;right++)
                {
                    var cfg=Pair(map,left,right,seed);
                    cfg.seats[0].faction=a;cfg.seats[1].faction=b;
                    cfg.seats[0].name="港口 0";cfg.seats[1].name="港口 1";
                    cfg.seats[0].style=cfg.seats[1].style=style;
                    var w=new World(cfg);
                    long movement=0,damage=0;
                    int produced=0,gathered=0,quiet=0,peak=0;
                    Snapshot minute=null;
                    while(!w.Ended)
                    {
                        w.Step();
                        if(w.Tick==60*World.Hz)minute=w.View(-1);
                        if(w.Tick%World.Hz!=0&&!w.Ended)continue;
                        int units=w.Produced,goods=w.Gathered;
                        if(movement==w.Movement&&damage==w.Damage&&produced==units&&gathered==goods)
                            quiet+=w.Tick%World.Hz==0?World.Hz:w.Tick%World.Hz;
                        else quiet=0;
                        peak=Math.Max(peak,quiet);
                        movement=w.Movement;damage=w.Damage;produced=units;gathered=goods;
                    }
                    var record=w.Replay();
                    var replay=new ReplayPlayer(record);
                    while(replay.Step()){}
                    game++;
                    if(!replay.Verified)
                    {
                        Save(record,game);
                        throw new InvalidDataException("Crossover replay mismatch at "+game);
                    }
                    references[left-2,right-2]=record;
                    winners[left-2,right-2]=w.Winner;
                    rows[left-2,right-2]=game;
                    games.WriteLine($"{game},{round},{map},{seed},{style},{a},{b},{left},{right},{w.Winner},{w.Tick},{peak},{record.actions.Length},{w.TimeAI*1000d/Stopwatch.Frequency:F4},{record.hash},{replay.Verified}");
                    var final=w.View(-1);
                    for(int s=0;s<2;s++)
                    {
                        var p=final.players[s];var other=final.players[1-s];
                        Check(p.credits==cfg.credits+p.gathered-p.spent&&p.credits>=0,"crossover ledger");
                        int income=-1,delivered=-1,army=-1,science=-1,boats=-1;
                        if(minute!=null)
                        {
                            income=minute.players[s].gathered;
                            delivered=minute.players[s].produced;
                            science=minute.players[s].tech;
                            boats=minute.entities.Count(e=>e.owner==s&&e.kind==Kind.Harvester);
                            army=minute.players[s].units-boats;
                        }
                        int firstWave=-1,size=0,attack=0,orders=0,waves=0,withdrawals=0,air=0,trades=0;
                        int home=s*w.Map.capacity/2;
                        int hx=w.Map.spawnX[home],hz=w.Map.spawnZ[home];
                        foreach(var action in record.actions)
                        {
                            if(action.seat!=s||action.cmd==null)continue;
                            var c=action.cmd;
                            orders++;
                            if(c.op==Op.Attack)attack++;
                            if(c.op==Op.Retreat)withdrawals++;
                            if(c.op==Op.Sell)trades++;
                            if(c.op==Op.Train&&Catalog.Get(c.kind).air)air++;
                            if(c.op!=Op.AttackMove||c.ids==null||c.ids.Length<3||
                                (c.x-hx)*(c.x-hx)+(c.z-hz)*(c.z-hz)<18*18)continue;
                            waves++;
                            if(firstWave<0){firstWave=action.tick;size=c.ids.Length;}
                        }
                        sides.WriteLine($"{game},{s},{p.faction},{p.ai},{other.faction},{other.ai},{Rating(w.Winner,s)/2d:F1},{income},{delivered},{army},{science},{boats},{firstWave},{size},{orders},{attack},{waves},{withdrawals},{air},{trades},{p.tech},{p.gathered},{p.spent},{p.credits},{p.produced},{p.kills},{p.losses},{w.MaxSilence(s)}");
                    }
                }
                for(int seat=0;seat<2;seat++)
                for(int opponent=0;opponent<2;opponent++)
                {
                    int x=seat==0?0:opponent,y=seat==1?0:opponent;
                    int u=seat==0?1:opponent,v=seat==1?1:opponent;
                    int delta=Rating(winners[u,v],seat)-Rating(winners[x,y],seat);
                    pairs++;
                    if(delta>0)improved++;
                    else if(delta==0)tied++;
                    else
                    {
                        regressed++;
                        int faction=seat==0?a:b;
                        if(saved[map,faction])continue;
                        saved[map,faction]=true;
                        string one=Save(references[x,y],rows[x,y]);
                        string two=Save(references[u,v],rows[u,v]);
                        archive.WriteLine($"{map},{seat},{faction},{(seat==0?b:a)},{opponent+2},{rows[x,y]},{rows[u,v]},{one},{two}");
                        archived++;
                    }
                }
            }
            Console.WriteLine($"round={round} map={map} verified={game} pairs={pairs} improved={improved} same={tied} regressed={regressed}");
        }
        var result=new{version=World.RulesVersion,first,rounds,style,game,pairs,improved,tied,regressed,archived,seconds=timer.Elapsed.TotalSeconds};
        File.WriteAllText(Path.Combine(folder,"summary.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
        Check(game==6*rounds*16&&pairs==game&&pairs==improved+tied+regressed,"missing crossover results");
    }
}
