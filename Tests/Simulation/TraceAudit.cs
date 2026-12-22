using System.IO.Compression;
using System.Text.Json;
using Tide.Sim;

internal static partial class Program
{
    private sealed record TraceLine(int tick,int seat,string stance,string text);

    // This offline report needs an already completed AI-versus-AI fixture.
    // It never attaches to a running game. Exact command equality is required
    // before assigning newly generated explanations to recorded actions.
    private static void TraceAudit(string file,string output)
    {
        using var stream=new GZipStream(File.OpenRead(file),CompressionMode.Decompress);
        var data=JsonSerializer.Deserialize<ReplayData>(stream,JSON);
        Check(data.simulation==World.RulesVersion,"choose a replay from the current controller build");
        Check(data.config.seats.All(s=>s.ai>0)&&data.actions.All(a=>a.level<0&&a.cmd!=null),"pure AI replay required");
        var historical=new ReplayPlayer(data);
        while(historical.Step()){}
        Check(historical.Verified&&historical.World.Ended,"need a verified, completed match");
        var reproduce=new World(data.config);
        var lines=new List<TraceLine>();
        reproduce.DecisionLog=message=>
        {
            int first=message.IndexOf(']')+2;
            int end=message.IndexOf(' ',first);
            if(first<2||end<first||!int.TryParse(message.AsSpan(first,end-first),out int seat))return;
            lines.Add(new TraceLine(reproduce.Tick,seat,reproduce.Strategy(seat),message));
        };
        Run(reproduce,data.tick);
        var repeated=reproduce.Replay();
        Check(reproduce.Ended&&data.hash==repeated.hash&&
            JsonSerializer.Serialize(data.actions,JSON)==JsonSerializer.Serialize(repeated.actions,JSON),
            "current decisions differ from this recording, refusing to infer old strategy");
        Directory.CreateDirectory(output);
        File.WriteAllLines(Path.Combine(output,"decisions.log"),lines.Select(l=>l.text));
        using var csv=new StreamWriter(Path.Combine(output,"commands.csv"));
        csv.WriteLine("tick,seat,stance,op,kind,selected,target,targetKind,x,z,beforeCredits,beforePower,beforeUnits,visibleEnemies,visibleAir,visibleHeavy,visibleNearHome");
        var w=new World(data.config,data.simulation);
        w.BeginReplay();
        var commands=new List<object>();
        var seats=data.config.seats;
        int n=seats.Length;
        var roots=w.View(-1).entities.Where(e=>e.kind==Kind.Core).OrderBy(e=>e.owner).ToArray();
        var snapshots=Enumerable.Range(0,n).Select(_=>new List<object>()).ToArray();
        int interval=Math.Max(1,(int)Math.Ceiling(data.tick/(World.Hz*360.0)))*World.Hz;
        int index=0,line=0;
        while(true)
        {
            while(index<data.actions.Length&&data.actions[index].tick==w.Tick)
            {
                var a=data.actions[index++];
                int s=a.seat;
                var view=w.View(s);
                var me=view.players[s];
                var cmd=a.cmd;
                var found=view.Find(cmd.target);
                Check(cmd.target==0||found.id==cmd.target,"explicit target absent in pre-command view");
                if(cmd.ids!=null)foreach(int id in cmd.ids)
                    Check(view.Find(id).id==id&&view.Find(id).owner==s,"unit absent in pre-command view");
                var hostile=view.entities.Where(e=>e.owner>=0&&view.players[e.owner].team!=me.team&&!Catalog.Get(e.kind).building).ToArray();
                int air=hostile.Count(e=>Catalog.Get(e.kind).air);
                int heavy=hostile.Count(e=>e.kind is Kind.Bastion or Kind.Rook);
                int near=hostile.Count(e=>{
                    int dx=Rules.Snap(e.x)-Rules.Snap(roots[s].x),dz=Rules.Snap(e.z)-Rules.Snap(roots[s].z);
                    return dx*dx+dz*dz<17*17&&Catalog.Get(e.kind).damage>0;
                });
                string suffix=" → "+cmd.op+" "+cmd.kind;
                while(line<lines.Count&&!lines[line].text.EndsWith(suffix,StringComparison.Ordinal))line++;
                Check(line<lines.Count&&lines[line].seat==s&&lines[line].tick==w.Tick,"command log association failed");
                var reason=lines[line++];
                int count=cmd.ids?.Length??0;
                int reserve=me.power-me.used;
                string name=cmd.kind==Kind.None?"":Catalog.Get(cmd.kind,me.faction).name;
                string targetName=found.id==0?"":Catalog.Get(found.kind,found.owner>=0?view.players[found.owner].faction:0).name;
                var text=reason.text.Substring(reason.text.IndexOf(" · ",StringComparison.Ordinal)+3);
                text=text.Substring(0,text.Length-suffix.Length);
                csv.WriteLine($"{w.Tick},{s},{reason.stance},{cmd.op},{cmd.kind},{count},{cmd.target},{found.kind},{cmd.x},{cmd.z},{me.credits},{reserve},{me.units},{hostile.Length},{air},{heavy},{near}");
                commands.Add(new {tick=w.Tick,seat=s,stance=reason.stance,op=cmd.op.ToString(),name,count,target=cmd.target,targetName,
                    x=cmd.x,z=cmd.z,credits=me.credits,reserve,units=me.units,visible=hostile.Length,air,heavy,near,text});
                w.Play(a);
            }
            if(w.Tick%interval==0||w.Tick==data.tick)
            {
                for(int seat=0;seat<n;seat++)
                {
                    var v=w.View(seat);
                    var p=v.players[seat];
                    var fog=new List<int>();
                    for(int i=0;i<v.fog.Length;)
                    {
                        int j=i+1;
                        while(j<v.fog.Length&&v.fog[j]==v.fog[i])j++;
                        fog.Add(((j-i)<<2)|v.fog[i]);i=j;
                    }
                    var actors=new int[v.EntityCount*8];
                    int k=0;
                    foreach(var e in v.entities)
                    {
                        actors[k++]=e.id;actors[k++]=e.owner;actors[k++]=(int)e.kind;
                        actors[k++]=(int)Math.Round(e.x*128);actors[k++]=(int)Math.Round(e.z*128);
                        actors[k++]=Catalog.Get(e.kind).size;
                        actors[k++]=100*e.hp/Math.Max(1,e.maxHp);
                        actors[k++]=e.progress/10;
                    }
                    snapshots[seat].Add(new {tick=w.Tick,fog,actors,tide=v.tideOpen,p.credits,p.units,p.buildings,p.kills,p.losses,
                        p.gathered,p.produced,p.tech,reserve=p.power-p.used});
                }
            }
            if(w.Tick==data.tick)break;
            Check(!w.Ended,"premature termination while assembling trace");
            w.Step();
        }
        Check(index==data.actions.Length&&w.StateHash()==data.hash&&w.Ended,"inconsistent replay chronology");
        var payload=new{version=data.simulation,ticks=data.tick,hz=World.Hz,hash=data.hash,map=data.config.map,mapName=MapData.Names[data.config.map],
            seed=data.config.seed,winner=w.Winner,interval,w=w.Map.width,h=w.Map.height,tiles=w.Map.cells,seats,snapshots,commands,
            changes=lines.Where(x=>x.text.Contains("可见敌军")||x.text.Contains("连续受挫"))};
        string template=Path.Combine(AppContext.BaseDirectory,"TraceTemplate.html");
        if(!File.Exists(template))template=Path.Combine("Tests","Simulation","TraceTemplate.html");
        string html=File.ReadAllText(template).Replace("@@TRACE@@",JsonSerializer.Serialize(payload,JSON));
        File.WriteAllText(Path.Combine(output,"index.html"),html);
        Console.WriteLine($"trace verified rawActions={index} reproducedLogLines={lines.Count} samples={snapshots.Sum(s=>s.Count)} hash={w.StateHash()} htmlBytes={new FileInfo(Path.Combine(output,"index.html")).Length}");
    }
}
