using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        // Bodies are client-only skinning instances. No transform hierarchy,
        // collision, pathfinding obstacle or pickable entity survives a death.
        struct Casualty
        {
            public V position;
            public int team,regiment,tick,track,cell;
            public float yaw,drop;
            public Kind kind;
        }
        readonly Casualty[] fallen=new Casualty[192];
        int fallenHead,fallenCount;
        const float FallDuration=.78f,RestDuration=6.1f,SinkDuration=1.4f;
        internal int FallenCount=>fallenCount;
        internal int DrawnFallen {get;private set;}
        void Fall(Snapshot view,in SimEvent hit,int previousCount,float step)
        {
            if(motionMap==null||(uint)hit.owner>=view.players.Length)return;
            var point=new V(hit.x,.006f,hit.z);
            float yaw=(hit.entity*137.51f)%360f;
            float drop=hit.type==Kind.Jetpack?1.8f:0;
            // The old pose buffer has just been swapped out. Boarding,
            // disappearing into fog or losing vision has no Destroyed event.
            int lo=0,hi=previousCount-1;
            while(lo<=hi)
            {
                int i=(lo+hi)/2;
                ref var body=ref nextPose[i];
                if(body.id<hit.entity)lo=i+1;
                else if(body.id>hit.entity)hi=i-1;
                else
                {
                    yaw=Mathf.LerpAngle(body.yaw,body.toYaw,step);
                    if(drop>0)drop=Mathf.Max(.4f,body.end.y);
                    break;
                }
            }
            int x=Mathf.RoundToInt(point.x),z=Mathf.RoundToInt(point.z);
            if((uint)x>=motionMap.width||(uint)z>=motionMap.height)return;
            int slot=(fallenHead+fallenCount)%fallen.Length;
            if(fallenCount==fallen.Length)fallenHead=(fallenHead+1)%fallen.Length;
            else fallenCount++;
            int family=Nations.Family(view.players[hit.owner].faction);
            Kind uniform=hit.type==Kind.Jetpack?Kind.Guard:hit.type;
            fallen[slot]=new Casualty{position=point,team=hit.owner+1,regiment=Regiment(uniform,family),
                tick=hit.tick,track=68+24*((hit.entity^hit.tick)&1),cell=z*motionMap.width+x,
                yaw=yaw,drop=drop,kind=uniform};
            SoundAt(Cue.Fall,point,.84f);
        }
        void DrawCasualties(Snapshot view,int width,int height,float alpha,float pixel)
        {
            DrawnFallen=0;
            if(fallenCount==0)return;
            float clock=view.tick-1+alpha;
            // Keep the records ordered so expiry is amortised O(1).
            while(fallenCount!=0&&(clock-fallen[fallenHead].tick)/World.Hz>=RestDuration+SinkDuration)
            {fallenHead=(fallenHead+1)%fallen.Length;fallenCount--;}
            int cap=Low?52:144;
            for(int n=fallenCount-1;n>=0&&DrawnFallen<cap;n--)
            {
                ref var item=ref fallen[(fallenHead+n)%fallen.Length];
                if(view.fog==null||(uint)item.cell>=view.fog.Length||view.fog[item.cell]!=2)continue;
                V pos=item.position;
                var screen=rig.Pixel(pos.x,pos.z);
                float edge=1.2f/pixel;
                if(screen.x < -edge||screen.y < -edge||screen.x>width+edge||screen.y>height+edge)continue;
                float t=Mathf.Max(0,(clock-item.tick)/World.Hz);
                float lift=Mathf.Max(0,item.drop-t*t*7.4f);
                float f=Mathf.Clamp01(t/FallDuration);
                float fade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(RestDuration,RestDuration+SinkDuration,t));
                float size=UniformScale(item.kind,SoldierScale);
                pos.y+=lift-.167f*size*fade;
                int detail=Low||pixel>.0215f?2:pixel>.0085f||f>=1?1:0;
                int model=item.regiment*3+detail;
                var key=2000000+32*model+item.team+16;
                if(!batches.TryGetValue(key,out var batch))
                    batches[key]=batch=new Batch(camera,uniforms[model],tunics[item.team],false,true);
                batch.Add(Matrix4x4.TRS(pos,Quaternion.Euler(0,item.yaw,0),V.one*size),
                    new Vector4(item.track+23*f,0,0,0));
                DrawnFallen++;
            }
        }
    }
}
