Shader "Tide/Ceramic"
{
    Properties
    {
        _Fleet("Fleet",Color)=(0.04,0.48,0.55,1)
        _Ghost("Placement",Float)=0
        _BaseMap("Base",2D)="white"{}
        _Cutoff("Parcel mask",Range(0,1))=.5
        _BaseColor("Base",Color)=(1,1,1,1)
        _Cull("Cull",Float)=2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+2" }
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ContactLight.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Fleet;
            half _Ghost;
            CBUFFER_END
            float4 _Chart;
            float _Harbour;
            TEXTURE2D(_Known); SAMPLER(sampler_Known);
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_PaintPatina); SAMPLER(sampler_PaintPatina);
            struct Input
            {
                float4 pos:POSITION; float3 normal:NORMAL;
                half4 color:COLOR; float2 panel:TEXCOORD0; float4 trim:TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Data
            {
                float4 clip:SV_POSITION; half4 paint:COLOR;
                float3 world:TEXCOORD0; float4 normal:TEXCOORD1;
                float4 trim:TEXCOORD2; float2 coat:TEXCOORD3;
                float2 parcel:TEXCOORD4;
            };
            Data vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Data o;
                float3 p=TransformObjectToWorld(v.pos.xyz);
                o.parcel=v.panel*_Chart.xy;
                // Only cliff strips use the second coordinate of UV0.
                if(v.panel.y>.25)v.panel.x=saturate((frac(v.panel.x)-.25)*2);
                float3 n=TransformObjectToWorldNormal(v.normal,false);
                n=dot(n,n)>.00000001?n*rsqrt(max(dot(n,n),.00000001)):float3(0,1,0);
                if(v.color.a>.217h && v.color.a<.265h)
                {
                    float freeEdge=saturate((v.panel.x-.21)*1.266);
                    float roll=p.x*5.14-_Time.y*4.8+p.y*1.87;
                    p.z+=sin(roll)*freeEdge*.104;
                    p.y+=sin(roll*.5-_Time.y*1.3)*freeEdge*.049;
                    n=normalize(n+float3(-cos(roll)*n.z*.53,-cos(roll)*n.z*.14,0)*freeEdge);
                }
                o.clip=TransformWorldToHClip(p);
                o.world=p;
                o.normal=float4(n,v.panel.x);
                o.paint=half4(v.color.rgb*v.color.rgb,v.color.a);
                if(v.color.a>.28h && v.color.a<.72h) o.paint.rgb*=_Fleet.rgb;
                o.trim=v.trim;
                float3 an=abs(v.normal);
                o.coat=(an.y>.66?v.pos.xz:(an.x>an.z?v.pos.zy:v.pos.xy));
                return o;
            }
            half4 frag(Data i):SV_TARGET
            {
                #if defined(_ALPHATEST_ON)
                clip(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.parcel).a-.5h);
                #endif
                half fog=SAMPLE_TEXTURE2D(_Known,sampler_Known,(i.world.xz+.5)*_Chart.xy).r;
                half3 veil=half3(.006,.014,.024);
                if(fog<.018)return half4(veil,1);
                float3 n=SafeNormalize(i.normal.xyz);
                half3 paint=i.paint.rgb;
                float aa=max(.003,unity_OrthoParams.y/_ScreenParams.y*.61);
                bool rock=i.paint.a>.77&&i.paint.a<.91;
                float old=SAMPLE_TEXTURE2D(_PaintPatina,sampler_PaintPatina,i.coat*(rock?.23:.46)).r;
                float spots=SAMPLE_TEXTURE2D(_PaintPatina,sampler_PaintPatina,(i.coat.yx+i.coat*.31)*.11).g;
                float wear=saturate(old*3-0.23);
                float dirt=saturate((spots-.16)*5);
                float edges=0;
                float glint=0;
                // Evaluate the edge gradient for the whole pixel quad. Each
                // panel has its own dimensions in metres. Sub-pixel seams fade
                // as the camera pulls out instead of producing specular crawl.
                float2 off=min(i.trim.xy,1-i.trim.xy)*i.trim.zw;
                float edge=min(off.x,off.y);
                float edgeWidth=max(.016,aa*1.53);
                float bevel=min(edge,edgeWidth);
                float3 along=ddx(i.world),across=ddy(i.world);
                float3 du=cross(across,n),dv=cross(n,along);
                float3 slope=du*ddx(bevel)+dv*ddy(bevel);
                float det=dot(along,du);
                float closeUp=1-smoothstep(.015,.036,aa);
                float paintMask=smoothstep(.104,.23,min(i.trim.z,i.trim.w))*closeUp;
                if(!rock && aa<.033 && min(i.trim.z,i.trim.w)>.1)
                {
                    float rounded=paintMask*(1-smoothstep(.003,edgeWidth+aa,edge));
                    float tilt=rounded*(.43+.164*wear)*sign(det)/max(abs(det),1e-7);
                    n=SafeNormalize(n-slope*tilt);
                    off+=float2(.006,.009)*(wear-.42);
                    edges=(1-smoothstep(.001,.012+aa,edge))*paintMask;
                    glint=(1-smoothstep(.002,.009+aa,abs(edge-.024)))*paintMask;
                    float bolt=(1-smoothstep(.008,.021+aa,length(off-.065)))*smoothstep(.134,.261,min(i.trim.z,i.trim.w));
                    paint*=1-saturate(edges*.596+bolt*paintMask*.746);
                    glint+=bolt*.13;
                }
                // Surface finish is authored independently of brightness and
                // team tint (Palette.cs). The wheel liner remains matte even
                // in silhouette. Copper pipes can catch a thin evening sky.
                float rubber=1-step(.009,abs(i.paint.a-.929));
                float steel=1-step(.009,abs(i.paint.a-.955));
                float glass=1-step(.009,abs(i.paint.a-.98));
                float livery=step(.28,i.paint.a)*(1-step(.72,i.paint.a));
                float resin=1-saturate(steel+rubber+glass);
                float value=max(i.paint.r,max(i.paint.g,i.paint.b));
                float enamel=resin*max(smoothstep(.19,.61,value),livery);
                float metal=.11*(1-smoothstep(.072,.27,value))*resin+steel*.814;
                float rough=lerp(.564,.412,enamel)-steel*.269-glass*.345+rubber*.194;
                rough=clamp(rough+(.189*(.596-wear)+.091*(.61-dirt))*(1-.62*glass),.212,.866);
                if(rock){rough=.84;metal=.02;enamel=0;}
                float occlusion=lerp(.432,1,saturate(i.normal.w));
                if(rock)
                {
                    float3 axis=float3(i.world.x,i.world.y,i.world.z);
                    float bedding=dot(axis,float3(.139,1,-.207))+.045*old+.062*spots;
                    float pocket=sin(dot(axis.xz,float2(2.57,-3.618))+4.73*spots);
                    float fleck=sin(bedding*21.21+pocket*.78);
                    float seamWidth=.096+aa*3.1;
                    float seams=1-smoothstep(.012,seamWidth,abs(fleck-.37));
                    float quartz=saturate((dirt*wear-.319)*2.31);
                    float rimRock=smoothstep(.213,.933,n.y);
                    float joint=abs(frac((axis.x*.76+axis.z*.488-axis.y*.269+old*.171+spots*.08)*2.52)-.5);
                    float cut=(1-smoothstep(.006,.046+aa*1.63,joint))*saturate(1.17-rimRock);
                    float detail=1-smoothstep(.023,.053,aa);
                    float rockWear=lerp(.472,1.29,wear)*lerp(.654,1.154,dirt);
                    paint*=rockWear*(.872+.085*fleck-detail*(.265*seams+.471*cut));
                    paint+=float3(.07,.064,.057)*quartz*(.21+.579*rimRock);
                    float peat=smoothstep(.19,.41,spots-.02*pocket)*rimRock;
                    paint*=lerp(1,float3(1.352,1.131,.799),peat);
                    if(_Harbour==2||_Harbour==5)paint*=half3(1.284,.883,.758);
                    if(_Harbour==4)paint+=float3(.222,.263,.28)*smoothstep(.6,.94,n.y)*saturate(i.world.y-.26+spots);
                    n=SafeNormalize(n+float3(wear-.51,quartz-.586,dirt-.432)*(.119+.151*detail));
                }
                else
                {
                    paint*=lerp(.659,1.157,wear)*lerp(.68,1.13,dirt);
                    // Thin oxide along seams. Coating coordinates stay on the
                    // model while the vehicle turns or the tower moves.
                    float abrasion=saturate((.293-old)*5.22)*saturate((.354-spots)*6.74);
                    float strip=saturate((1-i.normal.w)*.78+edges*.85+glint*.59);
                    if(i.paint.a>.735)
                        paint=lerp(paint,float3(.144,.065,.029),abrasion*strip*.561);
                    glint*=saturate(.181+dirt+wear);
                    paint=lerp(paint,half3(.15,.124,.108),saturate((.195-old)*6.2)*smoothstep(.72,.08,i.normal.w)*.64);
                    // Recesses stay cool while exposed upper edges carry a
                    // narrow warm reflection of the apron. No screen tint.
                    // Scuffs break up wide planar surfaces, but never erase
                    // the colours identifying a team. Keys for paint wear
                    // are in object space so the pattern follows the vehicle.
                    float lower=1-smoothstep(.036,.643,i.world.y+old*.204);
                    float grit=lower*(1-saturate(n.y))*(1-.49*wear);
                    float dusting=saturate((.29-spots)*6.54)*saturate((.32-old)*5.65);
                    float seams=saturate(edges*1.173+glint*.474+(1-saturate(i.normal.w))*.83);
                    float chips=seams*dusting*enamel*closeUp;
                    float vertical=1-saturate(abs(n.y));
                    float runnel=saturate(.591-dirt*.616+(.39-wear)*1.14)*vertical*enamel;
                    paint*=lerp(1,float3(.843,.682,.603),grit);
                    paint*=1-runnel*.231;
                    paint*=1-enamel*(.078*vertical+.063*livery);
                    paint=lerp(paint,float3(.079,.06,.045),chips*.703);
                    paint*=lerp(1,float3(.698,.665,.649),rubber);
                    glint*=1-.815*rubber;
                    rough=clamp(rough+.147*grit+chips*.101-glint*.134,.2,.849);
                }
                Light sun=GetMainLight();
                float3 v=UNITY_MATRIX_V[2].xyz;
                float3 h=normalize(v+sun.direction);
                float nv=saturate(dot(n,v));
                float nl=saturate(dot(n,sun.direction));
                float nh=saturate(dot(n,h));
                float vh=saturate(dot(v,h));
                half shadow=MainLightRealtimeShadow(TransformWorldToShadowCoord(i.world+n*.01));
                float3 sky=lerp(half3(.159,.181,.257),half3(.463,.557,.696),n.y*.5+.5);
                if(_Harbour==1||_Harbour==4)sky*=half3(.891,1.008,1.19);
                if(_Harbour==2||_Harbour==5)sky*=half3(1.126,.962,.866);
                float3 env=reflect(-v,n);
                float skyL=smoothstep(.10,.53,env.y);
                float rim=saturate(dot(n,float3(-.881,.32,.297)));
                float backlight=(.32+.68*shadow)*(.35+.65*nv);
                float3 specSky=lerp(float3(.062,.058,.064),float3(.379,.526,.694),skyL);
                specSky+=float3(.776,.445,.253)*(1-smoothstep(.025,.153,abs(env.y-.249)));
                float3 f0=lerp((.033+glass*.058+enamel*.009-rubber*.013).xxx,paint*.714+.11.xxx,metal);
                // A rough surface integrates a wider, weaker skyline. The
                // environment rotates with the surface, not the albedo.
                float sharpness=1-smoothstep(.223,.736,rough);
                float needle=1-smoothstep(.007,.023+.144*rough,abs(env.y-.36+env.x*.109));
                specSky*=.45+.786*sharpness;
                specSky+=float3(1.17,.76,.48)*needle*(.16+steel*.963+.54*glass);
                float a=rough*rough;
                float a2=a*a;
                float dh=nh*nh*(a2-1)+1;
                float d=a2/max(.0001,3.14159*dh*dh);
                float f=pow(max(1-vh,.000001),5);
                float visibility=.25/max(.11,lerp(nl,1,a*.5)*lerp(nv,1,a*.5));
                float3 spec=min(1.7.xxx,d*visibility*(f0+(1-f0)*f));
                half3 c=paint*(sky+half3(.16,.195,.27)*saturate(dot(n,float3(.73,.34,-.82))));
                if(i.paint.a>.28 && i.paint.a<.72)c+=i.paint.rgb*(.112+.118*nv)*(.641+.424*wear);
                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor contact=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.clip),false);
                c*=contact.indirectAmbientOcclusion;
                shadow*=contact.directAmbientOcclusion;
                #endif
                c+=(paint*(1.079-.624*metal)+spec*(.769+.371*steel))*sun.color*nl*shadow*half3(1.13,.959,.824);
                float grazing=saturate(1.05-nv);
                c+=half3(.202,.099,.033)*grazing*grazing*nl*shadow*(.41+wear*.78);
                c+=specSky*(f0+(1-f0)*pow(max(1-nv,.000001),4))*(rock?.06:.509+.263*steel+.48*glass);
                c*=occlusion;
                float sunward=pow(rim,4)*(.36+.64*wear);
                c+=half3(.371,.149,.049)*sunward*backlight;
                c+=half3(.127,.048,.017)*(1-nv)*rim*occlusion*(.25+.75*shadow);
                c+=half3(.037,.021,.009)*pow(saturate(n.y),4)*lerp(.36,1,shadow)*(.7+.3*wear);
                float gold=shadow*saturate(.106+rim*.67+nl*.61);
                float rimCut=glint*(.17+.79*wear)*(.179+.821*occlusion);
                c+=rimCut*(half3(.023,.033,.047)+half3(.279,.175,.078)*gold);
                c+=half3(.165,.078,.027)*gold*(.73+.27*wear)*(1-nv)*saturate(n.y+.21);
                float crown=smoothstep(.52,.99,n.y)*smoothstep(.19,1.53,i.world.y);
                c+=half3(.058,.027,.012)*shadow*crown*(.35+.65*wear)*(1-.681*rubber-.372*livery);
                float dustLight=saturate(1.73*i.world.y+.23)*saturate(dot(n,half3(-.483,.118,-.852)));
                c+=half3(.094,.054,.025)*dustLight*shadow*nl;
                // Damp courses darken the bases of natural columns only.
                if(rock)c*=lerp(float3(.457,.574,.696),1,smoothstep(.056,.436,i.world.y+spots*.35));
                if(i.paint.a<.2h)
                {
                    float glow=i.paint.r>.6?4.08:2.07;
                    c=i.paint.rgb*glow;
                }
                else if(_TideLightCount>.5)c+=TideLight(i.world,n,v,.15+.45*metal,paint);
                c=lerp(c, _Fleet.rgb*(.59+.7*nl),_Ghost*.84);
                return half4(lerp(veil,clamp(c,0,8),smoothstep(.018,.99,fog)),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
