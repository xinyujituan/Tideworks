Shader "Tide/FieldKit"
{
    Properties
    {
        _Fleet ("Unit tape",Color)=(.16,.46,.59,1)
        _Drill ("Rifle drill",2D)="black"{}
        [PerRendererData]_Pose ("Anim",Vector)=(0,0,0,0)
        _Dress ("Gallery light",Float)=0
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "FrostWeather.hlsl"
        TEXTURE2D(_Drill); SAMPLER(sampler_Drill);
        CBUFFER_START(UnityPerMaterial)
            half4 _Fleet;
            float4 _Drill_TexelSize;
            float _Dress;
        CBUFFER_END
        UNITY_INSTANCING_BUFFER_START(DrillPalette)
            UNITY_DEFINE_INSTANCED_PROP(float4,_Pose)
        UNITY_INSTANCING_BUFFER_END(DrillPalette)
        struct Soldier
        {
            float3 pos:POSITION;
            float3 norm:NORMAL;
            half4 paint:COLOR;
            float4 weights:TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct WorldPose {float3 p;float3 n;half wounded;};
        float3x4 transformAt(float joint,float cycle)
        {
            float2 s=_Drill_TexelSize.xy;
            float2 p=(float2(joint*3,cycle)+.5)*s;
            float2 off=float2(s.x,0);
            return float3x4(SAMPLE_TEXTURE2D_LOD(_Drill,sampler_Drill,p,0),
                SAMPLE_TEXTURE2D_LOD(_Drill,sampler_Drill,p+off,0),
                SAMPLE_TEXTURE2D_LOD(_Drill,sampler_Drill,p+off*2,0));
        }
        float3x4 animated(float bone,float4 pose)
        {
            float3x4 a=transformAt(bone,pose.x);
            UNITY_BRANCH if(pose.z>.001)a=lerp(a,transformAt(bone,pose.y),pose.z);
            return a;
        }
        WorldPose skin(Soldier a)
        {
            UNITY_SETUP_INSTANCE_ID(a);
            float4 cmd=UNITY_ACCESS_INSTANCED_PROP(DrillPalette,_Pose);
            float3x4 mat=animated(floor(a.weights.x*255+.5),cmd);
            UNITY_BRANCH if(a.weights.z>.001)
                mat=lerp(mat,animated(floor(a.weights.y*255+.5),cmd),a.weights.z);
            WorldPose o;
            float3 p=mul(mat,float4(a.pos,1));
            float3 n=mul(mat,float4(a.norm,0));
            o.wounded=step(.5,cmd.w);
            // The quick-release belt pouch is a separate material on the same
            // draw. All depth and shadow passes share its trajectory.
            UNITY_BRANCH if(cmd.w>.5 && abs(a.paint.a*255-17)<.5)
            {
                float age=saturate(cmd.w-1);
                float fall=saturate(age*1.32);
                float3 pivot=float3(-.208,.961,.003)/6;
                float3 origin=mul(mat,float4(pivot,1));
                float3 delta=p-origin;
                float s,c;
                sincos(fall*1.525,s,c);
                delta.xy=float2(c*delta.x-s*delta.y,s*delta.x+c*delta.y);
                n.xy=float2(c*n.x-s*n.y,s*n.x+c*n.y);
                origin.xz+=float2(-.041,-.037)*fall;
                origin.y=lerp(origin.y,.015,fall*fall)+.012*fall*(1-fall);
                p=origin+delta*(1-smoothstep(.83,1,age));
            }
            o.p=TransformObjectToWorld(p);
            o.n=TransformObjectToWorldNormal(n);
            return o;
        }
        ENDHLSL
        Pass
        {
            Name "Regiment"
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
            struct Out
            {
                float4 clip:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;
                float3 rest:TEXCOORD2;half4 paint:TEXCOORD3;half wounded:TEXCOORD4;
            };
            Out vert(Soldier v)
            {
                WorldPose body=skin(v);
                Out o;o.clip=TransformWorldToHClip(body.p);o.w=body.p;o.n=body.n;
                o.rest=v.pos*6;o.paint=v.paint;o.wounded=body.wounded;
                return o;
            }
            half4 frag(Out o):SV_Target
            {
                half3 n=normalize(o.n);
                float3 q=o.rest;
                float2 coord=float2(q.x+.37*q.z+.144*q.y,q.y+q.z*.831-.357*q.x);
                half cold=step(5.5,_Harbour);
                float texel=max(length(ddx(coord)),length(ddy(coord)));
                float detail=1-smoothstep(.002,.018,texel);
                float weave=lerp(.5,saltField(coord*99),detail);
                float2 patches=floor(coord*162.0)*(1.0/162.0);
                float d=saltField(coord*13.8)+.401*saltField(patches*28.55)+.183*saltField(patches*68.4);
                float stain=smoothstep(.48,.58,d);
                half3 base=pow(max(o.paint.rgb,.001.xxx),2.2);
                int kind=(int)(o.paint.a*255+.5);
                half metal=0,rough=.79;
                if(kind==11||kind==17)
                {
                    // Cloth grain and winter oversmock are locked to the rest mesh.
                    half spot=smoothstep(.926,1.035,d);
                    half3 garment=base*lerp(half3(.51,.5,.435),half3(1.03,1.06,.975),stain);
                    half3 faded=lerp(garment,half3(.541,.548,.525),cold*.61*smoothstep(.047,.268,base.g));
                    base=lerp(faded,half3(.051,.055,.046),spot*.71);
                    half fold=smoothstep(.16,.67,saltField(coord*float2(32.1,6.23)));
                    float yarn=sin((q.x-q.y*.83+q.z)*1083)*sin((q.y+q.z*.31)*1113);
                    base*=.761+weave*.273+fold*.204+detail*.047*yarn;
                    rough=.879;
                }
                if(kind==10) {base=lerp(half3(.023,.026,.02),_Fleet.rgb,.71);rough=.584;}
                if(kind==6||kind==8)
                {
                    metal=kind==6?.64:.35;rough=.407+.127*weave;
                    base*=.78+.29*d;
                }
                if(kind==7)base*=.77+.44*weave;
                if(kind==3){base=lerp(half3(.01,.022,.025),half3(.082,.144,.152),saturate(n.y+.24));rough=.135;metal=.59;}
                if(kind==12){base*=half3(1.055,.934,.87);rough=.654;}
                if(kind==18){base*=.944+.131*weave;rough=.608;}
                // Scuffs stay on the outer sleeve and trouser fabric as the
                // soldier leans or turns. Leave badge and team dye legible.
                if(o.wounded>.5&&(kind==11||kind==7||kind==8))
                {
                    float3 sleeve=(q-float3(.276,1.338,.133))*float3(7,5,5);
                    float3 thigh=(q-float3(.147,.659,.071))*float3(7,4,5);
                    half scuff=smoothstep(.26,.79,d)*(1-smoothstep(.21,1.73,min(dot(sleeve,sleeve),dot(thigh,thigh))));
                    base=lerp(base,half3(.057,.039,.026)*(.52+weave),.91*scuff);
                }
                float dirt=(1-smoothstep(.007,.45,q.y+.098*weave))*smoothstep(.22,.77,d);
                base=lerp(base,half3(.088,.071,.047),.375*dirt);
                n=normalize(n+(weave-.5)*float3(.162,-.084,.119));
                float ao=lerp(.56,1,smoothstep(.005,.33,q.y));
                half3 lit=northLight(base,o.w,n,rough,metal,ao,o.clip,0);
                if(kind==10)lit+=base*.364;
                if(kind==3)
                {
                    half3 eye=GetWorldSpaceNormalizeViewDir(o.w);
                    half horizon=1-smoothstep(.04,.22,abs(reflect(-eye,n).y-.12));
                    half rim=1-saturate(dot(n,eye));
                    lit+=half3(.018,.055,.066)+half3(.112,.161,.167)*(horizon*.65+rim*rim);
                }
                if(kind==18)lit+=base*.214;
                if(_Dress>.5)return half4(lit,1);
                return half4(seaMist(lit,discovery(o.w),o.w.xz),1);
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
            float4 shadow(Soldier v):SV_POSITION
            {
                WorldPose a=skin(v);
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
            float4 depth(Soldier v):SV_POSITION{return TransformWorldToHClip(skin(v).p);}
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
            NormalOut vNormal(Soldier v)
            {
                WorldPose a=skin(v);NormalOut o;o.clip=TransformWorldToHClip(a.p);o.n=a.n;return o;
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
