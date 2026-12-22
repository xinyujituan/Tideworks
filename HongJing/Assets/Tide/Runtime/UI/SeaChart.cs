using System;
using UnityEngine;
using Tide.Sim;
using static Tide.Client.Palette;
using Object=UnityEngine.Object;
namespace Tide.Client
{
    internal sealed class SeaChart:IDisposable
    {
        public readonly Texture2D Image;
        readonly MapData map;
        readonly int size;
        readonly Color32[] pixels;
        readonly Color32[] backdrop;
        // Cache only immutable ground and its three fog shades. All mobile
        // and building markers are drawn afresh from the filtered snapshot.
        const byte Road=(byte)TerrainKind.Fixture+1, Industry=Road+1, Field=Industry+1,
                   Closed=Field+1, Warning=Closed+1;
        static readonly Color32[] groundColors=BuildColors();
        readonly byte[] ground,painted;
        static Color32[] BuildColors()
        {
            var colors=new Color32[3*(Warning+1)];
            for(int key=0;key<=Warning;key++)
            {
                Color c=key switch
                {
                    Road=>C(0x8fa599),Industry=>C(0x655d54),Field=>C(0x44584d),
                    Closed=>Terrain(TerrainKind.Tide,false),Warning=>Danger,
                    _=>Terrain((TerrainKind)key,true)
                };
                colors[key*3]=Color.Lerp(Ink,c,.19f);
                colors[key*3+1]=Color.Lerp(Ink,c,.54f);
                colors[key*3+2]=c;
            }
            return colors;
        }
        // Fixed scratch space. Alerts are read only from the seat's filtered
        // event stream. A nearby burst cannot erase an ally's manual ping.
        readonly Vector3[] danger=new Vector3[16],pings=new Vector3[8];
        public int DamageZones { get; private set; }
        public int PingZones { get; private set; }
        int previousSeat=int.MinValue;
        bool lastAccessible;
        float lastTime;
        int lastTick=-10;
        bool lastOpen, offline;
        Vector2 position;
        float radius;

        public SeaChart(MapData map)
        {
            this.map=map;
            size=map.width*2;
            Image=new Texture2D(size,size,TextureFormat.RGBA32,false){name="航图 · "+map.name,wrapMode=TextureWrapMode.Clamp};
            pixels=new Color32[size*size];backdrop=new Color32[size*size];
            ground=new byte[map.cells.Length];
            painted=new byte[ground.Length];
            for(int i=0;i<ground.Length;i++)
            {
                var kind=map.cells[i];
                if(map.id==Frontier.Id && kind==TerrainKind.Ground)
                {
                    int x=i%map.width,z=i/map.width;
                    ground[i]=Frontier.Road(x,z)?Road:Frontier.Industrial(x,z)?Industry:Field;
                }
                else ground[i]=(byte)kind;
            }
        }
        void PaintGround(Snapshot s,bool open,bool alert)
        {
            var fog=s?.fog;
            if(s!=null && (fog==null || fog.Length<ground.Length))throw new InvalidOperationException("Incomplete minimap visibility");
            byte tide=alert?Warning:open?(byte)TerrainKind.Tide:Closed;
            int i=0;
            for(int z=0;z<map.height;z++)
            {
                int k=z*size*2;
                for(int x=0;x<map.width;x++,i++,k+=2)
                {
                    int key=ground[i]==(byte)TerrainKind.Tide?tide:ground[i];
                    if((key==(byte)TerrainKind.Cliff||key==(byte)TerrainKind.Fixture)&&Demolition.Cleared(s,i))
                        key=map.id==Frontier.Id?Field:(byte)TerrainKind.Ground;
                    int visibility=fog==null?2:fog[i];
                    int shade=key*3+(visibility==2?2:visibility==0?0:1);
                    // Zero is the never-painted sentinel. Cache shade, not
                    // snapshot identity: the network may reuse the fog buffer.
                    if(painted[i]==shade+1)continue;
                    painted[i]=(byte)(shade+1);
                    backdrop[k]=backdrop[k+1]=backdrop[k+size]=backdrop[k+1+size]=groundColors[shade];
                }
            }
        }
        void Plot(int x,int y,Color32 c){if(x>=0&&x<size&&y>=0&&y<size)pixels[y*size+x]=c;}
        void Place(Vector2 p,int r,Color32 color,bool diamond)
        {
            int x=Mathf.RoundToInt(p.x),y=Mathf.RoundToInt(p.y);
            for(int j=-r;j<=r;++j)for(int i=-r;i<=r;++i)
                if(!diamond || Mathf.Abs(i)+Mathf.Abs(j)<=r)Plot(x+i,y+j,color);
        }
        void Line(Vector2 a,Vector2 b,Color32 c)
        {
            int n=Mathf.CeilToInt(Vector2.Distance(a,b));
            for(int i=0;i<n;i++)
            {
                var p=Vector2.Lerp(a,b,(float)i/n);Plot((int)p.x,(int)p.y,c);
            }
        }
        static int Mark(Vector3[] groups,int count,SimEvent e,float spacing)
        {
            for(int i=0;i<count;i++)
            {
                var v=groups[i];
                float dx=v.x-e.x,dz=v.y-e.z;
                if(dx*dx+dz*dz<spacing*spacing)return count;
            }
            if(count==groups.Length)return count;
            groups[count]=new Vector3(e.x,e.z,e.tick);
            return count+1;
        }
        void Rings(Vector3[] groups,int count,int tick,bool ping,bool accessible)
        {
            for(int j=0;j<count;j++)
            {
                var a=groups[j];
                float age=Mathf.Clamp01((tick-a.z)/38f);
                float radius=ping?6+age*4:7+age*1.6f;
                Color tint=ping?Amber:accessible?C(0xFF9957):Danger;
                var colour=(Color32)Color.Lerp(tint,Steel,age*age*.67f);
                int x=Mathf.RoundToInt(a.x*2)+1,y=Mathf.RoundToInt(a.y*2)+1;
                for(int n=0;n<40;n++)
                {
                    if(!ping&&n%10<3)continue;
                    float phase=n*(Mathf.PI/20);
                    float dx=Mathf.Cos(phase),dy=Mathf.Sin(phase);
                    float r=ping?radius/(Mathf.Abs(dx)+Mathf.Abs(dy)):radius;
                    Plot(x+Mathf.RoundToInt(dx*r),y+Mathf.RoundToInt(dy*r),colour);
                }
            }
        }
        void Alerts(Snapshot s,int self,bool accessible)
        {
            DamageZones=PingZones=0;
            for(int i=s.events.Length-1;i>=0;i--)
            {
                var e=s.events[i];
                if(s.tick-e.tick>38||e.tick>s.tick)continue;
                if(e.kind==EventKind.Ping)PingZones=Mark(pings,PingZones,e,3f);
                else if(e.kind==EventKind.Damaged&&e.owner==self)
                    DamageZones=Mark(danger,DamageZones,e,7.9f);
            }
            Rings(danger,DamageZones,s.tick,false,accessible);
            Rings(pings,PingZones,s.tick,true,accessible);
        }
        static Vector2 Site(LineNode n)=>new Vector2(n.x*2+1,n.z*2+1);
        // Route information is public. Never infer a garrison from hidden units.
        void Routes(Snapshot s,int self,bool accessible,bool symbols)
        {
            if(s.victory!=TideLine.Mode||s.nodes==null||s.nodes.Length!=TideLine.Count)return;
            int team=(uint)self<s.players.Length?s.players[self].team:s.players[0].team;
            foreach(var a in s.nodes)
            {
                var p=Site(a);
                Color color=LineTint(a.owner,team,accessible);
                if(!symbols)
                {
                    for(int j=a.id+1;j<s.nodes.Length;j++)
                    {
                        if((a.links&(1<<j))==0)continue;
                        var b=s.nodes[j];
                        bool connected=a.owner>=0&&a.owner==b.owner&&a.linked&&b.linked;
                        if(connected)Line(p,Site(b),color);
                        else
                        {
                            Vector2 q=Site(b);
                            int n=Mathf.CeilToInt(Vector2.Distance(p,q)/3);
                            for(int i=0;i<n;i++)
                            {
                                var d=Vector2.Lerp(p,q,(float)i/n);
                                Plot(Mathf.RoundToInt(d.x),Mathf.RoundToInt(d.y),C(0x83939A));
                            }
                        }
                    }
                    continue;
                }
                int r=a.beacon?5:3;
                Place(p,r,Ink,a.beacon);
                Place(p,r-1,a.contested?Amber:color,a.beacon);
                if(!a.linked||a.contested)Place(p,r-2,Ink,a.beacon);
                if(a.captor>=0)Place(p,1,LineTint(a.captor,team,accessible),a.beacon);
                else if(a.linked)Plot((int)p.x,(int)p.y,Text);
                if(!a.beacon&&a.home==team)Plot((int)p.x,(int)p.y+4,Text);
            }
        }
        public void Update(Snapshot s,int self,CommandCamera camera,bool accessible,bool force=false,bool pins=true)
        {
            // Black out the texture itself, including cached terrain, pings
            // and the camera outline. A Restore can re-use the same tick.
            if(Operations.Blackout(s))
            {
                if(offline)return;
                offline=true;
                DamageZones=PingZones=0;
                Array.Fill(pixels,(Color32)Ink);
                Image.SetPixels32(pixels);Image.Apply(false);
                return;
            }
            force|=offline;offline=false;
            force|=previousSeat!=self||lastAccessible!=accessible;
            if(!force&&Time.unscaledTime-lastTime<.095f)return;
            previousSeat=self;lastAccessible=accessible;
            lastTime=Time.unscaledTime;
            if(force||s==null||lastTick!=s.tick||lastOpen!=s.tideOpen)
            {
                bool open=s==null||s.tideOpen;
                bool alert=s!=null&&open&&s.tideTicks>0&&s.tideTicks<=World.Hz*10;
                PaintGround(s,open,alert);
                lastTick=s?.tick??-10;lastOpen=open;
            }
            else if(camera!=null&&(position-camera.Center).sqrMagnitude<.025f&&Mathf.Abs(radius-camera.Size)<.04f)return;
            Array.Copy(backdrop,pixels,pixels.Length);
            if(s!=null)
            {
                Routes(s,self,accessible,false);
                Alerts(s,self,accessible);
                foreach(var e in s.Renderable())
                {
                    Color color=e.kind==Kind.House&&e.owner<0?Muted:Team(e.owner,self,s.players,accessible);
                    int r=e.kind==Kind.Core?5:Catalog.Get(e.kind).building?3:e.kind==Kind.Ore?2:1;
                    var p=new Vector2(e.x*2+1,e.z*2+1);
                    if(r>1)Place(p,r+1,Ink,true);
                    Place(p,r,color,r>1);
                }
                Routes(s,self,accessible,true);
                if(s.story.id!=0)
                {
                    var goal=new Vector2(s.story.x*2+1,s.story.z*2+1);
                    int r=map.width>100?9:5;
                    Place(goal,r+1,Ink,true);Place(goal,r,Amber,true);
                    Place(goal,r-2,Ink,true);Place(goal,1,Text,true);
                }
            }
            else if(pins)
                for(int i=0;i<map.capacity;i++)
                {
                    var p=new Vector2(map.spawnX[i]*2+1,map.spawnZ[i]*2+1);
                    Place(p,8,Ink,true);Place(p,6,i==0?Mint:Danger,true);Place(p,2,Text,true);
                }
            if(s==null&&map.id==Frontier.Id)foreach(int cell in Frontier.HouseCells)
            {
                var p=new Vector2(2*(cell%map.width)+1,2*(cell/map.width)+1);
                Place(p,3,Ink,false); Place(p,2,C(0xe1c899),false);
            }
            if(camera!=null)
            {
                position=camera.Center;radius=camera.Size;
                var a=camera.Ground(Vector2.zero)*2;
                var b=camera.Ground(new Vector2(Screen.width,0))*2;
                var c=camera.Ground(new Vector2(Screen.width,Screen.height))*2;
                var d=camera.Ground(new Vector2(0,Screen.height))*2;
                Line(a,b,Text);Line(b,c,Text);Line(c,d,Text);Line(d,a,Text);
            }
            Image.SetPixels32(pixels);Image.Apply(false);
        }
        public void Dispose(){Object.Destroy(Image);}
    }
}
