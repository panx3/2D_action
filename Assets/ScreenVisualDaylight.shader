Shader "Hidden/IronBallGirl/Screen Visual Daylight"
{
    Properties
    {
        _LightColor ("Light Color", Color) = (1, 0.89, 0.67, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.23
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off
        Blend One One
        ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "ScreenVisualDaylight.cginc"

            float4 _LightColor;
            float _Opacity;

            half4 frag(v2f_img input) : SV_Target
            {
                float drift = sin(_SV_Time * 0.47 + input.uv.y * 5.0) * 0.014;
                float shaft = DaylightShaft(input.uv, drift);
                float2 halo = (input.uv - float2(0.50, 0.82)) * float2(4.2, 2.6);
                float scatter = (1 - smoothstep(0.0, 1.0, dot(halo, halo)))
                    * smoothstep(0.0, 0.18, 1 - input.uv.y) * 0.22;
                float light = (shaft + scatter) * _Opacity;
                return half4(_LightColor.rgb * light, 0);
            }
            ENDCG
        }
    }
}
