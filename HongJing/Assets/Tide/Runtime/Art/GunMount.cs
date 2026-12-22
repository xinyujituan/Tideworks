using System;
using Tide.Sim;

namespace Tide.Client
{
    // The gun and its mantlet share +Z as forward. Geometry is in model
    // metres. Only the display consumes this information. Never use hidden
    // entities or change an authoritative shot to fit a visual pose.
    internal readonly struct GunMount
    {
        public readonly float y,z,tipY,tipZ,sleeve;
        readonly float shaft,baseAngle;

        GunMount(float py,float pz,float my,float mz,float radius)
        {
            y=py; z=pz; tipY=my; tipZ=mz; sleeve=radius;
            float dz=mz-pz,dy=my-py;
            shaft=(float)Math.Sqrt(dz*dz+dy*dy);
            baseAngle=(float)Math.Atan2(dy,dz);
        }

        public static bool Hinged(Kind kind)=>kind==Kind.Runner||kind==Kind.Bastion||kind==Kind.Surge;
        // Axes measured at each shield. Never infer a pivot from mesh bounds.
        static GunMount MBT(float y,float z,bool mono=false) => mono
            ?new GunMount(y,z,.831552f,6.241963f,.31f)
            :new GunMount(y,z,.829f,6.198f,.38f);
        static readonly GunMount[] tanks={
            MBT(.585972f,1.430828f,true), MBT(.590427f,1.518109f,true),
            MBT(.605590f,1.555112f), MBT(.494948f,1.273272f),
            MBT(.495644f,1.322048f), MBT(.607125f,1.662931f),
            MBT(.496820f,1.402856f), MBT(.604728f,1.492939f),
            MBT(.497644f,1.458184f), MBT(.500381f,1.635088f),
            MBT(.496064f,1.351168f), MBT(.606290f,1.604693f)
        };
        public static GunMount For(Kind kind,int variant)
        {
            if(kind==Kind.Bastion)return tanks[variant];
            if(kind==Kind.Runner)return new GunMount(.454533f,1.204f,.65f,5.34f,.24f);
            if(kind==Kind.Surge)return variant==0?
                new GunMount(.920238f,1.136904f,2.218720f,6.657698f,.41f):
                new GunMount(.936549f,1.206255f,2.218720f,6.657698f,.41f);
            return default;
        }

        // Invert z'=pivot.z + L cos(elevation) - H sin(elevation).
        // The full stroke retracts towards the shield, so use maximum extension.
        public float Pitch(float allowedMetres)
        {
            if(allowedMetres>=tipZ)return 0;
            double ratio=Math.Min(1,Math.Max(0,(allowedMetres-z)/shaft));
            // Beyond 55 degrees all three detail levels are inside the
            // 124-unit hard envelope, independently of yaw and recoil.
            return Math.Min(55,Math.Max(0,(float)((Math.Acos(ratio)-baseAngle)*(180.0/Math.PI))));
        }

        public float Elevation(float reach,float metresToGrid,float last,float dt)
        {
            float limit=reach/metresToGrid;
            // Anticipate contact slightly. Clamp the inward stroke on a late
            // network correction, then lower the gun gradually in open ground.
            const float lead=.24f;
            if(limit>tipZ+lead)return Math.Max(0,last-80*dt);
            float target=Pitch(limit-lead);
            float eased=target>=last?Math.Min(target,last+110*dt):Math.Max(target,last-80*dt);
            return Math.Max(Pitch(limit),eased);
        }
    }
}
