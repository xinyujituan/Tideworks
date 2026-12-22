#ifndef TIDE_NORTH
#define TIDE_NORTH
#include "ContactLight.hlsl"
float4 _Chart;
float _Harbour;
TEXTURE2D(_Known); SAMPLER(sampler_Known);
TEXTURE2D(_PaintPatina); SAMPLER(sampler_PaintPatina);

float saltKey(float2 p)
{
    float3 q=frac(p.xyx*float3(.11371,.11731,.10757));
    q+=dot(q,q.zxy+19.19);
    return frac((q.x+q.y)*q.z);
}
float saltField(float2 p)
{
    float2 j=floor(p),f=frac(p);f=f*f*(3-2*f);
    return lerp(lerp(saltKey(j),saltKey(j+float2(1,0)),f.x),
                lerp(saltKey(j+float2(0,1)),saltKey(j+1),f.x),f.y);
}
half discovery(float3 p)
{
    float2 u=(p.xz+.5)*_Chart.xy;
    return SAMPLE_TEXTURE2D(_Known,sampler_Known,u).r;
}
half3 seaMist(half3 lit,half known,float2 ground)
{
    half3 veil=half3(.009,.016,.027)+half3(.010,.014,.017)*saltField(ground*.12);
    half3 prior=lerp(dot(lit,half3(.24,.64,.12)).xxx,lit,.44)*half3(.24,.28,.357);
    return lerp(lerp(veil,prior,smoothstep(.027,.395,known)),lit,smoothstep(.405,.968,known));
}
float seam(float x,float span,float width)
{
    float d=abs(frac(x/span+.5)-.5)*span;
    float a=max(.0004,fwidth(x)*.55);
    return (1-smoothstep(width-a,width+a,d))*(1-smoothstep(.47,1.,a/span));
}
half3 northLight(half3 albedo,float3 w,float3 n,half rough,half metal,half occ,float4 sp,half cover)
{
    #ifdef _TIDE_STUDIO
    float3 l=normalize(UNITY_MATRIX_V[2].xyz*.68+UNITY_MATRIX_V[1].xyz*.87-UNITY_MATRIX_V[0].xyz*.64+float3(0,.33,0));
    #else
    Light sun=GetMainLight();
    float3 l=sun.direction;
    #endif
    float3 v=normalize(UNITY_MATRIX_V[2].xyz);
    float3 h=SafeNormalize(l+v);
    half nl=saturate(dot(l,n));
    half nv=saturate(dot(n,v));
    half nh=saturate(dot(n,h));
    half vh=saturate(dot(v,h));
    #ifdef _TIDE_STUDIO
    half shadow=1;
    #else
    half shadow=MainLightRealtimeShadow(TransformWorldToShadowCoord(w+n*.006));
    #endif
    half3 sky=lerp(half3(.205,.193,.184),half3(.377,.452,.626),saturate(n.y*.77+.24));
    half3 beam=half3(1.43,1.246,1.032);
    half3 f0=lerp(half3(.039,.039,.039),albedo,metal);
    float a2=max(.004,rough*rough*rough*rough);
    float d=(nh*nh*(a2-1)+1);
    float D=a2/(3.1416*d*d+.00001);
    float k=(rough+1)*(rough+1)*.125;
    float Vis=.25/((nl*(1-k)+k)*(nv*(1-k)+k)+.001);
    float edge=pow(1-vh,5);
    half3 F=f0+(1-f0)*edge;
    half3 lit=albedo*(1-.77*metal)*(sky+beam*nl*shadow);
    lit+=beam*F*min(4.3,D*Vis)*nl*shadow;
    float3 r=reflect(-v,n);
    half3 env=lerp(half3(.217,.193,.152),half3(.604,.739,.883),smoothstep(-.16,.24,r.y));
    lit+=env*lerp(f0,1.0.xxx,pow(1-nv,5))*(1-rough*.79);
    lit+=cover*half3(.064,.049,.035)*nl*shadow;
    #if defined(_SCREEN_SPACE_OCCLUSION)
    AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(sp),false);
    occ*=lerp(ao.indirectAmbientOcclusion,ao.directAmbientOcclusion,.26);
    #endif
    #ifdef _TIDE_STUDIO
    float3 backlight=normalize(UNITY_MATRIX_V[0].xyz+.47*UNITY_MATRIX_V[1].xyz-.77*v);
    half rim=saturate(dot(n,backlight));
    lit+=half3(.386,.579,.82)*(rim*rim)*(.114+.39*saturate(n.y+.57)+.319*metal);
    #else
    if(_TideLightCount>.5)lit+=TideLight(w,n,v,1-rough*.75,albedo);
    #endif
    lit*=occ;
    #ifndef _TIDE_STUDIO
    // Low graphics uses an LDR target. Compress the sunlit snow shoulder
    // before quantisation so bright roofs still carry surface detail.
    if(cover>.001 && _Harbour>5.5)
    {
        float peak=max(lit.r,max(lit.g,lit.b));
        float excess=max(0,peak-.657);
        float shaped=.657+excess/(1.+excess*3.53);
        lit*=lerp(1.,min(1.,shaped/max(peak,.001)),saturate(cover*2.75));
    }
    #endif
    return lit;
}
#endif
