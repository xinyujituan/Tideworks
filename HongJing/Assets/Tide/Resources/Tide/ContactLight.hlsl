#ifndef TIDE_CONTACT_LIGHT
#define TIDE_CONTACT_LIGHT
// Compact light list shared by the road film, ceramic panels and visible structures.
// xyz position + linear intensity, linear tint + inverse radius squared.
float _TideLightCount;
float4 _TideLightPos[4];
float4 _TideLightTint[4];
half3 TideLight(float3 world,float3 normal,float3 eye,float gloss,half3 albedo)
{
    float3 add=0;
    [loop] for(int j=0;j<(int)_TideLightCount;j++)
    {
        float3 delta=_TideLightPos[j].xyz-world;
        float dist=dot(delta,delta);
        float fade=saturate(1-dist*_TideLightTint[j].w);
        float3 l=delta*rsqrt(max(.025,dist));
        float incidence=saturate(dot(normal,l));
        float spec=saturate(dot(SafeNormalize(eye+l),normal));
        spec=spec*spec;spec*=spec;spec*=spec;spec*=spec;
        float3 strength=_TideLightTint[j].rgb*(_TideLightPos[j].w*fade*fade/(.81+.86*dist));
        add+=strength*((albedo+.058)*(.094+incidence*.91)+gloss*spec*incidence);
    }
    return min(2.95.xxx,add);
}
#endif
