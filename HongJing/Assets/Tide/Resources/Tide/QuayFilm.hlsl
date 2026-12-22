#ifndef TIDE_QUAY_FILM
#define TIDE_QUAY_FILM
float hash21(float2 p)
{
    float3 p3=frac(float3(p.xyx)*.1031);
    p3+=dot(p3,p3.yzx+33.33);
    return frac((p3.x+p3.y)*p3.z);
}
float variation(float2 p)
{
    float2 b=floor(p), a=frac(p); a=a*a*(3-2*a);
    return lerp(lerp(hash21(b),hash21(b+float2(1,0)),a.x),lerp(hash21(b+float2(0,1)),hash21(b+1),a.x),a.y);
}

float filmDepth(float grain,float haze,float drift,float grit,float grainG)
{
    return grain*.19+haze*.39+drift*.72+grainG*.35+grit*.073;
}
float2 distortFilm(float2 p)
{
    return float2(p.x*.045-p.y*.112,p.x*.125+p.y*.046);
}
float mirrorArea(float wetNoise)
{
    return 1-smoothstep(.571,.674,wetNoise);
}
#endif
