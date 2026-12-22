Shader "Tide/Shelf"
{
    Properties
    {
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
            float4 _Chart;
            TEXTURE2D(_Known); SAMPLER(sampler_Known);
            TEXTURE2D(_Coast); SAMPLER(sampler_Coast);
            TEXTURE2D(_Road); SAMPLER(sampler_Road);
            TEXTURE2D(_Concrete); SAMPLER(sampler_Concrete);
            TEXTURE2D(_Rock); SAMPLER(sampler_Rock);
            TEXTURE2D(_Grain); SAMPLER(sampler_Grain);
            TEXTURE2D(_Cast); SAMPLER(sampler_Cast);
            struct Input {float4 pos:POSITION;};
            struct Data {float4 clip:SV_POSITION; float3 world:TEXCOORD0;};
            Data vert(Input v)
            {
                Data o; o.world=TransformObjectToWorld(v.pos.xyz);
                o.clip=TransformWorldToHClip(o.world); return o;
            }
            #include "QuayFilm.hlsl"
            #include "ContactLight.hlsl"
            float lineAt(float f,float val,float w,float aa)
            {
                return 1-smoothstep(w-aa,w+aa,abs(f-val));
            }
            half4 frag(Data i):SV_TARGET
            {
                float2 p=i.world.xz;
                float2 uv=(p+.5)*_Chart.xy;
                float2 edge=min(p+.5,_Chart.zw-.5-p);
                float border=min(edge.x,edge.y);
                half fog=SAMPLE_TEXTURE2D(_Known,sampler_Known,uv).r;
                fog*=smoothstep(-13,-1,border);
                float haze=variation(p*.094+_Basin);
                half3 dark=half3(.004,.010,.02)+half3(.008,.016,.024)*haze;
                if(fog<.01) return half4(dark,1);
                half4 chart=SAMPLE_TEXTURE2D(_Coast,sampler_Coast,uv);
                half4 road=SAMPLE_TEXTURE2D(_Road,sampler_Road,uv);
                float aa=max(.008,fwidth(p.x)*.48);
                half3 dust=SAMPLE_TEXTURE2D(_Rock,sampler_Rock,p/12).rgb;
                half3 slab=SAMPLE_TEXTURE2D(_Concrete,sampler_Concrete,(p+.5)/12).rgb;
                float2 gravel=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,p/12).rg*2-1;
                float2 tangent=SAMPLE_TEXTURE2D(_Cast,sampler_Cast,(p+.5)/12).rg*2-1;
                float2 distortion=distortFilm(p);
                half drift=SAMPLE_TEXTURE2D(_Rock,sampler_Rock,distortion*.53+.23).r;
                float grain=variation(p*.57+1.53);
                float grit=variation(p*2.87);
                float wet=lerp(1,chart.r-chart.g*_Open,saturate(border+.5));
                // Round the staircase between natural tiles only. The centre
                // of a tile, the bridge deck and tide boundaries stay fixed.
                if(wet>.021 && wet<.999 && border>1 && chart.g+chart.b<.08)
                {
                    float2 stepUV=_Chart.xy*.52;
                    float4 coast;
                    coast.x=SAMPLE_TEXTURE2D_LOD(_Coast,sampler_Coast,uv+float2(stepUV.x,0),0).r;
                    coast.y=SAMPLE_TEXTURE2D_LOD(_Coast,sampler_Coast,uv-float2(stepUV.x,0),0).r;
                    coast.z=SAMPLE_TEXTURE2D_LOD(_Coast,sampler_Coast,uv+float2(0,stepUV.y),0).r;
                    coast.w=SAMPLE_TEXTURE2D_LOD(_Coast,sampler_Coast,uv-float2(0,stepUV.y),0).r;
                    float blend=smoothstep(.095,.407,wet)*(1-smoothstep(.799,.993,wet));
                    float roundSea=dot(coast,.25.xxxx);
                    wet=lerp(wet,saturate(.5+(roundSea-.562)*1.212),.759*blend);
                }
                float foam=wet+(grit-.5)*.213+(dust.g-.27)*.546+(grain-.5)*.277;
                float d=abs(road.r-.5)*10+(1-step(.39,road.a))*5;
                float junction=saturate((1-road.a)*1.97);
                float erosion=saturate((drift-.09)*5.5+grit*.4-.32);
                float asphalt=1-smoothstep(2.7,3.15,d+(grain-.5)*.38+(erosion-.6)*.44);
                float paved=smoothstep(.23,.83,road.b+(grain-.5)*.31+(dust.r-.29)*1.25+(drift-.31)*.5);
                float darken=saturate(haze*.73+grain*.36);
                half3 clay=lerp(half3(.26,.46,.69),half3(.56,.58,.61),darken);
                if(_Basin==1||_Basin==4)clay*=half3(.77,.97,1.22);
                if(_Basin==2||_Basin==5)clay*=half3(1.33,.87,.71);
                half3 soil=dust*clay*(.61+drift*1.31);
                soil*=lerp(.61,1.13,smoothstep(.22,.62,grain*.58+drift));
                half3 quay=slab*half3(.85,1.024,1.21)*lerp(.83,1.289,drift*2.6+grain*.24);
                half3 base=lerp(soil,quay,paved);
                half3 lane=(dust*.56+slab*.44)*half3(.431,.574,.77)*(.92+grain*.32);
                lane*=1-.22*(lineAt(d,1.54,.18,.19)+lineAt(d,.67,.20,.22));
                lane=lerp(lane,half3(.022,.025,.038),lineAt(d,2.56,.08,aa+.019)*.88);
                lane+=lineAt(d,2.62,.022,aa)*.075;
                float axis=lineAt(d,.048,.043,aa+.013)*smoothstep(.37,.48,road.g);
                float paint=lineAt(d,2.30,.052,aa)+axis*.5*(1-smoothstep(.09,.45,junction));
                paint+=lineAt(d,2.07,.026,aa)*smoothstep(.87,.92,road.g);
                float trackWear=lerp(.45,.95,erosion)*smoothstep(.06,.217,dust.r);
                trackWear*=1-.90*junction*junction;
                trackWear*=lerp(.74,.98,smoothstep(.167,.64,grain+.161*drift));
                trackWear*=lerp(.39,1.07,smoothstep(.216,.574,dust.g*1.124+grit*.426+gravel.y*.114));
                float flank=lineAt(d,1.96,.145,aa)*smoothstep(.711,.864,road.g-.494*(2.08-d));
                float tram=.71*lineAt(d,2.479,.04,aa)*(1-smoothstep(.4,.49,road.g));
                float rut=lineAt(d,1.053,.064,aa+.022)+lineAt(d,1.441,.059,aa+.022);
                float tread=smoothstep(.19,.31,frac(road.g*7.472));
                lane*=lerp(1,.68,saturate(rut*(.51+tread*.68)*trackWear)*(1-smoothstep(.028,.078,aa)));
                lane=lerp(lane,half3(.617,.299,.079),saturate(paint+flank*.396)*trackWear);
                lane=lerp(lane,half3(.67,.606,.433),saturate(tram)*trackWear*.59);
                // Flush steel storm drain inside the dark edge course. Fade
                // the slots out separately before they become one pixel wide.
                float apron=1-smoothstep(.118,.39,junction);
                float drain=lineAt(d,2.55,.117,aa)*smoothstep(.681,.734,road.g)*apron;
                float slot=1-smoothstep(.095,.217+aa*2,abs(frac(road.g*11.7)-.5));
                float relief=(1-smoothstep(.014,.045,aa))*smoothstep(.702,.835,road.g);
                half3 metal=lerp(half3(.122,.111,.107),half3(.043,.049,.055),saturate(grain+drift*.65));
                metal+=half3(.097,.085,.071)*lineAt(abs(d-2.55),.098,.021,aa);
                lane=lerp(lane,metal*(1-.78*slot*relief),drain);
                base=lerp(base,lane,asphalt);
                float2 seam=abs(frac(p+.5)-.5);
                float cell=max(seam.x,seam.y);
                if(chart.b>.36)
                {
                    base=half3(.54,.61,.69)*slab;
                    base*=1-.42*smoothstep(.467-aa,.49,cell);
                    if(chart.b<.89)base=lerp(base,half3(.9,.39,.05),smoothstep(.24,.32,abs(frac((p.x+p.y)*1.05)-.5))*.83);
                }
                if(chart.g>.3 && _Open>.5)base=lerp(base,half3(.6,.35,.11),.38);
                base*=lerp(.31,1,chart.a);
                float wetNoise=filmDepth(grain,haze,drift,grit,dust.g);
                float tideStain=smoothstep(.102,.46,chart.r+grit*.106);
                float2 uvRoad=float2(dot(p,float2(.83,.54)),dot(p,float2(.54,-.83)));
                float scuff=(1-smoothstep(.004,.016+aa,abs(frac((d+gravel.x*.081)*3.13)-.5)))*asphalt;
                float seamSand=smoothstep(.426,.494,cell)*(1-asphalt)*paved;
                base*=1-.063*scuff*erosion-.054*seamSand*drift;
                // Soft pools, wet treads and narrow broken islands of reflected sky.
                float puddle=mirrorArea(wetNoise)*saturate(.26+paved*.624+asphalt*.699);
                puddle=saturate(puddle+tideStain*.284);
                float damp=1-smoothstep(.572,.75,wetNoise);
                float2 slope=lerp(gravel*.32,tangent*.84,paved*(1-asphalt))*(1-.73*puddle);
                float3 n=normalize(float3(slope.x,1,slope.y));
                Light sun=GetMainLight();
                half shadow=MainLightRealtimeShadow(TransformWorldToShadowCoord(i.world));
                float3 eye=UNITY_MATRIX_V[2].xyz;
                float nl=saturate(dot(n,sun.direction));
                float nh=saturate(dot(n,normalize(eye+sun.direction)));
                float sheen=smoothstep(.39,.67,grain+.3*drift)*smoothstep(.2,.46,haze+.4*grain);
                half3 sky=half3(.222,.339,.571);
                half3 c=base*(sky+sun.color*nl*shadow)*(.995-.349*damp);
                c+=sun.color*pow(nh,24)*shadow*(.002+damp*.016*sheen);
                float horizon=saturate(.37+gravel.y*.754+haze*.396-grain*.392+tangent.x*.286);
                c+=puddle*lerp(half3(.041,.081,.142),half3(.122,.198,.265),horizon)*(.473+shadow*.527);
                c+=puddle*pow(nh,28)*sun.color*(.019+.123*sheen)*shadow;
                float2 stripe=float2(p.x*.89+p.y*.58,p.y*.336-p.x*.27);
                float gold=variation(stripe*float2(1.352,.522)+gravel*.053);
                float glisten=smoothstep(.537,.863,gold)*smoothstep(.358,.89,grain+gravel.x*.147);
                float sheenCut=smoothstep(.415,.759,grit*.66+grain*.33+tangent.y*.114);
                float skyLines=variation(uvRoad*float2(2.89,.43)+gravel*.069);
                float longLight=smoothstep(.437,.812,skyLines+gravel.x*.172);
                float hotRim=1-smoothstep(.001,.02+aa*.21,abs(wetNoise-.614));
                c+=half3(.197,.148,.088)*(puddle+.314*hotRim)*longLight*sheenCut*shadow;
                float slant=saturate(.94+gravel.x*.795-gravel.y*.91);
                c+=half3(.51,.26,.094)*(puddle*.94+damp*.186)*glisten*slant*shadow;
                c+=half3(.055,.035,.019)*pow(nl,1.77)*shadow*paved;
                c*=lerp(1,half3(1.14,1.023,.914),paved*shadow);
                float brushed=(.37+.63*paved)*shadow*(1-.82*asphalt);
                float rake=smoothstep(.42,.87,gold+.242*tangent.x+.15*grit);
                float lightBreak=rake*brushed*(.31+.69*damp);
                c+=half3(.147,.058,.016)*lightBreak*(.38+.62*sheenCut);
                c*=lerp(half3(1,1,1),half3(1.106,.985,.916),shadow*nl);
                c+=half3(.106,.083,.052)*drain*asphalt*(1-.72*slot)*shadow*sheen;
                if(_Basin==1)c*=half3(.841,1.053,1.209);
                if(_Basin==2)c*=half3(1.218,.956,.801);
                if(_Basin==3)c*=half3(.956,1.105,1.031);
                if(_Basin==4)
                {
                    float salt=smoothstep(.33,.79,grain*.69+haze*.59+(dust.g-.24)*1.56);
                    c=lerp(c,c*half3(.816,.924,1.108)+half3(.258,.329,.421)*(.56+.44*shadow),salt*(1-asphalt)*.75);
                }
                if(_Basin==5)c*=half3(1.107,.815,.877);
                c*=1-.096*lineAt(wetNoise,.613,.005,.024);
                if(foam>.12)
                {
                    float time=_Time.y;
                    float2 dir=p*float2(.048,.089);
                    float2 a=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,dir+time*float2(.037,-.032)).rg*2-1;
                    float2 b=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,dir.yx*.61-time*float2(.018,.046)).gr*2-1;
                    float2 scatter=distortion*1.523+float2(haze,grain)*.21;
                    float2 detail=SAMPLE_TEXTURE2D(_Cast,sampler_Cast,p*float2(.167,.226)+scatter*.032+time*float2(-.012,.019)).rg*2-1;
                    float2 swell=p+scatter*.837;
                    float waves=sin(dot(swell,float2(.89,2.422))+grain*2.73+time*.88+sin(p.x*.71+time*.7)*1.23)
                               +sin(dot(swell,float2(-3.76,4.348))-haze*11-time*1.073+grit*.784);
                    float3 waterN=normalize(float3((a.x+b.x*.54)*.563+detail.x*.28,1,
                                      (a.y+b.y*.692)*.493+waves*.071+detail.y*.319));
                    float flash=saturate(dot(waterN,normalize(eye+sun.direction)));
                    half3 sea=lerp(half3(.005,.028,.066),half3(.014,.227,.245),saturate(1.18-foam+haze*.51));
                    float subsurface=smoothstep(.16,.84,grain*.61+haze*.44+waterN.x*.512);
                    sea*=.652+waterN.y*.278+waterN.z*.456;
                    sea+=half3(.003,.033,.057)*subsurface;
                    float longCrest=variation(p*float2(1.16,3.93)+.133*waterN.xz+time*float2(.127,-.319));
                    sea+=half3(.05,.116,.156)*smoothstep(.625,.914,longCrest+detail.x*.162)*smoothstep(.15,.69,waterN.z+grain*.533);
                    sea+=half3(.004,.041,.062)*saturate(-border*.33);
                    sea+=half3(.11,.29,.33)*smoothstep(.19,.78,waterN.x+waterN.z*.38)*.67;
                    sea+=sun.color*pow(flash,72)*1.557*smoothstep(.157,.821,grain);
                    sea+=half3(.203,.154,.099)*pow(flash,24)*smoothstep(.481,.892,longCrest+waterN.z*.37);
                    // Ridges alternate between long crests and fine chop.
                    float specWave=pow(saturate(1-abs(waterN.z+.144)),14);
                    sea+=half3(.197,.405,.566)*specWave*pow(saturate(.877*grit+.19*gold),3.7)*.698;
                    if(_Basin==1)sea*=half3(.708,.996,1.48);
                    if(_Basin==2)sea*=half3(1.2,.868,.748);
                    if(_Basin==3)sea*=half3(.763,1.264,.921);
                    if(_Basin==4)sea*=half3(1.272,1.146,1.438);
                    if(_Basin==5)sea*=half3(1.56,.736,.905);
                    float froth=smoothstep(.357,.747,abs(waterN.z*.963+waves*.094+detail.y*.391));
                    sea+=half3(.089,.194,.238)*froth*smoothstep(.293,.792,longCrest)*(.648+.351*subsurface);
                    // Only shallows and obstacles break the surface. Do not paint the
                    // entire channel with periodic stripes from the wave equation.
                    float coastMask=1-smoothstep(.766,.999,wet);
                    float2 fromMid=p-.5*(_Chart.zw-1);
                    float2 offset=abs(fromMid);
                    float wakeDistance=16;
                    if(_Basin==1)wakeDistance=abs(length(offset-9)-1.261);
                    if(_Basin==2)
                    {
                        float2 dock=float2(dot(fromMid,float2(.7431,-.6691)),dot(fromMid,float2(.6691,.7431)));
                        float2 d=abs(dock)-float2(1.495,5.305);
                        wakeDistance=abs(length(max(d,0))+min(max(d.x,d.y),0)-.813);
                    }
                    if(_Basin==3)wakeDistance=abs(length(offset-float2(14,13))-2.342);
                    if(_Basin==5)wakeDistance=abs(length(offset-32)-2.875);
                    float wake=1-smoothstep(.084,.871,wakeDistance+.22*waterN.z+.095*waves);
                    sea*=lerp(half3(.419,.683,.746),half3(1,1,1),shadow);
                    sea*=lerp(1,.699,1-smoothstep(.226,1.014,wakeDistance));
                    float surf=1-smoothstep(.026,.212,abs(foam-.587+.102*waves+.121*a.x));
                    surf*=lerp(.13,1,saturate(1.4+border*.722));
                    float splat=saturate(.691+waterN.x*1.53+dust.r-erosion*.47+.226*detail.y);
                    surf+=.63*(1-smoothstep(.073,.316,abs(foam-.77+waves*.086+grain*.035)))*smoothstep(-3,.15,border);
                    float spindrift=(1-smoothstep(.083,.42,abs(foam-.711)))*smoothstep(.359,.71,grain*.813+a.y*.31+b.x*.423);
                    surf=(surf+spindrift*.442)*coastMask+wake*(.237+.512*froth+.158*longCrest);
                    surf+=.198*smoothstep(.461,.838,froth*grit)*smoothstep(.48,.749,grain);
                    float comb=smoothstep(.512,.978,longCrest+waterN.x*.31+detail.y*.124);
                    float eddy=(1-smoothstep(.051,.38,abs(waves*.362+.417*detail.y-grain*.33)));
                    sea+=half3(.046,.127,.138)*comb*eddy*(.471+.529*shadow);
                    surf+=coastMask*comb*eddy*.575;
                    // Distance to real shoreline is packed at map load. A breaking
                    // wave splits into short foam fingers against the sea wall.
                    float shelfDepth=chart.a+.147*a.x-.082*b.y+waves*.069+.044*detail.y;
                    float breakZone=smoothstep(.673,.998,wet)*(1-smoothstep(.222,.72,shelfDepth));
                    breakZone*=1-smoothstep(.03,.38,chart.b+chart.g);
                    float rimFoam=1-smoothstep(.024,.146,abs(shelfDepth-.26+.068*waterN.x));
                    float plume=smoothstep(.367,.836,.698*grit+.46*longCrest+.374*detail.x-.214*b.y+.142*waterN.x);
                    surf+=breakZone*(.187+plume*.824+rimFoam*.52+froth*.683);
                    sea+=breakZone*half3(.043,.144,.138)*(.43+.73*plume);
                    splat=saturate(splat+breakZone*(.22+.463*plume));
                    sea=lerp(sea,half3(.643,.828,.913)*(.618+.382*shadow),saturate(surf*splat));
                    c=lerp(c,sea,smoothstep(.34,.56,foam));
                    c+=surf*pow(splat,4)*.181*(.51+.49*shadow);
                }
                // Cast only over the substrate. Warnings and local light must
                // stay legible under silhouettes, even on a wet road.
                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor contact=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.clip),false);
                c*=lerp(contact.indirectAmbientOcclusion,contact.directAmbientOcclusion,.19);
                #endif
                // A non-flashing stripe follows the real channel boundary. Wet
                // ground stays walkable up to the very tick on which it floods.
                if(chart.g>.05 && _Open>.5)
                {
                    float inside=smoothstep(.12,.48,chart.g);
                    float fringe=1-smoothstep(.53,.967,chart.g);
                    float2 path=p-.5*(_Chart.zw-1);
                    float di=_Basin==1 ? (path.y+path.x)*.707107 :
                             _Basin==3 || abs(path.x)>abs(path.y) ? path.x : path.y;
                    float hatch=smoothstep(.473-aa,.584+aa,frac((p.y-p.x)*.846));
                    float guidemark=1-smoothstep(.021,.052+aa,abs(frac((di+.75)*.57)-.5));
                    float warn=step(.001,_Closing);
                    half3 mark=lerp(half3(.074,.653,.528),half3(1,.231,.039),warn);
                    float emphasis=lerp(.42,.77,warn);
                    c=lerp(c,mark,saturate(inside*fringe*(.5+hatch)*emphasis));
                    c=lerp(c,mark,inside*guidemark*(.063+warn*.24));
                    c+=half3(.245,.023,.01)*inside*_Closing*(.542+.458*hatch);
                }
                if(_TideLightCount>.5)c+=TideLight(i.world,n,eye,.073+damp*.38+puddle*.62,base);
                if(_Grid>.5)c=lerp(c,half3(.17,.77,.67),smoothstep(.476-aa,.5,cell)*.65);
                half3 memory=lerp(dark,lerp(dot(c,half3(.28,.62,.1)).xxx,c,.43),.31);
                c=lerp(lerp(dark,memory,smoothstep(.02,.4,fog)),c,smoothstep(.4,.97,fog));
                return half4(c,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
