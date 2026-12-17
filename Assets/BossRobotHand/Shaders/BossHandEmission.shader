Shader "Hidden/BossHand/Emission"
{
    Properties
    {
        _MainTex ("Emission Mask", 2D) = "white" {}
        _SignalColor ("Signal", Vector) = (0.11, 0.92, 0.96, 1)
        _Strength ("Intensity", Float) = 1.65
        _CoreSignalColor ("Core Override", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragment
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _SignalColor;
            float4 _CoreSignalColor;
            float _Strength;
            struct v2f
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float core : TEXCOORD1;
            };
            v2f vert(appdata_img mesh)
            {
                v2f o;
                o.position = UnityObjectToClipPos(mesh.vertex);
                o.uv = mesh.texcoord.xy;
                // The front of the palm contains a round core and two separate side lights.
                o.core = step(mesh.vertex.z, -.43) * _CoreSignalColor.a;
                return o;
            }
            fixed4 fragment(v2f i) : SV_Target
            {
                float mask = tex2D(_MainTex, i.uv).r;
                float3 signal = lerp(_SignalColor.rgb, _CoreSignalColor.rgb, i.core);
                float3 light = mask * _Strength * lerp(signal, max(signal, 0.3), mask * 0.28);
                // Alpha tags emissive geometry in the private capture, including when off.
                return fixed4(saturate(float3(0.018, 0.027, 0.051) + light), 0.5);
            }
            ENDCG
        }
    }
}
