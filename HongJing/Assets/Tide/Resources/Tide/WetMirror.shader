Shader "Tide/WetMirror"
{
    Properties { _Fleet("Fleet",Color)=(0.04,0.48,0.55,1) }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent-115" "RenderType"="Transparent"}
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Front
            // Project one translucent silhouette per pixel. Low stencil bit is reserved
            // by this pass on the game camera and cleared together with camera depth.
            Stencil { Ref 1 ReadMask 1 WriteMask 1 Comp NotEqual Pass Replace }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "QuayFilm.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Fleet;
            CBUFFER_END
            float4 _Chart;
            float _Harbour;
            TEXTURE2D(_Known); SAMPLER(sampler_Known);
            TEXTURE2D(_PaintPatina); SAMPLER(sampler_PaintPatina);
            TEXTURE2D(_WetCoast); SAMPLER(sampler_WetCoast);
            struct Input { float4 pos:POSITION; float3 normal:NORMAL; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Data {float4 clip:SV_POSITION; float3 world:TEXCOORD0; half4 shade:COLOR;};
            Data vert(Input i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Data o;
                float3 p=TransformObjectToWorld(i.pos.xyz);
                float3 n=SafeNormalize(TransformObjectToWorldNormal(i.normal,false));
                float3 eye=UNITY_MATRIX_V[2].xyz;
                float h=p.y;
                p.xz+=eye.xz*(p.y/max(.14,eye.y));
                p.y=.014;
                o.clip=TransformWorldToHClip(p);
                o.world=float3(p.x,h,p.z);
                float sun=saturate(dot(n,float3(-.84,.52,-.27)));
                half3 base=i.color.rgb*i.color.rgb;
                if(i.color.a>.28 && i.color.a<.72)base*=_Fleet.rgb;
                base*=half3(.163,.22,.269)+half3(.582,.362,.241)*sun;
                if(i.color.a<.2)base=i.color.rgb*2.23;
                o.shade=half4(base+.009,lerp(.652,.092,saturate((h-.117)*.225)));
                return o;
            }
            half4 frag(Data i):SV_Target
            {
                float2 p=i.world.xz;
                float2 uv=(p+.5)*_Chart.xy;
                float vis=smoothstep(.64,.93,SAMPLE_TEXTURE2D(_Known,sampler_Known,uv).r);
                vis*=1-smoothstep(.27,.49,SAMPLE_TEXTURE2D(_WetCoast,sampler_WetCoast,uv).r);
                float haze=variation(p*.094+_Harbour);
                float grain=variation(p*.57+1.53);
                float grit=variation(p*2.87);
                float dust=SAMPLE_TEXTURE2D(_PaintPatina,sampler_PaintPatina,p/12).g;
                float drift=SAMPLE_TEXTURE2D(_PaintPatina,sampler_PaintPatina,distortFilm(p)*.53+.23).r;
                float damp=filmDepth(grain,haze,drift,grit,dust);
                float opacity=i.shade.a*vis*mirrorArea(damp)*saturate(.386+.689*grit+.723*dust);
                clip(opacity-.022);
                return half4(i.shade.rgb,opacity);
            }
            ENDHLSL
        }
    }
}
