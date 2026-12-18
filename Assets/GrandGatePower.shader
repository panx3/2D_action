Shader "IronBallGirl/Grand Gate Power"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _PowerMask ("Electrical regions", 2D) = "black" {}
        [Toggle] _WarmConduits ("Copper conduit mask (RGBA)", Float) = 0
        _Color ("Tint", Color) = (1,1,1,1)
        [PerRendererData] _GatePower ("Charge", Range(0,1)) = 0
        [PerRendererData] _GatePulse ("Electrical pulse", Float) = 0
        [PerRendererData] _GateFlow ("Conduit pulse position", Float) = -1
        [MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ PIXELSNAP_ON
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            #include "ScreenVisualLighting.cginc"
            sampler2D _PowerMask;
            float _GatePower, _GatePulse, _WarmConduits, _GateFlow;
            struct Output { float4 vertex:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; float2 world:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Output vert(appdata_t v)
            {
                v2f b = SpriteVert(v);
                Output o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex=b.vertex; o.color=b.color; o.uv=b.texcoord;
                o.world=mul(unity_ObjectToWorld,UnityFlipSprite(v.vertex,_Flip)).xy;
                return o;
            }
            fixed4 frag(Output i):SV_Target
            {
                fixed4 s=SampleSpriteTexture(i.uv);
                float4 masks=tex2D(_PowerMask,i.uv);
                float charge=saturate(_GatePower);
                float mask=masks.r;
                float conduit=0;
                float3 spark=0;
                if (_WarmConduits > 0.5)
                {
                    // R covers the original yellow paint, G is the luminous core,
                    // B is distance along the route, and A preserves the other lights.
                    mask=masks.a*(1.0-masks.r);
                    float tone=saturate(dot(s.rgb,float3(0.25,0.55,0.20)));
                    float3 darkCopper=float3(0.145,0.102,0.078);
                    float3 litCopper=float3(0.396,0.271,0.192);
                    float3 amber=float3(1.0,0.63,0.28);
                    float3 hot=float3(1.0,0.91,0.66);
                    #ifndef UNITY_COLORSPACE_GAMMA
                    tone=sqrt(tone);
                    darkCopper=GammaToLinearSpace(darkCopper);
                    litCopper=GammaToLinearSpace(litCopper);
                    amber=GammaToLinearSpace(amber);
                    hot=GammaToLinearSpace(hot);
                    #endif
                    s.rgb=lerp(s.rgb,lerp(darkCopper,litCopper,tone),masks.r);
                    float distance=_GateFlow-masks.b;
                    float pulse=step(0.0,distance)*(1.0-smoothstep(0.036,0.19,distance));
                    // Keep the copper artwork between pulses. The unlock accent lights the whole route once.
                    float peak=max(pulse,smoothstep(0.16,1.0,_GatePulse));
                    conduit=masks.g*charge*(0.26+0.74*peak);
                    spark=lerp(amber,hot,peak);
                }
                s.rgb*=lerp(1.0,lerp(0.10,1.0,charge)+_GatePulse*charge,mask);
                float3 light=ScreenVisualLight(i.world,0,1);
                float3 lit=s.rgb*lerp(light,float3(1,1,1),mask*charge*0.65);
                fixed4 c=fixed4(lerp(lit,spark,conduit),s.a)*i.color;
                c.rgb*=c.a;
                return c;
            }
            ENDCG
        }
    }
}
