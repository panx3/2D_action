Shader "Hidden/BossHand/Emission"
{
    Properties
    {
        _MainTex ("Emission Mask", 2D) = "white" {}
        _SignalColor ("Signal", Vector) = (0.11, 0.92, 0.96, 1)
        _Strength ("Intensity", Float) = 1.65
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragment
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _SignalColor;
            float _Strength;
            fixed4 fragment(v2f_img i) : SV_Target
            {
                float mask = tex2D(_MainTex, i.uv).r;
                float3 light = mask * _Strength * lerp(_SignalColor.rgb, max(_SignalColor.rgb, 0.3), mask * 0.28);
                // Alpha tags emissive geometry in the private capture, including when off.
                return fixed4(saturate(float3(0.018, 0.027, 0.051) + light), 0.5);
            }
            ENDCG
        }
    }
}
