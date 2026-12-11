Shader "Hidden/IronBallGirl/Screen Visual Frame Lens"
{
    Properties { [PerRendererData] _MainTex ("Canvas Texture", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Cull Off ZWrite Off ZTest Always

        GrabPass { "_ScreenVisualLensFrame" }

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _ScreenVisualLensFrame;
            float4 _ScreenVisualLensFrame_TexelSize;
            float4 _Lens; // softness, falloff, viewport aspect

            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 frame : TEXCOORD0;
                float2 uv : TEXCOORD1;
            };

            Varyings vert(appdata_base input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.frame = ComputeGrabScreenPos(output.position);
                output.uv = input.texcoord;
                return output;
            }

            float4 SampleFrame(float2 uv)
            {
                float2 inset = abs(_ScreenVisualLensFrame_TexelSize.xy) * 0.5;
                return tex2D(_ScreenVisualLensFrame, clamp(uv, inset, 1 - inset));
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2 - 1;
                // An elliptical lens edge with gentle vertical falloff. The main
                // view and the middle of the playing surface keep the source pixels.
                float aspectWeight = clamp(_Lens.z / 1.7778, 0.70, 1.23);
                float frameEdge = smoothstep(0.46, 1.45, dot(p * p, float2(0.90 * aspectWeight, 0.83)));
                float vertical = smoothstep(0.82, 1.0, abs(p.y)) * 0.18;
                float mask = max(frameEdge, vertical);
                if (mask <= 0.001) discard;

                float2 uv = input.frame.xy / input.frame.w;
                float4 source = SampleFrame(uv);
                float3 color = source.rgb;
                UNITY_BRANCH if (_Lens.x > 0.001)
                {
                    float2 stepUV = abs(_ScreenVisualLensFrame_TexelSize.xy)
                        * max(1, _ScreenVisualLensFrame_TexelSize.w / 550.0);
                    float3 sum = 0;
                    [unroll] for (int y = -1; y <= 1; y++)
                    [unroll] for (int x = -1; x <= 1; x++)
                        sum += SampleFrame(uv + float2(x, y) * stepUV).rgb * ((2 - abs(x)) * (2 - abs(y)));
                    color = lerp(color, sum * (1.0 / 16.0), mask * _Lens.x);
                }
                float falloff = mask * _Lens.y;
                float3 cornerTint = float3(0.69, 0.82, 0.98);
                color *= lerp(1, cornerTint, falloff * 2.0) * (1 - falloff * 0.68);
                return half4(color, source.a);
            }
            ENDCG
        }
    }
}
