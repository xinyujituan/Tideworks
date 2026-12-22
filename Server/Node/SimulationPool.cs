using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Tide.Node;

// Do not compete with ASP.NET request continuations for thread-pool timers. A bounded
// set of ordinary-priority workers sleeps between deadlines. Each match is either
// queued once or owned by exactly one worker. No world is accessed concurrently.
internal sealed class SimulationPool : IDisposable
{
    private sealed class Work(Match game,long origin)
    {
        public readonly Match Game=game;
        public StepSchedule Schedule=new(origin);
    }
    private readonly PriorityQueue<Work,long> _ready = new();
    private readonly Thread[] _workers;
    private readonly AutoResetEvent _changed = new(false);
    private readonly long _period = Stopwatch.Frequency / Tide.Sim.World.Hz;
    private bool _closing;
    private int _ordinal;

    public SimulationPool(NodeSettings config)
    {
        int count=Math.Min(config.Capacity,Math.Clamp(Environment.ProcessorCount/2,1,8));
        _workers=new Thread[count];
        for (int i=0;i<count;i++)
        {
            var thread=new Thread(Run){IsBackground=true,Name="潮界模拟 "+(i+1)};
            _workers[i]=thread;
            thread.Start();
        }
    }

    public void Schedule(Match game)
    {
        lock (_ready)
        {
            ObjectDisposedException.ThrowIf(_closing,this);
            long phase=(_ordinal++*17L % 50)*_period/50;
            long due=Stopwatch.GetTimestamp()+phase;
            _ready.Enqueue(new Work(game,due),due);
            Monitor.PulseAll(_ready);
            _changed.Set();
        }
    }

    private void Run()
    {
        using var sleeper=new DeadlineWaiter(_changed);
        while (true)
        {
            Work work;
            long due;
            lock (_ready)
            {
                while (true)
                {
                    if (_closing) return;
                    if (!_ready.TryPeek(out _,out due))
                    {
                        Monitor.Wait(_ready);
                        continue;
                    }
                    long remaining=due-Stopwatch.GetTimestamp();
                    if (remaining<=0) break;
                    sleeper.Wait(_ready,remaining);
                }
                work=_ready.Dequeue();
            }

            Match game=work.Game;
            int before=game.Last.Tick;
            long start=Stopwatch.GetTimestamp();
            if (!game.AdvanceOnce(Stopwatch.GetElapsedTime(due,start).TotalMilliseconds,work.Schedule.Progress)) continue;
            var current=game.Last;
            long next=work.Schedule.Advance(start,Stopwatch.GetTimestamp(),_period,
                current.Phase=="running" && current.Tick>before);
            lock (_ready)
            {
                if (_closing) { game.Close(); return; }
                bool earlier=!_ready.TryPeek(out _,out var head) || next<head;
                _ready.Enqueue(work,next);
                if (earlier) { Monitor.PulseAll(_ready); _changed.Set(); }
            }
        }
    }

    public void Dispose()
    {
        lock (_ready)
        {
            _closing=true;
            while (_ready.TryDequeue(out var pending, out _)) pending.Game.Close();
            Monitor.PulseAll(_ready);
            _changed.Set();
        }
        bool stopped=true;
        foreach (var thread in _workers) stopped &= thread.Join(2000);
        if (stopped) _changed.Dispose();
    }
}

// Windows desktop monitor waits can round up by an entire scheduler interval.
// Per-worker timers improve ordinary wakeups without changing system timer
// resolution, process priority, CPU affinity, or power settings.
internal sealed class DeadlineWaiter : IDisposable
{
    private readonly EventWaitHandle? _timer;
    private readonly WaitHandle[] _waits=[];
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(IntPtr attrs,string? name,uint flags,uint access);
    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer,ref long due,int period,IntPtr routine,IntPtr arg,bool resume);
    public DeadlineWaiter(WaitHandle changed)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10,0,17134)) return;
        var handle=CreateWaitableTimerExW(IntPtr.Zero,null,2,0x100002);
        if (handle.IsInvalid) { handle.Dispose();return; }
        _timer=new EventWaitHandle(false,EventResetMode.AutoReset) {SafeWaitHandle=handle};
        _waits=[_timer,changed];
    }
    public void Wait(object sync,long remaining)
    {
        long ticks=-Math.Max(1,remaining*10000000/Stopwatch.Frequency);
        if (_timer==null || !SetWaitableTimer(_timer.SafeWaitHandle,ref ticks,0,IntPtr.Zero,IntPtr.Zero,false))
        {
            int delay=(int)Math.Ceiling(remaining*1000.0/Stopwatch.Frequency);
            Monitor.Wait(sync,Math.Max(1,delay));
            return;
        }
        Monitor.Exit(sync);
        try { WaitHandle.WaitAny(_waits); }
        finally { Monitor.Enter(sync); }
    }
    public void Dispose() => _timer?.Dispose();
}

