#ifndef TIDE_BATTLE_WEAR
#define TIDE_BATTLE_WEAR

// Projection in model metres keeps the scar pattern attached during motion.
// The phase is per entity, independent of frame rate, hit count and LOD.
void BattleWear(inout half3 albedo,inout half rough,inout half metal,
                float3 p,float2 state,float detail)
{
    UNITY_BRANCH if(state.x>.0001)
    {
        float severity=saturate(state.x);
        float2 uv=float2(p.x+.31*p.y+.17*p.z,p.z+.79*p.y-.16*p.x);
        uv+=state.y*float2(11.287,29.431);
        float field=saltField(uv*.64)*.76+saltField(uv*2.48)*.24;
        float fleck=saturate(detail);
        float head=field+.11*(fleck-.5)+.56*severity;
        float soot=smoothstep(.69,1.02,head)*smoothstep(0,.3,severity);
        float burnt=smoothstep(.97,1.16,head);
        float crack=abs(field+.044*fleck-.652);
        float edge=(1.-smoothstep(.002,.018,crack))*smoothstep(.12,.58,severity);
        float exposed=saturate(edge+.45*step(.75,fleck)*soot)*(1.-burnt);
        half3 ash=lerp(half3(.063,.042,.026),half3(.012,.011,.011),burnt);
        albedo=lerp(albedo,ash,saturate(.93*soot+.09*severity));
        albedo=lerp(albedo,half3(.181,.157,.121),exposed);
        metal=lerp(metal,.053h,soot);
        metal=lerp(metal,.66h,exposed);
        rough=lerp(rough,.91h,soot);
        rough=lerp(rough,.478h,exposed);
    }
}
#endif
