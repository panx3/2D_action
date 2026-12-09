Shader "IronBallGirl/Stage3 Moonlight Motes"
{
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

            struct Input { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Output { float4 vertex : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };

            Output vert(Input input)
            {
                Output output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            fixed4 frag(Output input) : SV_Target
            {
                // The shared particle system assigns one of four atlas cells. Draw an
                // occasional four-point sparkle among the smaller flecks.
                float2 sheet = min(saturate(input.uv) * 2, 1.9999);
                float variant = floor(sheet.x) + 2 * floor(sheet.y);
                float2 pixel = abs(floor(frac(sheet) * 9) - 4);
                float diamond = step(pixel.x + pixel.y, 1 + step(0.5, variant));
                float arm = step(min(pixel.x, pixel.y), 0.5)
                    * saturate((4 - max(pixel.x, pixel.y)) * 0.33);
                float sparkle = step(2.5, variant) * arm * 0.78;
                float opacity = max(diamond * lerp(0.67, 1, step(1.5, variant)), sparkle);
                return fixed4(input.color.rgb, input.color.a * opacity);
            }
            ENDCG
        }
    }
}
