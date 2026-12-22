Shader "IronBallGirl/Stage3 Eclipse Sanctum"
{
    Properties
    {
        [PerRendererData] _MainTex ("West wall", 2D) = "white" {}
        _Arcade ("Passage stonework", 2D) = "black" {}
        [HideInInspector] _Opening ("Opening", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Arcade;
            float _Opening;
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 tint : COLOR;
            };
            Varyings vert(appdata_full input)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(input.vertex);
                o.uv = input.texcoord.xy;
                o.tint = input.color;
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                fixed4 wall = tex2D(_MainTex, i.uv) * i.tint;
                // Coordinates in the passage, relative to the sill of the sliding gate.
                float2 p = floor((i.uv * float2(46.08,40.96) - float2(6.16,0.98)) * 24) / 24;
                if (p.y >= 0 && p.y < 5.4 && p.x >= -0.55 && p.x < 10)
                {
                    float3 blue = float3(0.35,0.67,0.87);
                    float u = frac((p.x - 0.42) / 3.2);
                    float2 arcadeUV = float2((1 + u) / 3, lerp(0.13, 0.845, p.y / 5.4));
                    float3 arcade = tex2D(_Arcade, arcadeUV).rgb;
                    float slit = abs(u - 0.5) * 3.2;
                    float pointed = slit + max(0, p.y - 3.15) * 0.45;
                    float light = (1 - smoothstep(0.16, 0.22, pointed)) * step(2.1, p.y);
                    float bars = step(0.025, slit) * step(0.035, abs(p.y - 2.88));
                    float ray = abs(frac((p.x - 0.42 - (2.2 - p.y)*0.42) / 3.2) - 0.5) * 3.2;
                    float shaft = (1 - smoothstep(0.04, 0.84, ray)) * (1 - smoothstep(1.7,2.8,p.y));
                    wall.rgb = arcade * float3(0.5,0.54,0.7) + blue * (light * (0.12 + bars * 0.48)
                        + shaft * 0.15 + 0.13 * exp(-max(0,p.x)*0.54) * _Opening);
                    wall.a = 1;
                    float h = p.y - _Opening * 5.4;
                    if (abs(p.x) <= 0.5 && h >= 0)
                    {
                        float edge = abs(p.x);
                        float joint = step(0.93,frac(h * 0.75));
                        float bevel = step(0.36,edge) * (1-step(0.46,edge));
                        float3 stone = arcade * 0.65 + float3(0.05,0.04,0.08) + bevel * 0.12 - joint * 0.07;
                        float inlay = step(edge,0.05) + step(abs(abs(h - 2.7) + edge*1.45 - 0.50),0.055);
                        wall.rgb = stone + blue * saturate(inlay) * (0.62 + 0.28 * _Opening);
                    }
                }
                return wall;
            }
            ENDCG
        }
    }
}
