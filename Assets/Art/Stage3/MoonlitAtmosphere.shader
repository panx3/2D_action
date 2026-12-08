Shader "IronBallGirl/Stage3 Moonlit Atmosphere"
{
    Properties
    {
        [PerRendererData] _MainTex ("Layer Sprite", 2D) = "white" {}
        _Color ("Layer Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _Flip ("Flip", Vector) = (1, 1, 1, 1)
        [Toggle(_GROUND_MIST)] _GroundMist ("Ground Mist", Float) = 0
        _Tint ("Moonlight Tint", Color) = (0.56, 0.66, 1, 1)
        _Accent ("Silver Tint", Color) = (0.76, 0.87, 1, 1)
        _MoonCenter ("Moon Center (Sprite UV)", Vector) = (0.64, 0.75, 0, 0)
        _HaloOpacity ("Halo Opacity", Range(0, 0.5)) = 0.22
        _RayOpacity ("Ray Opacity", Range(0, 0.35)) = 0.15
        _MistOpacity ("Mist Opacity", Range(0, 0.45)) = 0.19
        _MistHeight ("Mist Height (World Y)", Float) = 1.1
        _DriftSpeed ("Drift Speed", Range(0, 1)) = 0.18
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _ _GROUND_MIST
            #pragma multi_compile_instancing
            #include "UnitySprites.cginc"

            float4 _Tint, _Accent, _MoonCenter;
            float _HaloOpacity, _RayOpacity, _MistOpacity, _MistHeight, _DriftSpeed;

            struct Varyings
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 world : TEXCOORD1;
                fixed4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(appdata_t vertex)
            {
                v2f sprite = SpriteVert(vertex);
                Varyings output;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.vertex = sprite.vertex;
                output.uv = sprite.texcoord;
                output.world = mul(unity_ObjectToWorld, UnityFlipSprite(vertex.vertex, _Flip)).xy;
                output.color = sprite.color;
                return output;
            }

            float SoftBand(float value, float center, float width)
            {
                return 1 - smoothstep(0, width, abs(value - center));
            }

            fixed4 Frag(Varyings i) : SV_Target
            {
                float time = _Time.y * _DriftSpeed;
                float alpha;
                float silver;

                #if defined(_GROUND_MIST)
                    // World-anchored banks carry across the camera view at two drift speeds.
                    float x = i.world.x;
                    float y = i.world.y - _MistHeight;
                    float longWave = sin(x * 0.28 - time) + 0.45 * sin(x * 0.63 - time * 0.67);
                    float folds = sin(x * 0.78 - time * 0.77 + y * 1.28);
                    float lowBank = SoftBand(y + 0.65 - longWave * 0.54, 0, 1.65);
                    float highWisp = SoftBand(y - 1.25 - folds * 0.47, 0, 1.20);
                    float gaps = lerp(0.20, 1, smoothstep(-0.85, 0.9, longWave));
                    alpha = _MistOpacity * (lowBank * gaps * 0.83 + highWisp * (0.46 + folds * 0.24));
                    silver = saturate(0.24 + highWisp * 0.42);
                #else
                    // This Full Rect sprite shares the moon's framing, keeping the shafts tied
                    // to the disc during camera travel, intro zoom and respawn.
                    float2 fromMoon = (i.uv - _MoonCenter.xy) * float2(1.777778, 1);
                    float radius = length(fromMoon);
                    float halo = (1 - smoothstep(0.20, 0.47, radius)) * _HaloOpacity;
                    float down = max(0, -fromMoon.y);
                    float angle = (fromMoon.x + down * 0.36) / (down + 0.15);
                    float softFan = SoftBand(angle, 0, 1.02) * 0.28;
                    float streaks = SoftBand(angle, -0.41, 0.22) * 0.50
                        + SoftBand(angle, 0.02, 0.28) * 0.67
                        + SoftBand(angle, 0.47, 0.21) * 0.34;
                    float cloudy = lerp(0.64, 1, 0.5 + 0.5 * sin(i.uv.x * 13 + i.uv.y * 7 - time * 0.46));
                    float rayLength = smoothstep(0.07, 0.22, down) * (1 - smoothstep(0.52, 0.80, down));
                    alpha = halo + _RayOpacity * (softFan + streaks) * cloudy * rayLength;
                    silver = 1 - smoothstep(0.24, 0.58, radius);
                #endif

                float3 tint = lerp(_Tint.rgb, _Accent.rgb, silver);
                return fixed4(tint * i.color.rgb, saturate(alpha) * i.color.a);
            }
            ENDCG
        }
    }
}
