using System;

namespace Tide.Client
{
    // The node has independent per-seat limits for requests and new commands.
    // Keep a rolling count of acknowledgements. Serial exchanges guarantee that
    // an acknowledged command reached the node no later than its local receipt.
    // Counting it from then is conservative across jitter, retries and reconnects.
    internal sealed class SendWindow
    {
        readonly double[] until;
        int head,count;
        internal SendWindow(int capacity){until=new double[capacity];}
        internal void Reset(){head=count=0;}
        internal int Available(double now)
        {
            while(count>0&&now>=until[head])
            {
                head=(head+1)%until.Length;
                count--;
            }
            return until.Length-count;
        }
        internal void Commit(double now,int amount)
        {
            int n=Math.Min(amount,Available(now));
            for(int i=0;i<n;i++)
            {
                until[(head+count)%until.Length]=now+1.01;
                count++;
            }
        }
        internal double Ready(double now)=>Available(now)>0?now:until[head];
    }
}
