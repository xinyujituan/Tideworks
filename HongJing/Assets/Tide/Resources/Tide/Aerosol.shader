Shader "Tide/Aerosol"
{
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent-8" "RenderType"="Transparent"}
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "QuayFilm.hlsl"
            TEXTURE2D(_PaintPatina); SAMPLER(sampler_PaintPatina);
            float _Harbour;
            TEXTURE2D(_Mist); SAMPLER(sampler_Mist);
            TEXTURE2D(_Known); SAMPLER(sampler_Known);
            float4 _Chart;
            struct In {float4 pos:POSITION;half4 tint:COLOR; float4 shape:TEXCOORD0;};
            struct V {float4 clip:SV_POSITION;half4 tint:COLOR;float4 shape:TEXCOORD0;float2 map:TEXCOORD1;};
            V vert(In i)
            {
                V o; o.clip=TransformObjectToHClip(i.pos.xyz);
                o.tint=half4(i.tint.rgb*i.tint.rgb,i.tint.a);o.shape=i.shape;
                o.map=(i.pos.xz+.5)*_Chart.xy;return o;
            }
            half4 frag(V i):SV_TARGET
            {
                float2 p=i.shape.xy;
                float rr=dot(p,p),m=i.shape.z,t=i.shape.w;
                half fade=i.tint.a*smoothstep(.34,.85,SAMPLE_TEXTURE2D(_Known,sampler_Known,i.map).r);
                half3 lit=i.tint.rgb;
                if(m<.5)
                {
                    // Weighted contact shadow. A boxier centre avoids halos around the edge of a slab.
                    float kind=lerp(rr,max(p.x*p.x,p.y*p.y),t);
                    float a=fade*(1-smoothstep(.18,.98,kind));
                    return half4(lit*a,a);
                }
                if(m<1.5)
                {
                    // Surface light pool or small glow on glass.
                    float f=saturate(1-rr);
                    return half4(lit*fade*f*f*(.21+2.1*exp2(-10*rr)),0);
                }
                if(m<2.5)
                {
                    // Measured along the shot, so long streaks do not get thicker.
                    float y=p.y*p.y,x=p.x*p.x,shape=saturate(1-x);
                    float center=exp2(-64*y)*shape;
                    float edge=exp2(-7*y)*shape*shape;
                    return half4((lit*edge*3.4+(lit+.67)*center*3.1)*fade,0);
                }
                if(m>9.5)
                {
                    // Jet expansion at the lip, then a tapering column of
                    // shock diamonds. Additive radiance still obeys the fog.
                    float u=p.x*.5+.5;
                    float2 flow=SAMPLE_TEXTURE2D(_Mist,sampler_Mist,float2(u*1.3-t,p.y*.24+t*.19)).rg-.5;
                    float cell=abs(frac(u*3.85+.16+flow.x*.23)-.5)*2;
                    float wave=1-cell;
                    float radius=(.35+.15*smoothstep(0,.15,u)+wave*.14)*(1-.73*u)+.035;
                    float v=abs(p.y+flow.y*.31*u)/radius;
                    float halo=exp2(-1.84*v*v);
                    float core=exp2(-8.9*v*v)*(.53+wave*.96);
                    float taper=(1-smoothstep(.48,1,u))*(1-.38*u);
                    float3 outer=lerp(float3(.18,.39,1.42),float3(1.87,.38,.041),smoothstep(.025,.32,u));
                    float3 jet=outer*halo+float3(2.05,1.57,.92)*core;
                    return half4(jet*(fade*taper*(1+flow.x*.29)),0);
                }
                float2 tuv=p*float2(.422,.513)+float2(t*.07,-t*.161);
                half3 plume=SAMPLE_TEXTURE2D(_Mist,sampler_Mist,tuv).rgb;
                float radius=rr*1.19+(plume.r-.51)*1.11+(plume.g-.48)*.31;
                if(m<3.5)
                {
                    float2 detail=SAMPLE_TEXTURE2D(_Mist,sampler_Mist,p*1.123+t*float2(.154,.26)).rg;
                    float2 lobe=SAMPLE_TEXTURE2D(_Mist,sampler_Mist,p*2.273+plume.gb*.377+t*float2(.336,-.323)).rg;
                    float heat=saturate(1.104-radius*.854-t*.623+(.494-detail.r)*.966+(.484-lobe.x)*.538);
                    heat*=1-smoothstep(.83,1,rr);
                    float3 c=lerp(half3(.49,.022,.003),half3(1,.229,.014),smoothstep(.34,.73,heat));
                    c=lerp(c,half3(2.362,1.327,.561),smoothstep(.797,.99,heat));
                    return half4(c*lit*(fade*heat*2.867),0);
                }
                if(m<4.5)
                {
                    float2 uv2=(p.yx*float2(-.638,.771)+t*float2(.094,.257));
                    half3 fold=SAMPLE_TEXTURE2D(_Mist,sampler_Mist,uv2).rgb;
                    float2 curl=(fold.xy-.5)*float2(.37,.31);
                    float2 uv3=p*1.573+curl+t*float2(-.11,.028);
                    float3 micro=SAMPLE_TEXTURE2D(_Mist,sampler_Mist,uv3).rgb;
                    float core=1.051-rr-.872*(plume.r-.43)-.619*(fold.g-.49)-.339*(micro.r-.45);
                    // A lit outer lobe and denser cool centre. Dust plumes
                    // receive the same wrap light without hot internal embers.
                    float density=smoothstep(.016,.588,core)*(1-smoothstep(.751,1,rr));
                    float plumeDepth=saturate(.79+fold.g*.545-plume.r*.318);
                    float opacity=density*fade*plumeDepth;
                    float u=saturate(.53+dot(p,float2(-.327,.341))+.883*(fold.g-.51)+.64*(micro.r-.5));
                    float haze=saturate(.592-.39*p.x+.247*p.y+.831*(micro.g-.5));
                    float3 c=lit*(.33+u*1.315);
                    float fringe=(1-smoothstep(.23,.552,core))*haze;
                    c+=half3(.174,.136,.106)*fringe*(.287+u*.854);
                    c+=half3(.096,.087,.081)*smoothstep(.576,.9,u)*.715;
                    c+=half3(.956,.133,.014)*saturate(.506-t)*saturate(.771-p.y*.5+plume.r-.47)*
                        saturate((micro.r-.211)*2.33);
                    return half4(c*opacity,opacity);
                }
                if(m<5.5)
                {
                    float2 salt=SAMPLE_TEXTURE2D(_Mist,sampler_Mist,p*float2(2,4)+t*.01).gb;
                    float2 ripple=SAMPLE_TEXTURE2D(_Mist,sampler_Mist,p*float2(.92,6.54)+t*.043).gb;
                    float glints=smoothstep(.26,.644,ripple.x+plume.r*.19)*(.442+ripple.y*1.74);
                    float band=smoothstep(.16,.612,salt.x+plume.r*.218);
                    // Lock each broken reflection to the same pools as the
                    // apron. Motion of a lamp moves the light, not the puddle.
                    float2 world=i.map*_Chart.zw-.5;
                    float haze=variation(world*.094+_Harbour);
                    float grain=variation(world*.57+1.53);
                    float grit=variation(world*2.87);
                    float dust=SAMPLE_TEXTURE2D(_PaintPatina,sampler_PaintPatina,world/12).g;
                    float drift=SAMPLE_TEXTURE2D(_PaintPatina,sampler_PaintPatina,distortFilm(world)*.53+.23).r;
                    float film=filmDepth(grain,haze,drift,grit,dust);
                    float wet=mirrorArea(film);
                    float2 joint=abs(frac((world+.5)*.5)-.5);
                    float mortar=smoothstep(.477,.499,max(joint.x,joint.y));
                    float lobe=variation(world*float2(5.13,8.91)+ripple*.19);
                    float shine=lerp(.231,1.148,wet)*lerp(.552,1.43,smoothstep(.256,.838,lobe+.16*grit));
                    shine*=1-.73*mortar;
                    float reflectionAxis=saturate(1-abs(p.x+(salt.r-.5)*.611+(lobe-.5)*.16));
                    float sheen=pow(reflectionAxis,3.06)*saturate(1-p.y*p.y);
                    return half4(lit*fade*sheen*(.171+salt.y*1.966)*band*(.67+.832*glints)*shine,0);
                }
                if(m<6.5)
                {
                    float a=fade*saturate(1-abs(p.y)*abs(p.y))*smoothstep(.24,.62,plume.g)*(.36+.64*step(.23,frac((p.x+.1)*4)));
                    return half4(lit*a,a);
                }
                if(m>8.5)
                {
                    float chip=abs(p.x+.26*p.y)+abs(p.y)*.88;
                    float coverage=(1-smoothstep(.82,1.04,chip))*fade;
                    half3 body=lit*(.286+smoothstep(-.04,.14,p.x+p.y*.683));
                    body+=half3(.665,.112,.012)*max(0,.826-t)*(1-smoothstep(.1,.818,p.y));
                    return half4(body*coverage,coverage);
                }
                if(m>7.5)
                {
                    float band=abs(rr-.834+(plume.g-.52)*.153);
                    float ring=(1-smoothstep(.024,.24,band))*(.49+.516*plume.b);
                    return half4(lit*.448*ring*fade,.086*ring*fade);
                }
                float a=fade*saturate(.94-radius)*(.57+plume.b*.37);
                return half4(lit*a,a);
            }
            ENDHLSL
        }
    }
}
