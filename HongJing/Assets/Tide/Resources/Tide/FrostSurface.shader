Shader "Tide/FrostSurface"
{
    Properties
    {
        _Fleet ("Identification paint",Color)=(.26,.57,.72,1)
        _Weather ("Surface snow",Float)=1
        _Placement ("Construction preview",Float)=0
        [HideInInspector] _Pose ("Instance wear",Vector)=(0,0,0,0)
        [HideInInspector] _Cull("Cull",Float)=2
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            Cull [_Cull]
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "FrostWeather.hlsl"
            #include "BattleWear.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Fleet;
                float _Weather;
                float _Placement;
            CBUFFER_END
            UNITY_INSTANCING_BUFFER_START(BattleInstance)
                UNITY_DEFINE_INSTANCED_PROP(float4,_Pose)
            UNITY_INSTANCING_BUFFER_END(BattleInstance)
            struct Attributes
            {
                float3 pos:POSITION;float3 n:NORMAL;float4 color:COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 clip:SV_POSITION;float3 world:TEXCOORD0;float3 local:TEXCOORD1;
                float3 normal:TEXCOORD2;float4 color:TEXCOORD3;
                float3 face:TEXCOORD4;
                float2 wear:TEXCOORD5;
            };
            Output vert(Attributes a)
            {
                UNITY_SETUP_INSTANCE_ID(a);
                Output o;
                o.world=TransformObjectToWorld(a.pos);
                int material=(int)(a.color.a*255+.5);
                if(material==23||material==24)
                {
                    float phase=_Time.y*3.43-o.world.x*13.6+o.world.y*6;
                    o.world.z+=.042*sin(phase)+.014*cos(phase*2.5);
                    o.world.y+=.011*cos(phase*.7);
                }
                o.clip=TransformWorldToHClip(o.world);
                o.local=a.pos*6;
                o.face=a.n;
                o.wear=UNITY_ACCESS_INSTANCED_PROP(BattleInstance,_Pose).zw;
                o.normal=TransformObjectToWorldNormal(a.n);
                o.color=a.color;
                return o;
            }
            half4 frag(Output i, FRONT_FACE_TYPE front:FRONT_FACE_SEMANTIC):SV_TARGET
            {
                #ifdef _TIDE_STUDIO
                clip(i.world.y-11.988);
                float fog=1;
                #else
                float fog=discovery(i.world);
                #endif
                if(fog<.01)return half4(seaMist(0,fog,i.world.xz),1);
                int kind=(int)(i.color.a*255+.5);
                float3 n=normalize(i.normal)*IS_FRONT_VFACE(front,1.0,-1.0);
                float3 p=i.local;
                float3 side=abs(i.face);
                float2 uv=(side.y>max(side.x,side.z))?p.xz:float2(side.x>side.z?p.z:p.x,p.y);
                float2 detail=uv+float2(3.719,1.117);
                float2 slope=SAMPLE_TEXTURE2D(_PaintPatina,sampler_PaintPatina,detail*.321).rg;
                float grit=clamp((slope.x-.272)*6.25,-1.,1.);
                float scour=SAMPLE_TEXTURE2D(_PaintPatina,sampler_PaintPatina,uv*float2(.057,.038)+.3).r;
                float scaleFade=1.-smoothstep(.026,.11,max(fwidth(uv.x),fwidth(uv.y)));
                float abrasionNoise=clamp((scour-.265)*5.9,-1.,1.);
                float wool=saltField(uv*8.1)+.32*saltField(uv*26.6);
                float large=saltField(detail*.608);
                float patina=saturate(.18*wool+.68*large+.14*saturate(slope.r*4));
                half3 base=pow(max(.0006.xxx,i.color.rgb),2.2);
                half rough=.716,metal=.012,occlusion=1;
                float frost=0;
                float cold=_Weather*step(5.5,_Harbour);
                float upright=saturate(n.y);
                if(kind==0)
                {
                    float course=seam(uv.y,.325,.007);
                    float joint=seam(uv.x+.316*fmod(floor(uv.y/.325),2.),.598,.006);
                    half dry=lerp(.76,1.14,patina);
                    half drain=smoothstep(.5,.86,saltField(uv*float2(4.32,.51)))*(1-upright);
                    base*=dry*(1-.22*(course+joint)-.13*drain+.164*grit+.105*abrasionNoise);
                    rough=.85;
                }
                if(kind==1)
                {
                    float strip=floor(p.y/.164);
                    float planks=.858+.209*saltKey(float2(strip,0))+.097*saltField(uv*float2(.841,51.3));
                    base*=planks-.392*seam(p.y,.164,.008)-.31*seam(uv.x+saltKey(float2(strip,2))*3.2,4.27,.007);
                    base*=.849+.272*patina;
                    rough=.785;
                }
                if(kind==2)
                {
                    float ridge=seam(uv.x,.205,.017);
                    metal=.436;rough=.552;
                    base*=.629+.51*patina+ridge*.373+.14*grit+.081*abrasionNoise;
                    float melt=.44*saltField(p.xz*.593)+.28*saltField(p.xz*1.451)+.19*saltField(p.xz*4.66)+.09*saturate(slope.x*4);
                    frost=cold*smoothstep(.55,.82,upright)*smoothstep(.374,.55,melt+ridge*.033);
                    n=normalize(n+float3(.093,0,-.084)*ridge*(1-frost));
                }
                if(kind==3||kind==16)
                {
                    float reflectSky=smoothstep(-.38,.59,dot(n,float3(.482,.347,-.824)));
                    float pane=saltKey(floor(uv*float2(2.27,1.83)));
                    float facing=saturate(dot(n,normalize(UNITY_MATRIX_V[2].xyz)));
                    half glint=pow(1.-facing,4.);
                    base=base*(.361+.691*reflectSky)+half3(.026,.046,.057)*pane*reflectSky;
                    base+=half3(.102,.148,.184)*glint;
                    rough=.17;metal=.48;
                }
                if(kind==4){frost=cold;base=lerp(half3(.184,.197,.202),base,cold);}
                if(kind==5)
                {
                    rough=.846;
                    float leaf=saltField(uv*9.7+.33*wool);
                    float canopy=smoothstep(.29,.71,leaf);
                    float vein=smoothstep(.427,.661,wool*leaf);
                    base*=(.693+.496*patina)*(.727+.471*canopy);
                    base+=half3(.036,.063,.014)*vein*(.658+.376*upright);
                    n=normalize(n+float3(.323*(leaf-.5),.199*canopy,.247*(wool-.63)));
                }
                if(kind==6||kind==8||kind==10)
                {
                    if(kind==10)base=lerp(base*.53,_Fleet.rgb,.54);
                    rough=.418+.269*patina;
                    metal=kind==6?.739:.199;
                    base*=.767+.31*patina+.169*grit+.136*abrasionNoise;
                    if(kind==8){
                        float streak=saltField(uv*float2(14.62,.868));
                        base*=1.-.126*(1.-upright)*smoothstep(.48,.77,streak);
                        rough+=.11*streak;
                    }
                    frost=cold*smoothstep(.892,.995,upright)*smoothstep(.53,.71,patina)*.59;
                }
                if(kind==7){rough=.827;metal=0; base*=.827+.231*patina;}
                if(kind==11)
                {
                    float nap=.56*saltField(uv*13)+.27*saltField(uv*38)+.17*saltField(uv*78);
                    base*=.65+.23*smoothstep(.31,.38,nap)+.38*smoothstep(.55,.59,nap);
                    rough=.884;metal=0;
                }
                if(kind==12)base*=1.09;
                if(kind==13||kind==17)
                {
                    // Exposed aggregate, rust and powder in the receiving bed.
                    float quarry=kind==17?1:0;
                    float spark=pow(saturate(saltField(uv*14.05)),4);
                    float grit=saltField(uv*30.43);
                    float seamLine=abs(saltField(uv*float2(.62,3.397)+.54*grit)-.583);
                    float vein=(1-smoothstep(.016,.047,seamLine))*quarry;
                    float stress=(.29+patina*.415+.31*grit+.33*wool);
                    base*=stress;
                    base+=vein*(.193+.664*spark)*half3(.43,.257,.053);
                    metal=quarry*(.073+.34*spark);
                    rough=.86-.237*quarry*spark;
                    frost=cold*smoothstep(.619,.973,upright)*smoothstep(.519,.719,patina+.071*grit)*(.933-quarry*.323);
                    n=normalize(n+float3(.275,.04,-.36)*(grit-.45));
                }
                if(kind==18)
                {
                    // Broad interrupted winter whitewash in model metres. Vary
                    // coverage by map, keeping the original kit's value and AO.
                    float2 d=float2(p.x+p.y*.69+.34*p.z,p.z-.53*p.y-.22*p.x);
                    float chip=saltField(d*11.7);
                    float wash=.69*saltField(d*float2(.87,1.13)+3.87)
                               +.19*saltField(d*2.64)+.08*chip+.04*wool;
                    wash+=(.04*grit+.068*abrasionNoise)*scaleFade;
                    float blur=clamp(fwidth(wash)*.29,.005,.059);
                    float edge=smoothstep(.531-blur,.542+blur,wash);
                    float chalk=smoothstep(.563-blur,.568+blur,wash+.062*(chip-.5));
                    half value=saturate(dot(base,half3(.23,.66,.11))*3.51+.24);
                    half3 pale=lerp(half3(.49,.503,.50),half3(.684,.702,.718),cold);
                    base*=lerp(half3(.6,.62,.616),half3(1.03,1.018,.976),smoothstep(.27,.36,wash));
                    base=lerp(base*.806,pale*(.51+.59*value),(.19*edge+.81*chalk)*lerp(.63,.97,cold));
                    float split=max(seam(uv.x,1.14,.007),seam(uv.y,.72,.006));
                    float abrasion=split*smoothstep(.45,.91,chip+.19*wool);
                    float2 seamDist=abs(frac(uv/float2(1.14,.72)+.5)-.5)*float2(1.14,.72);
                    float rivet=length(seamDist-.041);
                    float seat=(1-smoothstep(.017,.034,rivet))*scaleFade;
                    float boss=(1-smoothstep(.011,.016,rivet))*scaleFade;
                    base*=.754+.276*patina+.121*wool+.152*grit+.128*abrasionNoise-.355*split-.5*seat;
                    base+=abrasion*.071+boss*.073;
                    float scratch=step(.848,abrasionNoise)*step(.669,grit)*scaleFade;
                    base=lerp(base,half3(.227,.217,.196),scratch*.77);
                    // Use the object's baseline, not terrain height or the studio offset.
                    float dirt=.26*(1-smoothstep(.06,.84,p.y))*(1.-upright)*(.44+large);
                    base=lerp(base,half3(.076,.066,.054),dirt);
                    rough=.548+.164*patina+.09*dirt;metal=.214;
                    frost=cold*smoothstep(.904,.985,upright)*smoothstep(.553,.781,patina)*.451;
                }
                if(kind==25||kind==26)
                {
                    // Cool primer and seams in object space. The pattern follows the
                    // aircraft through banks and does not pick up the snow layer.
                    float2 skins=uv+float2(1.912,.331);
                    float course=seam(skins.y,.874,.009);
                    float panel=seam(skins.x+.23*floor(skins.y/.874),1.167,.008);
                    float wear=saltField(skins*float2(1.71,4.31));
                    float disruptive=smoothstep(.563,.617,saltField((p.xz+p.y*.371)*.609)*.823+.177*large);
                    base=kind==26?lerp(base*.31,_Fleet.rgb,.649):base*(1-.316*disruptive);
                    float lap=max(course,panel);
                    float fix=max(course*seam(uv.x,.153,.014),panel*seam(uv.y,.148,.014));
                    float burn=smoothstep(.42,.94,saltField(uv*float2(8.168,.731)));
                    base*=.854+.171*wear+.083*wool-.322*lap-.12*burn+.095*grit+.081*abrasionNoise;
                    base+=.059*fix;
                    metal=.275;rough=.469+.239*patina;
                }
                if(kind==19)
                {
                    float stitch=saturate(.6+.18*cos(uv.x*138)+.2*sin(uv.y*164));
                    base*=.509+.561*patina+.23*stitch;
                    rough=.901;
                    frost=cold*smoothstep(.749,.959,upright)*smoothstep(.561,.777,patina);
                }
                if(kind==20)
                {
                    base=lerp(base,half3(.086,.065,.047),.52*smoothstep(.36,.63,patina));
                    rough=.866;
                }
                if(kind==21)
                {
                    float3 sky=reflect(-normalize(_WorldSpaceCameraPos-i.world),n);
                    float horizon=smoothstep(-.21,.345,sky.y+.063*patina);
                    base=lerp(half3(.009,.013,.018),half3(.081,.147,.168),horizon);
                    base*=.714+.164*wool;
                    rough=.148;metal=.482;
                }
                if(kind==22)
                {
                    base*=.419+.636*patina;
                    rough=.84;
                    frost=cold*smoothstep(.61,.87,patina)*.842;
                }
                if(kind==23||kind==24)
                {
                    if(kind==23)base=lerp(base*.26,_Fleet.rgb,.935);
                    base*=.76+.22*wool;
                    rough=.918;
                }
                if(kind==14)
                {
                    base*=.44+.651*saltField(uv*float2(14,1.093))+.12*wool;
                    frost=cold*smoothstep(.48,.799,upright+.237*patina);
                }
                half3 snow=lerp(half3(.632,.636,.631),half3(.899,.892,.827),patina);
                base=lerp(base,snow,frost);
                rough=lerp(rough,.743,frost);metal*=1-frost;
                BattleWear(base,rough,metal,p,i.wear,.65*wool+.35*grit);
                frost*=1.-i.wear.x;
                occlusion*=lerp(.531,1.,smoothstep(.002,.131,i.world.y));
                float grain=(slope.x-.18)*.197+.037*(wool-.63);
                n=normalize(n+float3(grain,-grain*.26,(slope.y-.14)*.167));
                half3 col=northLight(base,i.world,n,rough,metal,occlusion,i.clip,frost);
                if(kind==9)col+=base*1.62;
                if(_Placement>.5)
                {
                    float dotPattern=frac(dot(floor(i.clip.xy),float2(.754877666,.569840296)));
                    clip(dotPattern-.342);
                    col=lerp(col,_Fleet.rgb*(.811+.349*upright),.71);
                }
                #ifdef _TIDE_STUDIO
                return half4(col,1);
                #else
                return half4(seaMist(col,fog,i.world.xz),1);
                #endif
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
