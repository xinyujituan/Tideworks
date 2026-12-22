Shader "Tide/Signal"
{
    Properties { [Enum(UnityEngine.Rendering.CompareFunction)] _DepthTest("Depth comparison", Float) = 4 }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent-4" "RenderType"="Transparent"}
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_DepthTest]
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct In {float4 pos:POSITION;half4 tint:COLOR;};
            struct V {float4 clip:SV_POSITION;half4 tint:COLOR;};
            V vert(In i) {V o; o.clip=TransformObjectToHClip(i.pos.xyz); o.tint=half4(i.tint.rgb*i.tint.rgb*1.3,i.tint.a); return o;}
            half4 frag(V i):SV_TARGET {return i.tint;}
            ENDHLSL
        }
    }
}
