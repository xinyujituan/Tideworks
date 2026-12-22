Shader "Tide/InspectionShadow"
{
    Properties
    {
        _Spread ("Diffusion and opacity", Vector)=(.15,.6,0,0)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-100"}
        Pass
        {
            Tags {"LightMode"="SRPDefaultUnlit"}
            ZWrite Off ZTest LEqual Cull Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vs
            #pragma fragment ps
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Spread;
            CBUFFER_END
            struct Out { float4 pos:SV_POSITION; float2 q:TEXCOORD0; };
            Out vs(float3 v:POSITION)
            {
                Out o; o.pos=TransformObjectToHClip(v);
                o.q=v.xz; return o;
            }
            half4 ps(Out i):SV_Target
            {
                float2 q=abs(i.q);
                float d=lerp(length(q),max(q.x,q.y),_Spread.z);
                float density=1.-smoothstep(_Spread.x,.971,d);
                float contact=1.-smoothstep(_Spread.x*.381,.576,d);
                return half4(0,0,0,_Spread.y*(density*density*.624+contact*.376));
            }
            ENDHLSL
        }
    }
}
