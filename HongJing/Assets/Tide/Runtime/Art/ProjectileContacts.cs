using System.Collections.Generic;
using Tide.Sim;

namespace Tide.Client
{
    // A new command can replace target in the very tick a shot lands.
    // Read only the filtered impact or a matching public destruction.
    internal sealed class ProjectileContacts
    {
        readonly Dictionary<long,int> claimed=new Dictionary<long,int>(64);
        static long Key(int id,int tick)=>((long)id<<32)|(uint)tick;
        internal void Begin()=>claimed.Clear();
        internal bool Claim(int id,int tick,int sequence)
        {
            if(id<=0||sequence<=0||Claimed(id,tick))return false;
            claimed.Add(Key(id,tick),sequence);
            return true;
        }
        internal bool Claimed(int id,int tick)=>claimed.ContainsKey(Key(id,tick));
        internal int Sequence(int id,int tick)=>claimed.TryGetValue(Key(id,tick),out int value)?value:0;

        internal static EntityState Resolve(Snapshot view,in EntityState shooter,out int deathTick)
        {
            deathTick=0;
            if(!view.UsesLogistics||!Catalog.FiresProjectile(shooter.kind))return view.Find(shooter.target);
            int id=shooter.impactTarget;
            if(id<=0||shooter.lastAction<=0||view.tick-shooter.lastAction>=6)return default;
            var target=view.Find(id);
            if(target.id!=0||view.events==null)return target;
            for(int i=view.events.Length-1;i>=0;i--)
            {
                var hit=view.events[i];
                if(hit.tick<shooter.lastAction)break;
                if(hit.entity!=id||hit.kind!=EventKind.Destroyed)continue;
                deathTick=hit.tick;
                return new EntityState{id=id,kind=hit.type,owner=hit.owner,x=hit.x,z=hit.z};
            }
            return default;
        }
    }
}
