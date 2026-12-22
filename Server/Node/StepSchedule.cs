using System.Diagnostics;
using Tide.Wire;

namespace Tide.Node;

// Owed wall time never changes the simulation's 50 ms logical step. Short
// overruns follow the original phase. A stall over two periods used to reset
// that phase permanently. Pay back at most 10% per uncongested step and never
// retain more than half a second. One schedule belongs to exactly one room.
internal struct StepSchedule(long origin)
{
    public long Due { get; private set; } = origin;
    private long _debt, _deferred, _repaid, _dropped, _peak;
    private int _resets;

    private static double Ms(long ticks)=>Stopwatch.GetElapsedTime(0,ticks).TotalMilliseconds;
    public readonly ClockProgress Progress =>
        new(_resets,Ms(_deferred),Ms(_repaid),Ms(_debt),Ms(_dropped),Ms(_peak));

    public long Advance(long started,long finished,long period,bool stepped)
    {
        long late=Math.Max(0,started-Due);
        bool reset=late>period*2;
        if (reset) Due=started;
        if (!stepped)
        {
            // An intentional pause, loading or a lost lease must not later
            // fast-forward the player's world.
            _dropped+=_debt;
            _debt=0;
        }
        else if (reset)
        {
            _resets++;
            _deferred+=late;
            long retained=Math.Min(10*period,_debt+late);
            _dropped+=_debt+late-retained;
            _debt=retained;
            _peak=Math.Max(_peak,_debt);
        }
        else if (_debt>0 && late<period/10 && finished-started<=period/2)
        {
            long repay=Math.Min(_debt,period/10);
            Due-=repay;
            _debt-=repay;
            _repaid+=repay;
        }
        return Due+=period;
    }
}
