Shader "IronBallGirl/Stage3 Failing Display"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _DropoutInterval ("Signal failure interval (seconds)", Range(5,20)) = 9
        _DropoutStrength ("Signal failure strength", Range(0,1)) = 0.76
        [MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SignalVert
            #pragma fragment SignalFrag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ PIXELSNAP_ON
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            #include "../../ScreenVisualLighting.cginc"

            float _DropoutInterval, _DropoutStrength;
            struct SignalOutput
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 world : TEXCOORD1;
                float time : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            SignalOutput SignalVert(appdata_t v)
            {
                v2f sprite = SpriteVert(v);
                SignalOutput output;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.vertex = sprite.vertex;
                output.color = sprite.color;
                output.uv = sprite.texcoord;
                output.world = mul(unity_ObjectToWorld, UnityFlipSprite(v.vertex, _Flip)).xy;
                float2 origin = mul(unity_ObjectToWorld, float4(0,0,0,1)).xy;
                output.time = _Time.y + abs(dot(origin, float2(1.29, 0.67)));
                return output;
            }

            fixed4 SignalFrag(SignalOutput i) : SV_Target
            {
                fixed4 source = SampleSpriteTexture(i.uv);
                // Both displays are painted cyan against purple housings.
                float screen = smoothstep(0.04, 0.25, min(source.g - source.r, source.b - source.r));
                float cycleTime = i.time / _DropoutInterval;
                float dropoutAt = 0.28 + 0.52 * frac(floor(cycleTime) * 0.618);
                float sinceDropout = (frac(cycleTime) - dropoutAt) * _DropoutInterval;
                float dropout = smoothstep(0.02, 0.075, sinceDropout) * (1 - smoothstep(0.2, 0.34, sinceDropout));
                float scan = 1 - smoothstep(0.008, 0.04, abs(frac(i.uv.y + i.time * 0.38) - 0.5));
                float reconnect = smoothstep(0.43, 0.46, sinceDropout) * (1 - smoothstep(0.55, 0.58, sinceDropout));
                float signal = 1 - saturate((dropout + reconnect * 0.68) * _DropoutStrength + scan * 0.16);
                source.rgb *= lerp(1, signal * 1.10, screen);

                fixed4 color = source * i.color;
                // The Stage3 prop prefabs receive local lights on the Default layer.
                color.rgb *= ScreenVisualLight(i.world, 0, 1, 1) * color.a;
                return color;
            }
            ENDCG
        }
    }
}
