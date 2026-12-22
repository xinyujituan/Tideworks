using System.IO.Compression;
using System.Text.Json;
using Tide.Sim;

internal static partial class Program
{
    // Audit visible placement squares near the boundary of explored ground.
    // Test-only omniscient occupancy is the oracle, never input to a command.
    static MatchConfig FrontierConfig(int map)
    {
        int n=MapData.Capacities[map];
        return new MatchConfig{map=map,seed=42,credits=1200,
            seats=Enumerable.Range(0,n).Select(s=>new Seat{name="港口 "+s,team=s,faction=s%2}).ToArray()};
    }

    static int FrontierRisk(MapData map,Snapshot view,int cx,int cz,int radius)
    {
        // 0 complete view, 1 obscured margin over unsuitable terrain,
        // 2 at least one physically possible unseen footprint.
        int risk=0;
        for(int j=-radius-2;j<=radius+2;j++)
        for(int i=-radius-2;i<=radius+2;i++)
        {
            int x=cx+i,z=cz+j;
            if(!map.Inside(x,z)||view.fog[z*map.width+x]==2)continue;
            risk=1;
            int margin=Math.Max(Math.Abs(j),Math.Abs(i))-radius;
            if(margin<1)return 2;
            bool flat=true;
            for(int y=z-margin;y<=z+margin&&flat;y++)
            for(int k=x-margin;k<=x+margin;k++)
            {
                if(!map.Inside(k,y)||map.cells[y*map.width+k]!=TerrainKind.Ground){flat=false;break;}
            }
            if(flat)return 2;
        }
        return risk;
    }

    static void FrontierSurvey(string output)
    {
        Directory.CreateDirectory(output);
        int total=0,edge=0,riskSites=0,real=0;
        using var sites=new StreamWriter(Path.Combine(output,"opening.csv"));
        sites.WriteLine("map,seat,building,accepted,unseenMargin,possibleConflict,actualConflict");
        using var examples=new StreamWriter(Path.Combine(output,"overlaps.csv"));
        examples.WriteLine("map,seat,building,x,z,other,otherX,otherZ");
        for(int m=0;m<6;++m)
        {
            var cfg=FrontierConfig(m);
            var w=new World(cfg);
            var all=w.View(-1).entities;
            for(int seat=0;seat<cfg.seats.Length;seat++)
            {
                var view=w.View(seat);
                var home=view.entities.Single(e=>e.owner==seat&&e.kind==Kind.Core);
                foreach(var kind in new[]{Kind.Turbine,Kind.Yard,Kind.Beacon})
                {
                    int r=Catalog.Get(kind).size/2;
                    int ok=0,margin=0,possible=0,conflicts=0;
                    for(int z=(int)home.z-23;z<=home.z+23;z++)
                    for(int x=(int)home.x-23;x<=home.x+23;x++)
                    {
                        if(Rules.CanBuild(w.Map,view,kind,x,z)!="")continue;
                        ok++;
                        int risk=FrontierRisk(w.Map,view,x,z,r);
                        if(risk>0)margin++;
                        if(risk==2)possible++;
                        foreach(var other in all)
                        {
                            var d=Catalog.Get(other.kind);
                            if(d.air||Math.Abs(Rules.Snap(other.x)-x)>r+d.size/2||Math.Abs(Rules.Snap(other.z)-z)>r+d.size/2)continue;
                            examples.WriteLine($"{m},{seat},{kind},{x},{z},{other.kind},{other.x},{other.z}");
                            conflicts++;break;
                        }
                    }
                    sites.WriteLine($"{m},{seat},{kind},{ok},{margin},{possible},{conflicts}");
                    total+=ok;edge+=margin;riskSites+=possible;real+=conflicts;
                }
            }
        }
        Console.WriteLine($"opening accepted={total} partialMargin={edge} potential={riskSites} overlap={real}");
        ReachFrontier(output);
    }

    // Two human-controlled slots use the same public Move and Build commands as
    // a normal match. A beacon may extend a maximum of 23 cells from the core.
    static void ReachFrontier(string output)
    {
        int trials=0,commands=0;
        for(int m=0;m<6;m++)
        {
            var cfg=FrontierConfig(m);
            var template=new World(cfg);
            var homes=template.View(-1).entities.Where(e=>e.kind==Kind.Core).ToArray();
            foreach(var first in homes)
            foreach(var other in homes)
            {
                int x=(int)first.x,z=(int)first.z;
                int ddx=(int)other.x-x,ddz=(int)other.z-z;
                if(first.id==other.id||ddx!=0&&ddz!=0||Math.Abs(ddx)+Math.Abs(ddz)>48)continue;
                int dx=Math.Sign(ddx),dz=Math.Sign(ddz);
                foreach(int offset in new[]{1,-1,3,-3,5,-5})
                foreach(int ahead in new[]{6,5,7,8,9,10,11,12})
                {
                    int a=first.owner,b=other.owner;
                    int tx=x+ahead*dx-offset*dz,tz=z+ahead*dz+offset*dx;
                    int sx=(int)other.x-18*dx-offset*dz,sz=(int)other.z-18*dz+offset*dx;
                    if(!template.Map.Walkable(tx,tz)||!template.Map.Walkable(sx,sz))continue;
                    var w=new World(cfg);
                    int extensionX=(int)other.x-11*dx,extensionZ=(int)other.z-11*dz;
                    if(w.Submit(b,new Cmd{op=Op.Build,kind=Kind.Beacon,x=extensionX,z=extensionZ})!="")continue;
                    int scoutA=Find(w,a,Kind.Scout),scoutB=Find(w,b,Kind.Scout);
                    Send(w,new Cmd{op=Op.Move,seq=1,x=tx,z=tz,ids=new[]{scoutA}},a);
                    Send(w,new Cmd{op=Op.Move,seq=1,x=sx,z=sz,ids=new[]{scoutB}},b);
                    Run(w,150);
                    trials++;
                    var left=w.View(a);var right=w.View(b);
                    for(int advance=14;advance<=23;advance++)
                    for(int shift=-7;shift<=7;shift++)
                    {
                        int ax=x+advance*dx-shift*dz,az=z+advance*dz+shift*dx;
                        if(Rules.CanBuild(w.Map,left,Kind.Beacon,ax,az)!="")continue;
                        for(int j=-2;j<=2;j++)
                        for(int i=-2;i<=2;i++)
                        {
                            int bx=ax+i,bz=az+j;
                            if(!w.Map.Inside(bx,bz)||left.fog[bz*w.Map.width+bx]==2||
                               Rules.CanBuild(w.Map,right,Kind.Beacon,bx,bz)!="")continue;
                            commands++;
                            Send(w,new Cmd{op=Op.Build,kind=Kind.Beacon,x=bx,z=bz,seq=2},b);
                            int risk=FrontierRisk(w.Map,left,ax,az,1);
                            var reason=w.Submit(a,new Cmd{op=Op.Build,kind=Kind.Beacon,x=ax,z=az,seq=2});
                            int count=w.View(-1).entities.Count(e=>e.kind==Kind.Beacon);
                            var data=w.Replay();
                            var reader=new ReplayPlayer(data);
                            while(reader.Step()){}
                            Check(reader.Verified,"frontier replay mismatch");
                            var result=new {map=m,world=World.RulesVersion,trials,commands,beacons=count,overlap=count==3,risk,reason,extensionX,extensionZ,
                                first=new {seat=a,scout=scoutA,tx,tz,ax,az},other=new{seat=b,scout=scoutB,sx,sz,bx,bz},verified=reader.Verified};
                            string text=JsonSerializer.Serialize(result,JSON);
                            File.WriteAllText(Path.Combine(output,"frontier.json"),text);
                            using var zip=new GZipStream(File.Create(Path.Combine(output,"frontier.json.gz")),CompressionLevel.Optimal);
                            JsonSerializer.Serialize(zip,data,JSON);
                            Console.WriteLine(text);
                            return;
                        }
                    }
                }
            }
        }
        Console.WriteLine($"No command pair found in {trials} opening trials.");
    }
}
