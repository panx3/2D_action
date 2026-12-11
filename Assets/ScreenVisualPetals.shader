Shader "IronBallGirl/Screen Visual Petals"
{
    Properties
    {
        _MainTex ("Petal Atlas", 2D) = "white" {}
        _PetalPixels ("Pixels Per Petal (Lower = Coarser)", Range(8,32)) = 16
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Lighting Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _PetalPixels;
            float2 _PetalDepth;
            struct Input { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Output { float4 vertex:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            Output vert(Input v) { Output o; o.vertex=UnityObjectToClipPos(v.vertex); o.color=v.color; o.uv=v.uv; return o; }
            float4 SamplePetal(float2 pixel, float atlasPixels)
            {
                float4 petal = tex2D(_MainTex, (pixel + 0.5) / atlasPixels);
                petal.a = step(0.5, petal.a);
                petal.rgb *= petal.a;
                return petal;
            }
            fixed4 frag(Output i):SV_Target
            {
                // Two cells per atlas axis. Sample one texel for each coarse
                // block so the grid follows each petal's turn and silhouette.
                float atlasPixels = floor(clamp(_PetalPixels, 8, 32) + 0.5) * 2;
                float2 pixel = min(floor(saturate(i.uv) * atlasPixels), atlasPixels - 1);
                float4 petal = SamplePetal(pixel, atlasPixels);
                if (_PetalDepth.x > 0.001)
                {
                    float cellSize = atlasPixels * 0.5;
                    float2 cellStart = floor(pixel / cellSize) * cellSize;
                    float4 soft = 0;
                    [unroll] for (int y = -1; y <= 1; y++)
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 samplePixel = clamp(pixel + float2(x, y), cellStart, cellStart + cellSize - 1);
                        soft += SamplePetal(samplePixel, atlasPixels) * ((2 - abs(x)) * (2 - abs(y)));
                    }
                    petal = lerp(petal, soft * (1.0 / 16.0), _PetalDepth.x);
                }
                petal.rgb *= i.color.rgb * i.color.a * (1 - _PetalDepth.y);
                petal.a *= i.color.a;
                return petal;
            }
            ENDCG
        }
    }
}
