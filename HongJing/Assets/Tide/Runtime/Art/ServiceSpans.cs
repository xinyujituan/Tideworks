using Tide.Sim;
using UnityEngine;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;
namespace Tide.Client
{
    internal static partial class ModelYard
    {
        // Snap only across a shared foundation. Never span a usable cell or cut off a route.
        public static Mesh ServiceSpan(bool wind)
        {
            var h=new Hull();
            h.Plated(0,.096f,0,1.01f,1.021f,1.154f,Iron,.057f,.931f,wind?.32f:.17f);
            h.Pod(0,.224f,0,1.046f,.63f,.99f,Pearl,.918f,.11f);
            h.Pod(0,.615f,0,1.055f,.127f,1.008f,TeamPaint,.987f,.039f);
            h.Plated(0,1.102f,0,.979f,.109f,1.023f,Body,.037f,.914f);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*.182f;
                V a=new V(x,1.377f,-.719f),b=new V(x,1.377f,.719f);
                h.Pipe(a,b,.12f,side==1?Iron:Rim);
                foreach(V p in new[]{a,b})
                {
                    h.Pipe(p,p-.399f*V.up,.119f,Gunmetal);
                    h.Tube(p-V.up*.056f,p+V.up*.064f,.133f,Iron,8);
                }
                h.Tube(a+V.forward*.343f,a+V.forward*.427f,.14f,Copper,8);
                h.Tube(b-V.forward*.451f,b-V.forward*.369f,.14f,Copper,8);
                h.Fence(new V(side*.435f,1.21f,-.484f),new V(side*.435f,1.21f,.484f),.245f,Copper,.022f);
                for(int n=-1;n<=1;n++)
                    h.Pod(side*.504f,.81f,n*.19f,.018f,.094f,.146f,n==0?Neon:Coal);
            }
            return h.Finish("联结管廊");
        }
    }

    public sealed partial class FleetRenderer
    {
        struct Foundation
        {
            public float x,z,r;
            public int team;
        }
        readonly Foundation[] nearby=new Foundation[48];
        int collected;
        void Adjacent(float x,float z,float r,int faction,int team)
        {
            if(collected==nearby.Length)return;
            for(int i=0;i<collected;i++)
            {
                ref Foundation other=ref nearby[i];
                if(other.team!=team)continue;
                float reach=r+other.r,dx=other.x-x,dz=other.z-z;
                bool acrossX=Mathf.Abs(Mathf.Abs(dx)-reach)<.01f;
                if(!acrossX&&Mathf.Abs(Mathf.Abs(dz)-reach)>.01f)continue;
                float a=acrossX?z:x,b=acrossX?other.z:other.x;
                float start=Mathf.Max(a-r,b-other.r),end=Mathf.Min(a+r,b+other.r);
                if(end-start<1.49f)continue;
                float mid=(start+end)*.5f;
                var origin=acrossX?new V(x+Mathf.Sign(dx)*r,.012f,mid):new V(mid,.012f,z+Mathf.Sign(dz)*r);
                var rot=acrossX?Quaternion.Euler(0,90,0):Quaternion.identity;
                var batch=Use(39,faction,team,false);
                batch.Add(Matrix4x4.TRS(origin,rot,V.one));
                if(end-start>=4.97f)
                {
                    V delta=rot*V.right*1.526f;
                    batch.Add(Matrix4x4.TRS(origin+delta,rot,V.one));
                    batch.Add(Matrix4x4.TRS(origin-delta,rot,V.one));
                }
            }
            nearby[collected++]=new Foundation{x=x,z=z,r=r,team=team};
        }
    }
}
