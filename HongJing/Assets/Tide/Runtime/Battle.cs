using System;
using Tide.Sim;
using System.Diagnostics;
namespace Tide.Client
{
    // The local simulation reuses array capacity. Presentation traverses only this frame's live prefix.
    static class FrameRange
    {
        public static ArraySegment<EntityState> Renderable(this Snapshot snap)=>
            new ArraySegment<EntityState>(snap.entities,0,snap.EntityCount);
    }
    // Every mode delivers the same seat-filtered frame to the presentation layer.
    // An online battle has no client-owned World and can never advance the game locally.
    public sealed partial class Battle
    {
        public World Simulation {get;private set;}
        public readonly MapData Map;
        public int Self {get;private set;}
        public readonly MatchConfig Options;
        public ReplayPlayer Player {get;private set;}
        public readonly ReplayData Record;
        public readonly bool Demonstration;
        public readonly int BenchmarkCount,Scenario;
        public bool Reveal {get;private set;}
        public readonly bool Practice;
        public int Perspective=>Reveal?-1:Self;
        readonly Func<Cmd,string> dispatch;
        public bool Network => dispatch!=null;
        public bool Benchmark => BenchmarkCount>0;
        // An eliminated online seat keeps its original team-filtered stream.
        // It never becomes a replay, a free camera with full vision or a pause.
        public bool WatchingTeam=>Network&&!Over&&Me.eliminated;
        public bool Spectating=>Player!=null||Benchmark&&!Practice||WatchingTeam;
        public bool Paused;
        public int Speed=1;
        public Snapshot View {get;private set;}
        Snapshot controlled;
        public Snapshot Placement
        {
            get
            {
                if(!Practice||!Reveal)return View;
                if(controlled==null||controlled.tick!=View.tick)
                    Simulation.FillNetworkView(Self,controlled??(controlled=new Snapshot()));
                return controlled;
            }
        }
        public PlayerState Me=>View.players[Self];
        public bool Over=>View.ended||Player!=null&&Player.Finished;
        public float Duration {get;private set;}=.05f;
        public int Commands {get;private set;}
        public double LastStepMs {get;private set;}
        public event Action<Cmd> Sent;
        public event Action<double> Timed;
        double credit;
        int seq;

        public Battle(MatchConfig config)
        {
            Options=config;Simulation=new World(config); Map=Simulation.Map;
            View=Simulation.View(0);
        }
        public Battle(int count,int scenario,bool reveal=true,bool control=false)
        {
            BenchmarkCount=count;Scenario=scenario;Reveal=reveal;Practice=control;
            Simulation=World.Benchmark(count,count/5,42,scenario);Map=Simulation.Map;
            if(control)Simulation.SetAI(0,0);
            Simulation.MaintainBenchmark=true;
            View=Simulation.View(reveal?-1:0);
        }
        internal Battle(WatchFiles.Loaded loaded)
        {
            if(loaded?.world==null||loaded.world.Ended)throw new ArgumentException("离线战局已经结束");
            Options=loaded.config;Simulation=loaded.world;Map=Simulation.Map;
            Harbor=loaded.header.harbor;Column=loaded.header.column;District=loaded.header.district;
            View=Simulation.View(0);
            seq=Me.lastSeq;
            Commands=Math.Max(0,Math.Min(seq,loaded.header.commands));
            Speed=loaded.header.speed==2||loaded.header.speed==4?loaded.header.speed:1;
        }
        public Battle(ReplayData data,bool demonstration=false)
        {
            Record=data;Options=data.config;Player=new ReplayPlayer(data);
            Simulation=Player.World;Map=Simulation.Map;
            Demonstration=demonstration&&Options.mission>0;
            Reveal=!Demonstration;
            View=Simulation.View(Perspective);
        }
        internal void RestoreReplay(ReplayPlayer cursor,int seat)
        {
            if(Player==null||cursor==null||seat< -1||seat>=Options.seats.Length||
                cursor.World.Map.id!=Map.id)throw new InvalidOperationException("回放视角不可用");
            int local=seat<0?0:seat;
            var frame=cursor.World.View(seat);
            Player=cursor;Simulation=cursor.World;Reveal=seat<0;Self=local;
            View=frame;Duration=.05f;credit=0;
        }
        public Battle(Snapshot snapshot,Func<Cmd,string> dispatch)
        {
            Self=snapshot.seat;Map=MapData.FromView(snapshot);
            this.dispatch=dispatch;
            View=snapshot;
        }
        public void Receive(Snapshot incoming)
        {
            if(!Network || incoming==null || incoming.seat!=Self||incoming.map!=Map.id||incoming.tick<View.tick)return;
            Duration=Math.Min(.21f,Math.Max(.05f,(incoming.tick-View.tick)*.05f));
            View=incoming;
        }
        public bool Advance(float seconds)
        {
            if(Network||Paused||Over)return false;
            credit+=Math.Min(.3,seconds)*Speed*World.Hz;
            int prior=Simulation.Tick;
            while(credit>=1&&!Simulation.Ended)
            {
                long start=Stopwatch.GetTimestamp();
                if(Player!=null){ if(!Player.Step()) break; }
                else Simulation.Step();
                LastStepMs=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
                Timed?.Invoke(LastStepMs);
                credit-=1;
            }
            if(Simulation.Tick==prior)return false;
            Simulation.FillNetworkView(Reveal?-1:Self,View);
            Duration=1f/(World.Hz*Speed);
            return true;
        }
        public string Submit(Cmd cmd)
        {
            if(Spectating)return "观战时无法下令";
            if(Benchmark&&cmd.op==Op.Surrender)return "压力对局从菜单结束";
            if(Paused||Over)return "当前无法下令";
            cmd.tick=View.tick;
            string error;
            if(Network) error=dispatch(cmd);
            else
            {
                cmd.seq=++seq;
                error=Simulation.Submit(Self,cmd);
                Simulation.FillNetworkView(Reveal?-1:Self,View);
                if(controlled!=null)controlled.tick=-1;
            }
            if(string.IsNullOrEmpty(error)){Commands++; Sent?.Invoke(cmd);}
            return error;
        }
    }
}
