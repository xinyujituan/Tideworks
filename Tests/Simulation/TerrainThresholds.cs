using Tide.Sim;

internal static partial class Program
{
    private static void TerrainThresholdTest()
    {
        // A construction command may occupy a previously valid destination
        // while a squad is still en route. A queued follow-up must survive.
        var w=Open(0);
        int scout=Find(w,0,Kind.Scout);
        Send(w,new Cmd{op=Op.Move,ids=new[]{scout},x=16,z=10});
        Send(w,new Cmd{op=Op.Move,ids=new[]{scout},x=22,z=20,append=true});
        Send(w,new Cmd{op=Op.Build,kind=Kind.Turbine,x=16,z=10});
        for(int i=0;i<200;i++)
        {
            w.Step();
            var a=w.Get(scout);
            Check(Math.Abs(a.cx-16)>1||Math.Abs(a.cz-10)>1,"walked inside a new building");
        }
        var end=w.Get(scout);
        Check(end.idle&&end.cx==22&&end.cz==20,"follow-up lost after target footprint changed");
        Deny(w,new Cmd{op=Op.Move,ids=new[]{scout},x=float.PositiveInfinity,z=15});
        Deny(w,new Cmd{op=Op.Move,ids=new[]{scout},x=-0.1f,z=15});

        // A purpose-built disconnected harbour proves that failure of the
        // first waypoint releases the rest of the route for ground units.
        w=Open(5);
        for(int z=0;z<w.Map.height;++z)w.Map.cells[z*w.Map.width+64]=TerrainKind.Water;
        var land=w.Spawn(0,Kind.Guard,47,64);
        var air=w.Spawn(0,Kind.Wisp,47,64);
        Send(w,new Cmd{op=Op.Move,ids=new[]{land.id},x=80,z=64});
        Send(w,new Cmd{op=Op.Move,ids=new[]{land.id},x=54,z=64,append=true});
        Send(w,new Cmd{op=Op.Move,ids=new[]{air.id},x=80,z=64});
        Run(w,240);
        Check(w.Deadlocks>0&&land.idle&&land.cx==54,"impossible waypoint remained active");
        Check(air.idle&&air.cx==80,"air movement blocked by ground layer");
        Check(w.Map.Walkable(land.cx,land.cz),"ground unit left walkable area");
    }

    private static void TidalCohortsTest()
    {
        foreach(int map in new[]{1,3,5})
        {
            var w=Open(map);
            int width=w.Map.width;
            Run(w,899);
            Check(!w.TideOpen&&w.TideTicks==1,"high tide duration");
            w.Step();
            Check(w.TideOpen&&w.TideTicks==700,"opening threshold");
            Run(w,500);
            Check(w.View(0).events.Single(e=>e.kind==EventKind.TideWarning).tick==1400,"missing ten second warning");
            Run(w,199);
            var cells=Enumerable.Range(0,w.Map.cells.Length).Where(k=>w.Map.cells[k]==TerrainKind.Tide)
                .OrderBy(k=>Math.Abs(k%width-width/2)+Math.Abs(k/width-width/2)).Take(32).ToArray();
            Check(cells.Length==32,"insufficient tidal test area");
            var passengers=cells.Select(k=>w.Spawn(0,Kind.Guard,k%width,k/width)).ToArray();
            var flyer=w.Spawn(0,Kind.Wisp,cells[0]%width,cells[0]/width);
            Send(w,new Cmd{op=Op.Move,ids=passengers.Select(a=>a.id).ToArray(),x=18,z=19});
            w.Step();
            Check(w.Tick==1600&&!w.TideOpen&&w.TideTicks==900,"closing threshold");
            Check(passengers.All(a=>a.alive&&a.hp==a.d.hp&&w.Map.Walkable(a.cx,a.cz)),"unsafe evacuation");
            Check(passengers.Select(a=>a.cz*width+a.cx).Distinct().Count()==passengers.Length,"evacuation overlap");
            Check(flyer.cz*width+flyer.cx==cells[0],"airborne unit was evacuated");
            Check(w.View(1).events.Any(e=>e.kind==EventKind.TideChanged),"other team missed tide change");
            int count=0;
            while(count++<820&&passengers.Any(a=>!a.idle))
            {
                w.Step();
                foreach(var a in passengers)Check(w.Map.Walkable(a.cx,a.cz,w.TideOpen),"re-entered submerged route");
            }
            int arrived=passengers.Count(a=>a.idle&&Math.Abs(a.cx-18)<=6&&Math.Abs(a.cz-19)<=6);
            Console.WriteLine($"Tidal evacuation map={map} reached={arrived}/32 steps={count} routingFailures={w.Deadlocks}");
            Check(arrived==passengers.Length,"evacuated cohort failed to resume movement");
        }
    }
}
