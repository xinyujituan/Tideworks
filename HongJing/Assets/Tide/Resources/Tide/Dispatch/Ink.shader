Shader "Tide/UI/Enamel"
{
    Properties
    {
        [PerRendererData] _MainTex("Sheet",2D)="white"{}
        _StencilComp("Stencil Comparison", Float)=8
        _Stencil("Stencil ID", Float)=0
        _StencilOp("Stencil Operation",Float)=0
        _StencilWriteMask("Stencil Write Mask",Float)=255
        _StencilReadMask("Stencil Read Mask",Float)=255
        _ColorMask("Color Mask",Float)=15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct Record { float4 pos:POSITION; half4 tint:COLOR; float2 uv:TEXCOORD0; };
            struct Raster { float4 pos:SV_POSITION; half4 tint:COLOR; float2 uv:TEXCOORD0; float2 local:TEXCOORD1; };
            sampler2D _MainTex;
            float4 _ClipRect;
            Raster vert(Record v)
            {
                Raster o;
                o.pos=UnityObjectToClipPos(v.pos);
                o.uv=v.uv;
                o.local=v.pos.xy;
                o.tint=v.tint;
                return o;
            }
            half4 frag(Raster i):SV_Target
            {
                half3 surface=tex2D(_MainTex,i.uv).rgb;
                // The enamel plates have a dark blue studio backdrop.
                // Keep their metal shadows while feathering the surrounding blue.
                #ifdef UNITY_COLORSPACE_GAMMA
                    half edge=max(max(surface.r,surface.g-.038h),surface.b-.076h);
                    half opacity=smoothstep(.048h,.158h,edge);
                #else
                    half edge=max(max(surface.r,surface.g-.0038h),surface.b-.009h);
                    half opacity=smoothstep(.004h,.022h,edge);
                #endif
                #ifdef UNITY_UI_CLIP_RECT
                    opacity*=UnityGet2DClipping(i.local,_ClipRect);
                #endif
                return half4(surface*i.tint.rgb*(1.08h),i.tint.a*opacity);
            }
            ENDCG
        }
    }
}
