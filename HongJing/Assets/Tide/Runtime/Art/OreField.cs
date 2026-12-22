using UnityEngine;
using Tide.Sim;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        readonly Mesh[] mineSet=new Mesh[4];
        void PrepareMines()
        {
            for(int i=0;i<mineSet.Length;i++)
            {
                string file="Tide/Frost/Quarry"+((i&1)!=0?"_Stock":"")+(i>=2?"_L":"");
                mineSet[i]=Resources.Load<Mesh>(file);
                if(!mineSet[i])throw new System.InvalidOperationException("未导入矿场 "+file);
            }
        }
        void OreField(EntityState e,V point,bool far,int clock,float pixel)
        {
            int lod=far||rig.Size>11?2:0;
            float fraction=Mathf.Clamp01((float)e.hp/Mathf.Max(1,e.maxHp));
            Coated(mineSet[lod],8+lod,0,point,Quaternion.identity,V.one);
            // Only the stored bulk mineral recedes. Retaining walls remain full height.
            bool empty=e.hp<=0;
            if(!empty)Coated(mineSet[lod+1],9+lod,0,point,Quaternion.identity,new V(1,.149f+.851f*fraction,1));
            var light=empty?Muted:Amber;
            if(lod==0)
            {
                air.Lamp(point+new V(.509f,.941f,-.491f),light,ReduceFlash?.342f:.53f+.23f*Mathf.Sin(clock*.223f+e.id),.195f,false);
                air.Lamp(point+new V(-1.142f,.566f,-.973f),light,.442f,.157f,false);
                air.Lamp(point+new V(.369f,.566f,-.973f),light,.442f,.157f,false);
            }
            if(HideSignals||rig.Size>18)return;
            var c=point+new V(0,.055f,-1.253f);
            float r=Mathf.Clamp(pixel*5.5f,.051f,.315f);
            markers.Ring(c,r*1.367f,.671f*r,Ink,4);
            markers.Ring(c,r,.43f*r,light,4);
        }
    }
}
