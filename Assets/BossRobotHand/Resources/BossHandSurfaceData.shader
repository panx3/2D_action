Shader "Hidden/BossHand/SurfaceData"
{
    SubShader
    {
        Pass
        {
            Cull Back ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _HandPart;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 normal : TEXCOORD0;
                float depth : TEXCOORD1;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.normal = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.normal));
                o.depth = -UnityObjectToViewPos(v.vertex).z;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                // RG stores the octahedral normal, B stores linear depth, A stores the visible part ID.
                float3 n = normalize(i.normal);
                n /= abs(n.x) + abs(n.y) + abs(n.z);
                float2 folded = (1 - abs(n.yx)) * (step(0, n.xy) * 2 - 1);
                float2 oct = n.z < 0 ? folded : n.xy;
                return float4(oct * .5 + .5, i.depth * .1, _HandPart * .125);
            }
            ENDCG
        }
    }
}
