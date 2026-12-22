Shader "Tide/Modern/Tidemark"
{
    Properties
    {
        _Winter ("Original armour plate",2D)="white"{}
        _Fleet ("Identification strips",Color)=(.1,.3,.4,1)
        _Pose ("Odometer",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "../../FrostWeather.hlsl"
        #include "../../BattleWear.hlsl"
        TEXTURE2D(_Winter); SAMPLER(sampler_Winter);
        CBUFFER_START(UnityPerMaterial)
            half4 _Fleet;
        CBUFFER_END
        UNITY_INSTANCING_BUFFER_START(TrackDrive)
            UNITY_DEFINE_INSTANCED_PROP(float4,_Pose)
        UNITY_INSTANCING_BUFFER_END(TrackDrive)
        struct Vertex
        {
            float3 pos:POSITION;
            float3 norm:NORMAL;
            float4 color:COLOR;
            float2 uv:TEXCOORD0;
            float4 drive:TEXCOORD1;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct WorldPose {float3 p;float3 n;float2 wear;};
        WorldPose pose(Vertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            float4 inputPose=UNITY_ACCESS_INSTANCED_PROP(TrackDrive,_Pose);
            float3 p=v.pos, n=v.norm;
            int code=(int)(v.color.a*255+.5);
            // Wheel yz pivot and reciprocal rolling radius, in the chassis frame.
            if(code==3||code==5)
            {
                float s,c;
                sincos(v.drive.z*inputPose.x,s,c);
                float2x2 wheel=float2x2(c,-s,s,c);
                float2 hub=code==5?v.drive.xy/6.0:v.drive.xy;
                p.yz=hub+mul(wheel,p.yz-hub);
                n.yz=mul(wheel,n.yz);
            }
            if(code==4)
            {
                // Two rest-relative samples per shoe. A complete pitch maps
                // onto the next shoe without changing the number of instances.
                float phase=inputPose.y*2;
                p.yz+=v.drive.xy*min(phase,2-phase)+v.drive.zw*max(0,phase-1);
            }
            WorldPose o;
            o.wear=inputPose.zw;
            o.p=TransformObjectToWorld(p);
            o.n=TransformObjectToWorldNormal(n);
            return o;
        }
        ENDHLSL
        Pass
        {
            Name "Armour"
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ _TIDE_STUDIO
            #pragma multi_compile_instancing
            #pragma instancing_options nolightprobe nolightmap
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            struct Vary
            {
                float4 clip:SV_POSITION;
                float3 w:TEXCOORD0;
                float3 n:TEXCOORD1;
                float3 rest:TEXCOORD2;
                float2 uv:TEXCOORD3;
                float4 paint:TEXCOORD4;
                float2 wear:TEXCOORD5;
            };
            Vary vert(Vertex v)
            {
                WorldPose a=pose(v);
                Vary o;
                o.w=a.p;o.clip=TransformWorldToHClip(a.p);o.n=a.n;
                o.rest=v.pos*6;o.uv=v.uv;o.paint=v.color;
                o.wear=a.wear;
                return o;
            }
            half4 frag(Vary o):SV_Target
            {
                half3 n=normalize(o.n);
                int k=(int)(o.paint.a*255+.5);
                half3 plate=SAMPLE_TEXTURE2D(_Winter,sampler_Winter,o.uv).rgb;
                half3 base=(k==1||k==2||k>=5)?plate:pow(max(o.paint.rgb,.001.xxx),2.2);
                // Paint only a slim pair of field-recognition marks on the
                // forward fenders. Keep the photographed number and wash intact.
                float3 p=o.rest;
                float2 border=abs(float2(abs(p.x)-1.304,p.z-2.445))-float2(.248,.089);
                float aa=clamp(fwidth(p.z)*.55,.003,.069);
                float strip=(1-smoothstep(-aa,aa,max(border.x,border.y)))*smoothstep(1.10,1.26,p.y);
                if(k==1)base=lerp(base,_Fleet.rgb*(.76+base.g),.86*strip);
                if(k==7)
                {
                    // A narrow service stripe across the forward deck or wing.
                    float stripe=(1-smoothstep(.094,.125,abs(p.z-1.66)))*
                        smoothstep(.4,.78,abs(p.x))*smoothstep(.25,.65,n.y);
                    base=lerp(base,_Fleet.rgb*(.64+base.g),.74*stripe);
                }
                float dirt=saltField(p.xz*6.13+p.y*3.8);
                half rough=(k==3||k==4)?.76:.62;
                half metal=(k==3||k==4)?.23:.18;
                BattleWear(base,rough,metal,p,o.wear,dirt);
                float occlusion=k==1||(k>=3&&k<=5)?lerp(.55,1,smoothstep(0,.92,p.y)):1;
                half3 lit=northLight(base*(.957+.085*dirt),o.w,n,rough,metal,occlusion,o.clip,0);
                #ifdef _TIDE_STUDIO
                return half4(lit,1);
                #else
                return half4(seaMist(lit,discovery(o.w),o.w.xz),1);
                #endif
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags {"LightMode"="ShadowCaster"}
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex shadow
            #pragma fragment silent
            #pragma multi_compile_instancing
            #pragma instancing_options nolightprobe nolightmap
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;
            float4 shadow(Vertex v):SV_POSITION
            {
                WorldPose a=pose(v);
                float3 light=_LightDirection;
                #ifdef _CASTING_PUNCTUAL_LIGHT_SHADOW
                light=normalize(_LightPosition-a.p);
                #endif
                float4 c=TransformWorldToHClip(ApplyShadowBias(a.p,a.n,light));
                #if UNITY_REVERSED_Z
                c.z=min(c.z,c.w*UNITY_NEAR_CLIP_VALUE);
                #else
                c.z=max(c.z,c.w*UNITY_NEAR_CLIP_VALUE);
                #endif
                return c;
            }
            half4 silent():SV_Target{return 0;}
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags {"LightMode"="DepthOnly"}
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex depth
            #pragma fragment outputDepth
            #pragma multi_compile_instancing
            #pragma instancing_options nolightprobe nolightmap
            float4 depth(Vertex v):SV_POSITION{return TransformWorldToHClip(pose(v).p);}
            half outputDepth(float4 clip:SV_POSITION):SV_Target{return clip.z;}
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags {"LightMode"="DepthNormals"}
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vNormal
            #pragma fragment fNormal
            #pragma multi_compile_instancing
            #pragma instancing_options nolightprobe nolightmap
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct NormalOut{float4 clip:SV_POSITION;float3 n:TEXCOORD0;};
            NormalOut vNormal(Vertex v)
            {
                WorldPose a=pose(v);NormalOut o;o.clip=TransformWorldToHClip(a.p);o.n=a.n;return o;
            }
            half4 fNormal(NormalOut i):SV_Target
            {
                float3 normal=normalize(i.n);
                #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct=PackNormalOctQuadEncode(normal);
                return half4(PackFloat2To888(saturate(oct*.5+.5)),0);
                #else
                return half4(normal,0);
                #endif
            }
            ENDHLSL
        }
    }
}
