Shader "Tide/SnowRoad"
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
            TEXTURE2D(_Coast); SAMPLER(sampler_Coast);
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
            SAMPLER(sampler_DriftBase);
            SAMPLER(sampler_DriftSlope);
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
                float aa=max(.001,fwidth(p.x)*.51);
                float2 crossroad=clamp(round(p/16),1.,3.)*16;
                float2 toLane=p-crossroad;
                float2 lanes=abs(toLane);
                bool north=lanes.x<=lanes.y;
                float which=north?crossroad.x:crossroad.y;
                float signedDist=north?toLane.x:toLane.y;
                float distance=abs(signedDist);
                float across=max(lanes.x,lanes.y);
                float along=north?p.y:p.x;
                float width=which==32?.908:.751;
                float2 xz=weave(metres,float2(.821,.571));
                float2 up=weave(metres,float2(.968,-.251));
                float2 dust=xz*.294+float2(1.35,-3.6),packed=up*.37;
                half3 slush=SAMPLE_TEXTURE2D(_SlushBase,sampler_DriftBase,packed).rgb;
                half3 chips=SAMPLE_TEXTURE2D(_DriftBase,sampler_DriftBase,dust).rgb;
                half3 earth=SAMPLE_TEXTURE2D(_ThatchBase,sampler_DriftBase,metres*.32).rgb;
                float2 frost=UnpackNormal(SAMPLE_TEXTURE2D(_SlushSlope,sampler_DriftSlope,packed)).xy;
                float2 chipN=UnpackNormal(SAMPLE_TEXTURE2D(_DriftSlope,sampler_DriftSlope,dust)).xy;
                float2 mulch=UnpackNormal(SAMPLE_TEXTURE2D(_ThatchSlope,sampler_DriftSlope,metres*.32)).xy;
                frost=weave(frost,float2(.968,.251));
                chipN=weave(chipN,float2(.821,-.571));
                float wide=saltField(p*.213+.23);
                float sway=saltField(p*.763+wide*1.076);
                float medium=saltField(p*2.412+.367*sway);
                float grains=saltField(p*9.33+chipN*.283);
                float kelp=.40*wide+.30*sway+.19*medium+.11*grains;
                float drift=.337*chips.g+.21*slush.g+.31*earth.g+.078*grains+.031*chipN.x;
                float shade=chart.a;
                float edgeIce=(1-smoothstep(.076,.598,abs(chart.r-.491)));
                float site=smoothstep(.023,.634,chart.b+.069*chipN.x+.052*(medium-.514));
                float apron=smoothstep(.002,.458,chart.b+.134*chipN.y+.202*(grains-.654)+.173*(medium-.46));
                float yard=(1-shade)*.36+.242*chart.g+.133*edgeIce+.351*apron;
                float cover=saturate(.43*sway+.23*medium+.33*wide+.09*grains-yard*.632+drift*.62);
                float dragged=1-smoothstep(.357,.609,cover);
                float gritty=1-smoothstep(.441,.754,cover-.027*chipN.x);
                half3 under=lerp(half3(.044,.039,.031),earth*half3(.727,.593,.509),.81);
                half3 flecks=chips*half3(.853,.885,.938)+half3(.041,.054,.064);
                half3 powder=half3(.791,.815,.842)*(.781+.75*slush.r+.134*medium+.098*(grains-.4));
                half3 base=lerp(powder,flecks,gritty*.91);
                base=lerp(base,under,dragged*.92);
                float wet=0;
                float2 slope=lerp(frost*.364+chipN*.149,chipN*.878,gritty);
                slope=lerp(slope,mulch*.782,dragged);
                float snow=1.-dragged;
                float smoothAO=1;
                // Farm trucks left a second, irregular gauge on the outside of the lane.
                float slip=signedDist+.061*sin(along*.827+which)+.039*sin(along*2.349)+.019*(grains-.48);
                float scar=smoothstep(.16,.64,sway*.39+medium*.34+grains*.186+drift*.421);
                float junction=smoothstep(.611,1.107,across);
                float2 v=abs(toLane);
                float arc=abs(length(v-float2(2.311,2.311))-2.046);
                float swirl=(1-smoothstep(1.67,2.36,across))*(1-smoothstep(.113,.264,arc));
                float boundary=distance-width;
                float kerbDepth=abs(boundary-.029);
                float crossing=smoothstep(.937,1.298,across);
                float shoulder=mark(abs(boundary-.143+.067*(medium-.5)+.066*chipN.x),.199,.086)*crossing;
                float road=mark(boundary+.035*chipN.x+.017*(grains-.45),0,.045+aa);
                float kerb=mark(kerbDepth,.027,aa+.006)*crossing;
                float graded=1-smoothstep(.029,.412,chart.b+.043*(medium-.5)+chipN.y*.063);
                road*=graded;
                kerb*=graded;
                shoulder*=graded;
                float2 tarmac=weave(metres,float2(.955,.297))*.299;
                half3 tar=SAMPLE_TEXTURE2D(_TarBase,sampler_DriftBase,tarmac).rgb;
                float2 pit=UnpackNormal(SAMPLE_TEXTURE2D(_TarSlope,sampler_DriftSlope,tarmac)).xy;
                pit=weave(pit,float2(.955,-.297));
                float dx=(abs(slip)-width*.519);
                float2 tire=float2(dx/.478+.50,along*1.81+3.14*(signedDist<0?1:0));
                float tireBand=(1-smoothstep(.209,.247,abs(dx)))*junction*(.18+.82*scar);
                float rut=saturate(tireBand*(.839+.161*sin(4.419*along))+.545*swirl);
                half3 tread=SAMPLE_TEXTURE2D(_WheelBase,sampler_DriftBase,tire).rgb;
                float2 treadN=UnpackNormal(SAMPLE_TEXTURE2D(_WheelSlope,sampler_DriftSlope,tire)).xy;
                treadN.x*=sign(slip);
                if(!north)treadN=treadN.yx;
                float imprints=(1-smoothstep(.122,.713,tread.g))*tireBand;
                float groove=mark(abs(abs(dx)-.175),.049,.017+aa)*(.681+.319*grains);
                float turning=mark(abs(arc-.148),.0373,.043+aa)*swirl*(.6+.4*grains);
                float2 gauged=abs(abs(toLane+float2(.032,-.043)+chipN*.027)-.407);
                float joins=mark(min(abs(gauged.x-.169),abs(gauged.y-.179)),.043,.036+aa);
                float track=max(.833*turning,imprints*.735+groove*.185*junction);
                track=max(track,(1-junction)*joins*(.286+.45*medium));
                float tarGrit=dot(tar,half3(.41,.497,.093));
                float thaw=saturate(.344*sway+.354*medium+.15*grains+.76*drift-.127*track);
                float salt=smoothstep(.528,.858,thaw);
                half3 asphalt=half3(.029,.032,.035)+tar*half3(1.13,1.27,1.42);
                asphalt*=.775+1.81*slush.g+.12*grains;
                float roadSnow=saturate(.583*salt+.396*(1-smoothstep(.006,.388,abs(boundary)))+.251*swirl+.063*(1-junction));
                asphalt=lerp(asphalt,lerp(flecks,powder,.38),roadSnow);
                asphalt=lerp(asphalt,half3(.104,.097,.084)+tread*half3(.421,.449,.471),rut*(.214+.198*sway));
                float laneMark=mark(abs(signedDist+.006*chipN.x),.015,aa)*smoothstep(.8,1.64,across);
                laneMark*=smoothstep(.1,.37,.1+slush.r+tarGrit)*mark(abs(frac(along*.818)-.48),.236,aa);
                asphalt=lerp(asphalt,half3(.637,.47,.211),laneMark*.437*(1-salt));
                float stripe=mark(abs(across-1.501),.187,aa)*mark(abs(frac(signedDist*6.43)-.5),.187,aa*5.25);
                asphalt=lerp(asphalt,half3(.619,.583,.502),stripe*.426*smoothstep(.26,.612,thaw)*(1-.724*salt));
                asphalt*=1.-.477*track;
                float ravel=(1-smoothstep(.026,.15,abs(roadSnow-.24)))*smoothstep(.31,.58,grains);
                asphalt=lerp(asphalt,under,.29*ravel);
                wet=road*saturate(.18+sway*.273+track*.659+.27*tarGrit);
                float2 furrow=lerp(pit*.749+frost*.167,treadN*.814+pit*.195,.791*tireBand);
                slope=lerp(slope,furrow,road);
                // The lots follow the terrain snapshot. Let slush, aggregate and
                // packed earth interrupt a service road where machines enter a yard.
                float scratches=smoothstep(.4,.77,medium*.414+grains*.319+swirl*.293);
                half3 hardstand=lerp(under,tar*half3(1.552,1.342,1.154),.131+.53*scratches);
                hardstand*=.721+.424*slush.g+.373*grains;
                float curbSnow=saturate(.316*(1-scratches)+.245*gritty-.112*site);
                hardstand=lerp(hardstand,flecks,curbSnow*.739);
                base=lerp(base,hardstand,apron*.815);
                slope=lerp(slope,pit*.484+mulch*.587,site);
                wet=max(wet,site*(.21+.361*thaw));
                base=lerp(base,asphalt,road);
                snow=lerp(snow,roadSnow,road);
                // Dirty snowbanks with a buried granite curb and worn expansion joints.
                float slabs=frac(along*5.178);
                float gap=mark(abs(slabs-.5),.029,aa*3.5);
                float rim=mark(abs(kerbDepth-.027),.008,aa);
                float plaster=smoothstep(.286,.58,medium+drift*.626);
                float bank=shoulder*smoothstep(.29,.527,kelp+drift*.52);
                float section=1.01-.38*gap+.14*(saltKey(float2(floor(along*5.178),which))-.5);
                half3 curb=half3(.197,.185,.166)*section*(.72+slush.g*1.7+.713*tarGrit);
                curb=lerp(curb,powder,plaster*.62);
                base=lerp(base,curb,kerb);
                base=lerp(base,max(base*.73,lerp(under,flecks,smoothstep(.12,.42,.4*chipN.x+drift))),bank*.68);
                slope+=chipN*bank*.408+(north?float2(1,0):float2(0,1))*kerb*rim*sign(boundary-.029)*.68*sign(signedDist);
                float3 n=normalize(float3(slope.x,1.,slope.y));
                smoothAO*=1.-.337*rim*crossing*graded;
                smoothAO*=1.-.192*site;
                smoothAO*=1.-.25*track*road;
                float ao=(.568+.432*shade)*smoothAO;
                half3 col=northLight(base,i.world,n,.843-.527*wet,.013,ao,i.clip,snow);
                // Shore foam and fractured pack ice sit across the shoreline
                // instead of a uniform strip. Keep the waterline within ~1 m
                // of the shared passability boundary.
                UNITY_BRANCH if(chart.r>.173)
                {
                    float t=_Time.y;
                    float2 curl=weave(metres,float2(.691,.723))*.692+float2(.084,-.198)*t;
                    float2 warp=float2(sway+grains*.197,medium+wide*.224);
                    float a=saltField(curl*.258+warp*.484+.177*frost);
                    float b=saltField(weave(curl,float2(.496,-.868))*float2(.491,1.167)+warp*.535);
                    float2 ripple=weave(curl,float2(.893,.45))*float2(.92,1.554)-float2(.097,-.298)*t;
                    float c=saltField(ripple+warp*.705+a*.513);
                    float broken=lerp(b,c,.39)+.136*(a-.45);
                    float reflectance=saturate(.497*a+.378*b+.219*c-.072+.153*chipN.y);
                    float area=saturate(chart.r+.078*(a-.41)+.15*(medium-.459)+.147*chipN.y);
                    float beach=1-smoothstep(.012,.419,abs(area-.592+.066*(grains-.5)));
                    float shoal=saturate(.167+.433*yard+.211*edgeIce);
                    half3 sea=lerp(half3(.009,.021,.034),half3(.043,.086,.109),reflectance);
                    sea+=half3(.005,.013,.015)*shoal;
                    sea=lerp(sea,half3(.126,.215,.231),saturate(.802*beach));
                    float glint=smoothstep(.687,.944,broken+.227*chipN.y+.081*(grains-.43));
                    float whitecaps=glint*glint*(.063+.428*smoothstep(.492,.867,c));
                    sea+=whitecaps*half3(.819,.915,.991);
                    float iceEdge=saturate(.78*beach+.36*edgeIce+.404*sway+.129*grains);
                    float slushIce=smoothstep(.756,1.233,iceEdge+.099*(b+c)+.121*chipN.x);
                    sea=lerp(sea,half3(.381,.448,.478)*(.742+.445*grains),slushIce*.84);
                    float foam=smoothstep(.511,.887,saturate(c+.264*frost.y+.246*chips.r))*beach;
                    sea+=foam*half3(.255,.258,.241);
                    col=lerp(col,sea,smoothstep(.39,.56,area));
                }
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
