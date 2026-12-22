using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using Tide.Net;
using Tide.Sim;
using Tide.Wire;
using static Tide.Wire.Wire;

namespace Tide.Node;

internal sealed class Match
{
    // This actor is the sole writer of its World. HTTP handlers only exchange immutable
    // messages through one bounded queue and encode private views off the simulation path.
    private sealed class CachedFrame
    {
        public readonly Snapshot Data=new();
        private int _readers;
        public bool Available => Volatile.Read(ref _readers)==0;
        public void Acquire()=>Interlocked.Increment(ref _readers);
        public void Release()=>Interlocked.Decrement(ref _readers);
    }

    private sealed class SeatConnection(bool bot, long epoch)
    {
        public readonly bool Bot=bot;
        public long Epoch=epoch, LastSerial;
        public int Progress=bot ? 100 : 0, Seq;
        public string Control="";
        public bool Connected=bot, HandedOff;
        public double LastSeen, Window;
        public int Requests, Commands;
        public readonly Queue<Refusal> Refused = new();
        public readonly Queue<CachedFrame> Frames = new(5);
        public CachedFrame SnapshotFor(World world,int seat)
        {
            var current=Frames.LastOrDefault();
            if (current?.Data.tick==world.Tick) return current;
            // Only this actor adds readers. A frame removed from the baseline
            // window is reusable iff all pending HTTP encoders have returned it.
            var old=Frames.Count==5 ? Frames.Dequeue() : null;
            current=old is { Available:true } ? old : new CachedFrame();
            world.FillNetworkView(seat,current.Data);
            Frames.Enqueue(current);
            return current;
        }
        public void Refuse(int seq,string reason)
        {
            Refused.Enqueue(new Refusal {seq=seq,reason=reason});
            while (Refused.Count>20) Refused.Dequeue();
        }
    }
    private sealed record Request(PlayRequest Data,Ticket? Pass,TaskCompletionSource<Output> Completion);
    private sealed record Output(PlayReply Reply,CachedFrame? Current=null,CachedFrame? Previous=null)
    {
        public void Publish(TaskCompletionSource<Output> target)
        {
            Current?.Acquire(); Previous?.Acquire();
            if (!target.TrySetResult(this)) Release();
        }
        public void Release()
        {
            Current?.Release(); Previous?.Release();
        }
    }
    private sealed record Accepted(Request Request,int Seat,string Control,bool NewControl);

    // A journal is shared only by allies with identical fog. The simulation supplies
    // already-filtered, team-local IDs. A reconnect can never request another journal.
    private sealed class SeenEvents(int viewer)
    {
        private readonly SimEvent[] _recent=new SimEvent[128];
        private readonly Queue<SimEvent> _history=new(256);
        private int _read;
        public void Record(World world)
        {
            int count=world.ReadEvents(viewer,_read,_recent);
            for (int n=0;n<count;n++)
            {
                var e=_recent[n];
                if (e.id!=_read+1) _history.Clear();
                _read=e.id;
                _history.Enqueue(e);
            }
            while (_history.Count>1024 || _history.Count!=0 && _history.Peek().tick<world.Tick-120*World.Hz)
                _history.Dequeue();
        }
        public void CopyTo(int ack,PlayReply output)
        {
            if (_read<=ack) return;
            output.recent=_history.Where(e=>e.id>ack).TakeLast(512).ToArray();
            output.eventsTruncated=output.recent.Length==0 || output.recent[0].id>ack+1;
        }
    }

    private readonly World _world;
    private readonly SeatConnection[] _connections;
    private readonly SeenEvents?[] _journals;
    private readonly SeenEvents[] _teams;
    private readonly Channel<Request> _requests = Channel.CreateBounded<Request>(new BoundedChannelOptions(128)
    {
        SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait
    });
    private readonly List<Accepted> _pending = new(16);
    private readonly CancellationToken _stopping;
    private volatile bool _stopped;
    private readonly NodeSettings _settings;
    private readonly ILogger _logger;
    private readonly StepWindow _stats = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly bool _benchmark;
    private volatile Grant _grant;
    private volatile MatchStatus _last;
    private volatile bool _leaseLive=true;
    private volatile ReplayData? _settlement;
    private string _phase="reserved";
    private double _loadedAt, _countdown;
    private int _disconnects, _reconnects;
    private long _incoming, _outgoing;
    private string _fault="";
    public string MatchId => _grant.MatchId;
    public string Lease => _grant.Lease;
    public MatchStatus Last => _last;
    public ReplayData? Replay => _settlement;
    public int Winner => _world.Winner;
    public bool IsBenchmark => _benchmark;
    private readonly TaskCompletionSource _finished=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task Runner => _finished.Task;
    public DateTimeOffset? CleanupAt { get; set; }
    public bool Acknowledged { get; set; }
    public volatile bool ArchiveFailed;

    public Match(Grant grant, NodeSettings settings, ILogger logger, SimulationPool pool, CancellationToken stopping)
    {
        _grant=grant;
        _settings=settings;
        _logger=logger;
        _stopping=stopping;
        var options = grant.Setup ?? throw new InvalidDataException("预留缺少配置");
        if (options.mission!=0) throw new InvalidDataException("剧情战役仅供离线使用");
        _benchmark = grant.BenchmarkUnits>0 && settings.Test;
        _world = _benchmark ? World.BenchmarkMatch(options,grant.BenchmarkUnits,grant.BenchmarkUnits/5,grant.Scenario) : new World(options);
        if (_benchmark) _world.MaintainBenchmark=true;
        _connections = options.seats.Select((s,i)=>new SeatConnection(s.ai!=0,grant.Epochs[i])).ToArray();
        var teams=new Dictionary<int,SeenEvents>();
        _journals=new SeenEvents?[_connections.Length];
        for (int seat=0;seat<_connections.Length;seat++)
        {
            if (_connections[seat].Bot) continue;
            int team=options.seats[seat].team;
            if (!teams.TryGetValue(team,out var ledger)) teams.Add(team,ledger=new SeenEvents(seat));
            _journals[seat]=ledger;
        }
        _teams=teams.Values.ToArray();
        _last=Report();
        pool.Schedule(this);
    }

    public void Update(Grant grant) { _grant=grant; _leaseLive=true; }
    public void Pause() => _leaseLive=false;
    public void Shutdown() => _stopped=true;
    public void Sent(int count) => Interlocked.Add(ref _outgoing,count);

    public static PlayReply Error(string code,string reason) => new() { code=code,error=reason };
    private static void Reject(Request req,string code,string reason) =>
        req.Completion.TrySetResult(new Output(Error(code,reason)));

    public async Task<PlayReply> Play(PlayRequest data,long bytes,CancellationToken ct)
    {
        Interlocked.Add(ref _incoming,bytes);
        if (data.rules!=World.RulesVersion) return Error("VERSION","对局规则不匹配，请使用开局时的客户端");
        if (!_leaseLive) return Error("LEASE","正在恢复与大厅的连接");
        Ticket? pass = null;
        if (!string.IsNullOrEmpty(data.ticket))
        {
            pass=Verify(data.ticket,_settings.Secret);
            if (pass==null || pass.MatchId!=MatchId || pass.Lease!=Lease || (uint)pass.Seat>=_connections.Length)
                return Error("TICKET","入场凭据已失效，请重新进入");
        }
        else if (data.control is not { Length:44 }) return Error("CONTROL","请通过大厅重新连接");
        if (data.commands is not { Length: <=16 } || data.commands.Any(c=>c==null || c.ids is { Length:>2048 }) ||
            data.progress is <0 or >100 || data.eventAck<0 || pass!=null && data.commands.Length>0)
            return Error("INPUT","命令批次或加载进度无效");
        var tcs = new TaskCompletionSource<Output>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_requests.Writer.TryWrite(new Request(data,pass,tcs))) return Error("BUSY","此局正忙，稍后重试");
        Output response;
        try { response = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(3),ct); }
        catch (TimeoutException)
        {
            if (!tcs.TrySetCanceled()) (await tcs.Task).Release();
            return Error("BUSY","对局响应超时，请重试");
        }
        catch (OperationCanceledException)
        {
            if (!tcs.TrySetCanceled()) (await tcs.Task).Release();
            throw;
        }
        try
        {
            if (response.Current!=null)
            {
                response.Reply.frame=FrameCodec.EncodeBase64(response.Current.Data,response.Previous?.Data);
                response.Reply.baseline=response.Previous?.Data.tick??-1;
            }
            return response.Reply;
        }
        finally { response.Release(); }
    }

    private void SynchronizeEpochs(Grant grant)
    {
        for (int i=0;i<_connections.Length;i++)
        {
            var c = _connections[i];
            if (c.Bot || grant.Epochs[i]<=c.Epoch) continue;
            c.Epoch=grant.Epochs[i];
            c.Control="";
            if (c.Connected) { c.Connected=false; _disconnects++; }
            if (_phase is "loading" or "countdown") c.Progress=0;
        }
    }

    private void Accept(Request req,double now)
    {
        if (req.Completion.Task.IsCanceled) return;
        var q=req.Data;
        int seat;
        if (req.Pass!=null)
        {
            var pass=req.Pass;
            seat=pass.Seat;
            var target=_connections[seat];
            if (target.Bot || pass.Epoch<target.Epoch || pass.Serial<=target.LastSerial)
            { Reject(req,"TICKET","旧凭据已失效，请重新进入"); return; }
            target.Epoch=pass.Epoch;
            target.LastSerial=pass.Serial;
            target.Control=RandomKey();
            target.Frames.Clear();
        }
        else
        {
            seat=Array.FindIndex(_connections,c=>Same(c.Control,q.control));
            if (seat<0) { Reject(req,"CONTROL","控制会话已替换，请重新连接"); return; }
        }
        var p = _connections[seat];
        if (now-p.Window>=1000) { p.Window=now; p.Requests=0; p.Commands=0; }
        if (++p.Requests>32) { Reject(req,"RATE","同步请求过于频繁"); return; }
        if (!p.Connected && p.LastSeen>0) _reconnects++;
        p.Connected=true;
        p.LastSeen=now;
        p.Progress=Math.Max(p.Progress,q.progress);
        if (p.HandedOff && !_world.Ended)
        {
            _world.SetAI(seat,0);
            p.HandedOff=false;
        }
        if (_phase=="running" && !_world.Ended)
        {
            foreach (var command in q.commands)
            {
                if (command.seq<=p.Seq) continue;
                if (command.seq!=p.Seq+1) break; // Gap: request the next contiguous sequence via reply.seq.
                p.Seq=command.seq;
                string error;
                if (++p.Commands>32) error="指令过于频繁";
                else if (command.tick<Math.Max(0,_world.Tick-100) || command.tick>_world.Tick+2)
                    error="指令已过期，请重新下令";
                else if (!Enum.IsDefined(command.kind) || !Enum.IsDefined(command.op)
                    || !float.IsFinite(command.x) || !float.IsFinite(command.z))
                    error="无效指令";
                else error=_world.Submit(seat,command);
                if (!string.IsNullOrEmpty(error)) p.Refuse(command.seq,error);
            }
        }
        _pending.Add(new Accepted(req,seat,p.Control,req.Pass!=null));
    }

    private void Advance(double now)
    {
        bool loaded=true;
        for (int i=0;i<_connections.Length;i++)
        {
            var c=_connections[i];
            if (c.Bot) continue;
            if (c.Connected && now-c.LastSeen>=Math.Min(5000,_settings.DisconnectSeconds*1000.0))
            {
                c.Connected=false;
                _disconnects++;
            }
            if (!c.Connected || c.Progress<100) loaded=false;
            if (_phase=="running" && !c.Connected && !c.HandedOff && now-c.LastSeen>=_settings.DisconnectSeconds*1000)
            {
                if (_grant.Takeover) _world.SetAI(i,2);
                else _world.Submit(i,new Cmd { op=Op.Surrender,tick=_world.Tick });
                c.HandedOff=true;
                _logger.LogInformation("断线处置 对局 {Match} 席位 {Seat} 托管 {AI}",MatchId,i,_grant.Takeover);
            }
        }
        if (_phase is "loading" or "countdown")
        {
            if (now-_loadedAt>50000) { _fault="loading-timeout"; return; }
            if (!loaded) _phase="loading";
            else if (_phase=="loading") { _phase="countdown"; _countdown=now+2500; }
            else if (now>=_countdown)
            {
                _phase="running";
                _logger.LogInformation("开始 对局 {Match} 规模 {Seats}",MatchId,_connections.Length);
            }
        }
        if (_phase!="running") return;
        if (!_world.Ended) _world.Step();
        if (_world.Tick%2==0 || _world.Ended)
            foreach (var events in _teams) events.Record(_world);
        if (!_world.Ended) return;
        _phase="settling";
        // Surrender can close the world without incrementing Tick. Never reuse the pre-close baseline.
        foreach (var seat in _connections) seat.Frames.Clear();
        if (_benchmark) { _fault="benchmark-complete"; return; }
        _settlement=_world.Replay();
    }

    private void Complete(double now)
    {
        foreach (var item in _pending)
        {
            var c=_connections[item.Seat];
            if (item.Control!=c.Control) { Reject(item.Request,"CONTROL","控制会话已替换"); continue; }
            var reply = new PlayReply
            {
                ok=true, phase=_world.Ended?"finished":_phase, tick=_world.Tick, seq=c.Seq,
                control=item.NewControl ? c.Control:"", seat=item.Seat, winner=_world.Winner,
                remainingMs=_phase=="countdown"?Math.Max(0,(int)(_countdown-now)):0,
                progress=_connections.Select(s=>s.Progress).ToArray(), refusals=c.Refused.ToArray()
            };
            CachedFrame? view=null, basis=null;
            if (_phase is "running" or "settling")
            {
                int ack=item.Request.Data.ack;
                // After a cold reconnect, map loading may outlast the snapshot's
                // two-second event window. A ready client explicitly asking for a
                // full frame can recover unseen team events without a new ticket.
                if (item.NewControl || (ack<0 && item.Request.Data.progress==100))
                {
                    var journal=_journals[item.Seat];
                    // Even steps and settlement are recorded in Advance(). Catch
                    // this step as well when the request lands on an odd tick.
                    if ((_world.Tick & 1)!=0 && !_world.Ended) journal?.Record(_world);
                    journal?.CopyTo(item.Request.Data.eventAck,reply);
                }
                var current=c.SnapshotFor(_world,item.Seat);
                if (ack!=current.Data.tick || _world.Ended || item.NewControl)
                {
                    view=current;
                    if (!item.NewControl && !_world.Ended && ack>=0)
                        basis=c.Frames.FirstOrDefault(x=>x.Data.tick==ack);
                }
            }
            new Output(reply,view,basis).Publish(item.Request.Completion);
        }
        _pending.Clear();
    }

    private MatchStatus Report() => new(MatchId,Lease,_phase,_world.Tick,
        _connections.Select(s=>s.Progress).ToArray(),_connections.Select(s=>s.Connected).ToArray(),
        _disconnects,_reconnects,_fault,_stats.Mean,_stats.P99,_stats.Overtime,_stats.Delay,_world.LivingUnits+_world.LivingBuildings,
        Interlocked.Read(ref _incoming),Interlocked.Read(ref _outgoing)) { Stats=_stats.Record,TeamScores=_world.CopyTeamScores() };

    public bool AdvanceOnce(double lag)=>AdvanceOnce(lag,default);

    public bool AdvanceOnce(double lag,ClockProgress timing)
    {
        if (_stopped || _stopping.IsCancellationRequested) { Close(); return false; }
        try
        {
            var grant=_grant;
            var paused=_benchmark ? GC.GetTotalPauseDuration() : default;
            double now=_clock.Elapsed.TotalMilliseconds;
            if (_fault.Length>0 || !_leaseLive || !grant.Active)
            {
                while (_requests.Reader.TryRead(out var req)) Reject(req,"LEASE","对局尚未就绪");
                return true;
            }
            if (_phase=="reserved") { _phase="loading"; _loadedAt=now; }
            SynchronizeEpochs(grant);
            for (int n=0;n<64 && _requests.Reader.TryRead(out var req);n++) Accept(req,now);
            double accepted=_benchmark ? _clock.Elapsed.TotalMilliseconds : 0;
            Advance(now);
            double advanced=_benchmark ? _clock.Elapsed.TotalMilliseconds : 0;
            Complete(now);
            if (_phase=="running")
            {
                double end=_clock.Elapsed.TotalMilliseconds;
                if (_benchmark) _stats.Profile(_world.Tick,now,accepted,advanced,end,lag,
                    (GC.GetTotalPauseDuration()-paused).TotalMilliseconds);
                _stats.Add(end-now,lag,_world,timing);
            }
            _last=Report();
            return true;
        }
        catch (Exception ex)
        {
            _fault="simulation";
            _last=Report();
            _logger.LogError("房间隔离 对局 {Match} 故障 {Type} {Location}",MatchId,ex.GetType().Name,ex.StackTrace);
            Close();
            return false;
        }
    }

    public void Close()
    {
        _requests.Writer.TryComplete();
        foreach (var p in _pending) Reject(p.Request,"MATCH","对局已回收");
        while (_requests.Reader.TryRead(out var req)) Reject(req,"MATCH","对局已回收");
        _finished.TrySetResult();
    }
}

// Rolling window covers the last ten seconds. Sorting is bounded to one pass per second.
internal sealed class StepWindow
{
    // Additional measurements only exist in local pressure games. The original
    // full cost stays authoritative. Three consecutive wall-time intervals do
    // not distinguish computation from time spent preempted by the host.
    private sealed class Part
    {
        private readonly int[] _bins=new int[2001];
        private int _above40, _longest;
        private double _sum;
        public void Sample(double cost,bool longest)
        {
            _sum+=cost;
            _bins[Math.Clamp((int)Math.Ceiling(cost*10),0,2000)]++;
            if (cost>40) _above40++;
            if (longest) _longest++;
        }
        public BenchmarkPart Read() => new(_sum,_above40,_longest,Pack(_bins));
    }
    private sealed class Breakdown
    {
        private readonly Part _input=new(), _rules=new(), _view=new();
        private readonly BenchmarkIncident[] _recent=new BenchmarkIncident[100];
        private int _incidents,_withGc,_over40WithGc;
        private double _gcMs;
        public void Track(BenchmarkIncident x)
        {
            // Ties prefer rule execution. Each full task over the target is
            // counted exactly once even when several parts exceed 40 ms.
            bool rules=x.Over40 && x.RulesMs>=x.InputMs && x.RulesMs>=x.ViewMs;
            bool input=x.Over40 && !rules && x.InputMs>=x.ViewMs;
            _input.Sample(x.InputMs,input);
            _rules.Sample(x.RulesMs,rules);
            _view.Sample(x.ViewMs,x.Over40 && !input && !rules);
            if (x.GcMs>0)
            {
                _gcMs+=x.GcMs;
                _withGc++;
                if (x.Over40) _over40WithGc++;
            }
            if (x.Over40 || x.Missed) _recent[_incidents++ % _recent.Length]=x;
        }
        public BenchmarkTiming Read(int sample)
        {
            int start=Math.Max(0,_incidents-_recent.Length);
            while(start<_incidents && _recent[start%_recent.Length].Sample<=sample-_recent.Length) start++;
            var events=new BenchmarkIncident[_incidents-start];
            for (int i=0;i<events.Length;i++) events[i]=_recent[(start+i)%_recent.Length];
            return new(_input.Read(),_rules.Read(),_view.Read(),_gcMs,_withGc,_over40WithGc,_incidents,events);
        }
    }
    private Breakdown? _breakdown;
    public void Profile(int tick,double start,double accepted,double advanced,double end,double wait,double gcMs)
    {
        (_breakdown??=new Breakdown()).Track(new BenchmarkIncident(_samples+1,tick,start,wait,
            accepted-start,advanced-accepted,end-advanced,gcMs,end-start>40,end-start+wait>50));
    }
    private readonly double[] _duration = new double[200], _delay = new double[200], _copy = new double[200];
    private int _count, _index;
    private readonly int[] _steps=new int[2001], _waits=new int[2001];
    private int _samples,_misses,_late,_overBudget;
    private double _sum,_max,_waitMax;
    public MatchStatistics? Record { get; private set; }
    public double Mean { get; private set; }
    public double P99 { get; private set; }
    public double Overtime { get; private set; }
    public double Delay { get; private set; }
    public void Add(double duration,double delay,World world,ClockProgress timing)
    {
        _steps[Math.Clamp((int)Math.Ceiling(duration*10),0,2000)]++;
        _waits[Math.Clamp((int)Math.Ceiling(delay*10),0,2000)]++;
        _samples++;
        if (duration+delay>50) _misses++;
        if (delay>=50) _late++;
        if (duration>40) _overBudget++;
        _waitMax=Math.Max(_waitMax,delay);
        _sum+=duration;
        _max=Math.Max(_max,duration);
        _duration[_index]=duration; _delay[_index]=delay;
        _count=Math.Min(_count+1,_duration.Length);
        _index=(_index+1)%_duration.Length;
        if (_index%20!=0) return;
        double total=0;
        int exceeded=0;
        for (int i=0;i<_count;i++)
        {
            total+=_duration[i];
            if (_duration[i]+_delay[i]>50) exceeded++;
        }
        Mean=total/_count;
        Overtime=100.0*exceeded/_count;
        P99=Percentile(_duration);
        Delay=Percentile(_delay);
        Record=new MatchStatistics(_samples,_misses,_sum,Bucket(_steps,0.50),Bucket(_steps,0.95),Bucket(_steps,0.99),
            _max,Bucket(_waits,0.99),world.Movement,world.Damage,world.VisionUpdates,world.StepsAI,world.Spawned,
            world.BenchmarkReinforcements,world.BenchmarkRebuilds,world.BenchmarkGrants,world.BenchmarkOreRefills,
            world.LivingUnits,world.LivingBuildings,world.Produced,world.Gathered) {
                WaitingP50=Bucket(_waits,.50),WaitingP95=Bucket(_waits,.95),WaitingMax=_waitMax,
                LateBeforeStep=_late,OverBudgetSteps=_overBudget,Clock=timing,
                Histogram=world.IsBenchmark ? new BenchmarkProfile(Pack(_steps),Pack(_waits))
                    { Timing=_breakdown?.Read(_samples) } : null
            };
    }
    private static int[] Pack(int[] histogram)
    {
        int size=0;
        foreach (int count in histogram) if (count!=0) size+=2;
        var result=new int[size];
        int cursor=0;
        for (int i=0;i<histogram.Length;i++)
        {
            if (histogram[i]==0) continue;
            result[cursor++]=i;
            result[cursor++]=histogram[i];
        }
        return result;
    }
    private double Bucket(int[] histogram,double level)
    {
        int needed=(int)Math.Ceiling(_samples*level);
        for (int n=0;n<histogram.Length;n++)
        {
            needed-=histogram[n];
            if (needed<=0) return n/10.0;
        }
        return 200;
    }
    private double Percentile(double[] data)
    {
        Array.Copy(data,_copy,_count);
        Array.Sort(_copy,0,_count);
        return _copy[(int)Math.Ceiling(_count*.99)-1];
    }
}

