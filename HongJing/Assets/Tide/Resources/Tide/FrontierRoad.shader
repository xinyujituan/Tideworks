Shader "Tide/FrontierRoad"
{
    Properties
    {
        [NoScaleOffset] _DriftBase ("DriftBase",2D)="white"{}
        [NoScaleOffset] _DriftSlope ("DriftSlope",2D)="bump"{}
        [NoScaleOffset] _WheelBase ("WheelBase",2D)="white"{}
        [NoScaleOffset] _WheelSlope ("WheelSlope",2D)="bump"{}
        [NoScaleOffset] _SlushBase ("SlushBase",2D)="white"{}
        [NoScaleOffset] _SlushSlope ("SlushSlope",2D)="bump"{}
        [NoScaleOffset] _TarBase ("TarBase",2D)="white"{}
        [NoScaleOffset] _TarSlope ("TarSlope",2D)="bump"{}
        [NoScaleOffset] _ThatchBase ("ThatchBase",2D)="white"{}
        [NoScaleOffset] _ThatchSlope ("ThatchSlope",2D)="bump"{}
        _Rock ("Salt shingle",2D)="white"{}
        _Concrete("Concrete",2D)="gray"{}
        _Grain("Shingle normals",2D)="bump"{}
        _Cast("Concrete normals",2D)="bump"{}
        _Road("Service lanes",2D)="black"{}
        _Coast("Coast",2D)="black"{}
        _Grid("Grid",Float)=0
        _Open("Open flats",Float)=0
        _Closing("Rising water",Float)=0
        _Basin("Basin",Float)=0
        [HideInInspector] _Cull("Cull",Float)=2
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half _Grid;
            half _Open;
            half _Closing;
            half _Basin;
            CBUFFER_END
            TEXTURE2D(_Road); SAMPLER(sampler_Road);
            TEXTURE2D(_Coast);
            TEXTURE2D(_Concrete);
            TEXTURE2D(_Cast); SAMPLER(sampler_Coast);
            TEXTURE2D(_DriftBase);
            TEXTURE2D(_DriftSlope);
            TEXTURE2D(_WheelBase);
            TEXTURE2D(_WheelSlope);
            TEXTURE2D(_SlushBase);
            TEXTURE2D(_SlushSlope);
            TEXTURE2D(_TarBase);
            TEXTURE2D(_TarSlope);
            TEXTURE2D(_ThatchBase);
            TEXTURE2D(_ThatchSlope);
            SAMPLER(sampler_ThatchBase);
            SAMPLER(sampler_ThatchSlope);
            struct Input {float4 pos:POSITION;};
            struct Data {float4 clip:SV_POSITION; float3 world:TEXCOORD0;};
            Data vert(Input v)
            {
                Data o; o.world=TransformObjectToWorld(v.pos.xyz);
                o.clip=TransformWorldToHClip(o.world); return o;
            }
            #include "FrostWeather.hlsl"
            float2 weave(float2 p,float2 v){return float2(dot(p,v),dot(p,float2(-v.y,v.x)));}
            float mark(float d,float width,float aa){return 1.-smoothstep(width-aa,width+aa,d);}
            // Evaluate surfaces in metres. Each scan keeps the same orientation as its normal map.
            half4 frag(Data i):SV_TARGET
            {
                float2 p=i.world.xz,metres=p*6;
                float2 uv=(p+.5)*_Chart.xy;
                float2 edge=min(p+.5,_Chart.zw-.5-p);
                half fog=discovery(i.world)*smoothstep(-11.,-.7,min(edge.x,edge.y));
                if(fog<.01)return half4(seaMist(0,fog,p),1);
                float4 chart=SAMPLE_TEXTURE2D(_Coast,sampler_Coast,uv);
                float4 field=SAMPLE_TEXTURE2D(_Road,sampler_Road,uv);
                float aa=max(.003,max(fwidth(p.x),fwidth(p.y))*.54);
                float edgeD=(field.r*255-128)*(1./76.);
                float offset=(field.g*255-128)*(1./64.);
                float across=abs(offset);
                float shoulderD=(field.a*255-75)*(1./132.);
                float straight=smoothstep(-.021,.137,shoulderD);
                float2 sodUV=weave(metres,float2(.821,.571))*.177;
                float2 topUV=weave(metres,float2(.974,-.226))*.275;
                float2 tarUV=weave(metres,float2(.834,-.551))*.228;
                half3 sod=SAMPLE_TEXTURE2D(_ThatchBase,sampler_ThatchBase,sodUV).rgb;
                half3 grit=SAMPLE_TEXTURE2D(_SlushBase,sampler_ThatchBase,topUV).rgb;
                half3 pitch=SAMPLE_TEXTURE2D(_TarBase,sampler_ThatchBase,tarUV).rgb;
                half3 paving=SAMPLE_TEXTURE2D(_Concrete,sampler_ThatchBase,metres*.185).rgb;
                float2 turfN=weave(UnpackNormal(SAMPLE_TEXTURE2D(_ThatchSlope,sampler_ThatchSlope,sodUV)).xy,float2(.821,-.571));
                float2 gritN=weave(UnpackNormal(SAMPLE_TEXTURE2D(_SlushSlope,sampler_ThatchSlope,topUV)).xy,float2(.974,.226));
                float2 pitchN=weave(UnpackNormal(SAMPLE_TEXTURE2D(_TarSlope,sampler_ThatchSlope,tarUV)).xy,float2(.834,.551));
                float2 flagN=UnpackNormal(SAMPLE_TEXTURE2D(_Cast,sampler_ThatchSlope,metres*.185)).xy;
                float belts=saltField(p*.117);
                float blot=saltField(p*.497+belts*.468);
                float brush=saltField(p*1.63+blot*.491);
                float chips=saltField(p*9.08+.37*gritN);
                float band=.403*belts+.33*blot+.167*brush+.1*chips;
                float scratch=.047*gritN.x+.027*(chips-.5);
                float grain=saturate(.5+.77*(sod.g-.135)+.38*(brush-.49)+.102*turfN.x);
                float soil=smoothstep(.254,.627,band+.063*gritN.y);
                half3 olive=lerp(half3(.047,.066,.033),half3(.232,.205,.093),soil);
                half3 fieldGrass=olive*(.373+.822*grain+.163*brush)+sod*half3(.221,.264,.144);
                half3 gravel=(half3(.078,.066,.054)+grit*half3(.316,.269,.201)+sod*half3(.46,.352,.271))*(.797+.373*blot);
                float foundation=smoothstep(.033,.572,chart.b+.064*gritN.x+.118*(chips-.51));
                float roughEdge=smoothstep(-.014,.78,1.-chart.a);
                float dirt=saturate(roughEdge+.788*foundation+.529*(1-smoothstep(.238,.49,band))+
                    (1-smoothstep(.117,.561,edgeD+.11*(brush-.49)+scratch)));
                float grainy=saltField(metres*2.566+gritN*.35);
                float cap=1.-smoothstep(.064,.19,abs(band-.44)+.071*gritN.x);
                float rut=mark(abs(abs(edgeD-.326-.065*blot)-.162),.058,aa+.041)*straight;
                float turns=mark(abs(length(p-79.)-3.49+.048*(chips-.52)),.141,aa+.066);
                half3 ground=lerp(fieldGrass,gravel,dirt);
                ground*=(.773+.421*grainy+.058*brush)*(1.-(.158*rut+.145*turns)*(.5+.49*cap));
                float2 slope=lerp(turfN*.751+gritN*.127,gritN*.74+turfN*.16,dirt);
                // Precast pads and working aprons fade to gravel outside occupied plots.
                float yard=smoothstep(.107,.87,max(chart.r,chart.b)+.22*(brush-.52)+scratch);
                float seams=max(seam(metres.x+1,4.5,.015),seam(metres.y-1,6,.019));
                float batch=saltKey(floor((metres+float2(1,-1))/float2(4.5,6)));
                half3 cast=half3(.083,.083,.079)+paving*half3(.464,.438,.399);
                cast*=(.707+.235*batch+.207*blot)*(1.-.391*seams);
                float stain=smoothstep(.52,.799,band+.093*gritN.x);
                cast*=1.-.297*stain;
                ground=lerp(ground,cast*(.934+.128*grainy-.117*turns),yard);
                slope=lerp(slope,flagN*.537+gritN*.136,yard);
                // Across the junction the perpendicular carriageway suppresses both
                // longitudinal markings. This also keeps clipped end caps unpainted.
                float depth=edgeD+scratch*.67;
                float road=mark(depth,0,.023+aa);
                float lip=mark(abs(edgeD-.063+scratch*.133),.058,aa+.008)*straight;
                float channel=mark(abs(depth+.009),.029,aa+.007)*straight;
                float main=smoothstep(.972,1.18,across-edgeD);
                float slip=abs(across+(.53-blot)*.112+(brush-.491)*.023);
                float axle=abs(slip-lerp(.391,.641,main));
                float polished=mark(abs(axle-.143),.063,.058+aa)*straight;
                half3 asphalt=half3(.032,.036,.041)+pitch*half3(.98,1.04,1.096);
                asphalt*=.798+.162*blot+.213*chips+.213*brush-.182*polished;
                float fleck=smoothstep(.19,.62,brush*.427+chips*.317+.197*blot+.183*gritN.y);
                float yellow=mark(across,.022,aa)*smoothstep(.42,.60,field.b);
                float outer=mark(abs(edgeD+.133),.017,aa);
                float crossing=mark(abs(shoulderD-.427),.204,aa)*seam(offset,.185,.048);
                float stopLine=mark(abs(shoulderD-.734),.038,aa);
                float2 loc=min(abs(p-88.),abs(abs(p-88.)-9.));
                float junction=1.-smoothstep(2.23,2.74,max(loc.x,loc.y));
                float urban=max(smoothstep(.26,.78,chart.r),junction);
                float paint=saturate(outer+(.713*crossing+.741*stopLine)*urban)*straight;
                asphalt=lerp(asphalt,half3(.712,.639,.505),paint*fleck*.64);
                asphalt=lerp(asphalt,half3(.73,.426,.119),yellow*straight*fleck*.81);
                float wet=smoothstep(.537,.818,.592*band+.228*brush+.18*chips+.109*gritN.x);
                asphalt*=1.-.27*wet;
                ground=lerp(ground,asphalt,road);
                ground=lerp(ground,cast*(1.-.327*seam(metres.x+metres.y,.937,.018)),lip*.864);
                ground*=1.-.52*channel;
                slope=lerp(slope,pitchN*.54+gritN*.126,road);
                float occlusion=(.497+.503*chart.a)*(1.-.186*foundation);
                half rough=lerp(.846-yard*.092,.74-.29*wet-.066*polished,road);
                float3 n=normalize(float3(slope.x,1,slope.y));
                half3 col=northLight(ground,i.world,n,rough,0,occlusion,i.clip,0);
                if(_Grid>.5)
                {
                    float cell=max(abs(frac(p.x+.5)-.5),abs(frac(p.y+.5)-.5));
                    col=lerp(col,half3(.023,.311,.265),smoothstep(.481-aa,.5,cell)*.754);
                }
                return half4(seaMist(col,fog,p),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
