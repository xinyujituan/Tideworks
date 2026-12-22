#if !TIDE_PUBLIC
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        void CheckMapAlerts(World world)
        {
            using var panel=new SeaChart(world.Map);
            var snapshot=world.View(0);
            int tick=snapshot.tick;
            SimEvent Hit(int x,int z,int ago=0,int owner=0)=>new SimEvent
                {kind=EventKind.Damaged,x=x,z=z,tick=tick-ago,owner=owner};
            snapshot.events=new[]{Hit(31,38,39),Hit(11,11,1),Hit(14,9),Hit(11,13),Hit(45,31),
                Hit(39,48,1,1),new SimEvent{kind=EventKind.Ping,x=11,z=13,owner=0,tick=tick}};
            panel.Update(snapshot,0,null,false,true);
            Check(panel.DamageZones==2&&panel.PingZones==1,"minimap clusters only fresh local damage and keeps allied ping");
            var first=panel.Image.GetPixels32();
            snapshot.events=new[]{Hit(11,13),Hit(45,31),snapshot.events[6]};
            panel.Update(snapshot,0,null,false,true);
            var second=panel.Image.GetPixels32();
            bool same=first.Length==second.Length;
            for(int i=0;i<first.Length&&same;i++)
                same=first[i].r==second[i].r&&first[i].g==second[i].g&&first[i].b==second[i].b;
            Check(same,"equivalent alert group produces identical pixels");
            snapshot.tick+=39;
            panel.Update(snapshot,0,null,true);
            Check(panel.DamageZones==0&&panel.PingZones==0,"minimap removes expired flashes");
        }
        // In this standalone-only check the opening uses ordinary seat vision.
        // Later photos deliberately use the same all-seeing view as a finished replay.
        IEnumerator Atlas()
        {
            string csv=Path.Combine(report,"atlas.csv");
            File.WriteAllText(csv,"map,photo,tick,seat,x,z,half,tideOpen,countdown,landmarks,draws,units,buildings\n");
            string geo=Path.Combine(report,"coast.csv");
            File.WriteAllText(geo,"map,mesh,vertices,triangles,badNormals,flat,walkable,bounds\n");
            int[] counts={0,2,1,4,4,4,0,0};
            Vector2[] focus={new Vector2(8,12),new Vector2(-7,7),new Vector2(0,0),
                new Vector2(-14,-13),new Vector2(-27,0),new Vector2(-32,-32),new Vector2(-3,-4),new Vector2(-12,-9)};
            for(int map=0;map<MapData.Names.Length;map++)
            {
                mapIndex=map;mode=map==4?2:map==5?4:map==Frontier.Id?3:0;
                showBench=false;
                Open(Page.Skirmish);
                var paper=Resources.Load<Texture2D>("Tide/Survey"+map);
                Check(paper&&paper.width==640&&paper.height==640,"terrain survey "+map);
                yield return Picture(map+"-plan",.076f);
                var cfg=new MatchConfig{map=map,seed=42,credits=1400,seats=new Seat[MapData.Capacities[map]]};
                for(int s=0;s<cfg.seats.Length;s++)
                    cfg.seats[s]=new Seat{team=s,faction=(map+s)%2,name="潮线 "+(s+1)};
                var b=new Battle(cfg);
                Begin(b);
                b.Paused=true;
                expires=0;
                var w=b.Simulation;
                var terrain=w.Map;
                var coast=Fleet.Coastline.Landmarks;
                int mid=terrain.width/2;
                var center=new Vector2(mid,mid);
                if(map==SnowTown.Id)
                    Check(Fleet.Coastline.Houses>=30&&Fleet.Coastline.StreetObjects>220,"winter town geometry and street furniture");
                if(map==Frontier.Id)
                {
                    Check(terrain.width==177&&cfg.seats.Length==8&&!terrain.tidal,"eight seat land map");
                    Check(Fleet.Coastline.Houses==48&&Fleet.Coastline.StreetObjects>=200,"garrison lots and verge meshes");
                    Check(Resources.Load<Shader>("Tide/FrontierRoad").isSupported,"street material supported");
                    int homes=0;
                    foreach(var entry in w.View(-1).entities)if(entry.kind==Kind.House&&entry.owner==-1)homes++;
                    Check(homes==48,"48 real, unclaimed buildings");
                    int fixtures=Array.FindAll(terrain.cells,c=>c==TerrainKind.Fixture).Length;
                    Check(fixtures==192&&fixtures==terrain.StreetSites.Length&&
                        Array.TrueForAll(terrain.StreetSites,p=>terrain.cells[p.z*terrain.width+p.x]==TerrainKind.Fixture)&&
                        Array.TrueForAll(terrain.cells,c=>c==TerrainKind.Ground||c==TerrainKind.Cliff||c==TerrainKind.Fixture),
                        "36 lamps and 156 trees share solid map tiles");
                }
                Check(coast.Count==counts[map],"coastal features "+map+" count="+coast.Count);
                foreach(var mesh in coast)
                {
                    var vertices=mesh.vertices;
                    var normals=mesh.normals;
                    var ix=mesh.triangles;
                    int bad=0,flat=0,land=0,invalid=0;
                    bool Route(V p)=>terrain.Walkable(Mathf.RoundToInt(p.x),Mathf.RoundToInt(p.z),true);
                    foreach(var p in vertices)
                    {
                        if(Route(p))land++;
                        if(float.IsInfinity(p.sqrMagnitude)||float.IsNaN(p.sqrMagnitude)||mesh.bounds.SqrDistance(p)>.000001f)invalid++;
                    }
                    foreach(var n in normals)if(!(Mathf.Abs(n.sqrMagnitude-1)<.004f))bad++;
                    for(int i=0;i<ix.Length;i+=3)
                    {
                        V p=vertices[ix[i]],q=vertices[ix[i+1]],r=vertices[ix[i+2]];
                        if(V.Cross(q-p,r-p).sqrMagnitude<1e-17f)flat++;
                        if(Route((p+q+r)/3)||Route((p+q)*.5f)||Route((q+r)*.5f)||Route((p+r)*.5f))land++;
                    }
                    Check(vertices.Length>0&&vertices.Length==normals.Length&&flat+land+bad+invalid==0,
                        mesh.name+" flat="+flat+" over route="+land+" normals="+bad+" invalid="+invalid);
                    File.AppendAllText(geo,$"{map},{mesh.name},{vertices.Length},{ix.Length/3},{bad},{flat},{land},{invalid}\n");
                }
                IEnumerator Frame(string tag,Vector2 at,float zoom,int step,int seat)
                {
                    while(w.Tick<step&&!w.Ended)w.Step();
                    w.FillNetworkView(seat,b.View);
                    Rig.Seek(at,true);
                    Rig.SetSize(zoom,true);
                    yield return null;
                    if(seat<0)Check(b.View.seat==-1&&b.View.fog[mid*terrain.width+mid]==2,"replay sight "+tag);
                    yield return Picture(map+"-"+tag,.164f);
                    File.AppendAllText(csv,FormattableString.Invariant(
                        $"{map},{tag},{w.Tick},{b.View.seat},{Rig.Center.x:F2},{Rig.Center.y:F2},{Rig.Size:F2},{b.View.tideOpen},{b.View.tideTicks},{coast.Count},{Fleet.WorldDraws},{Fleet.VisibleUnits},{Fleet.VisibleBuildings}\n"));
                }
                yield return Frame("home",Rig.Center,Rig.Size,20,0);
                Check(Fleet.VisibleBuildings>=2&&Fleet.VisibleUnits>=3,"base and escort "+terrain.name);
                if(map==0)CheckMapAlerts(w);
                ToggleHud();
                int seat=terrain.capacity==2?1:terrain.capacity==4?1:3;
                yield return Frame("far-base",new Vector2(terrain.spawnX[seat],terrain.spawnZ[seat]),8.86f,39,-1);
                yield return Frame("feature",map==0?focus[map]:center+focus[map],map==2?9.16f:6.39f,48,-1);
                ToggleHud();
                if(terrain.tidal)
                {
                    var channel=map==1?center:map==3?center+new Vector2(-14,0):center+new Vector2(-32,0);
                    yield return Frame("ebb",channel,8.33f,931,-1);
                    Check(b.View.tideOpen&&b.View.tideTicks>200,"opened "+map);
                    yield return Frame("warn",channel,8.33f,1421,-1);
                    Check(b.View.tideOpen&&b.View.tideTicks==179,"warning phase "+map);
                    yield return Frame("closed",channel,8.33f,1603,-1);
                    Check(!b.View.tideOpen&&b.View.tideTicks==897,"closed "+map);
                }
                RetireSave();
                Port();
                yield return null;
            }
            yield return LineChecks();
            yield return InspectArmoury();
        }
    }
}
#endif
