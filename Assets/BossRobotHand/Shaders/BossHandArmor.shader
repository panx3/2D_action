Shader "Hidden/BossHand/Armor"
{
    Properties { _MainTex ("Armor Atlas", 2D) = "white" {} }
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
            fixed4 fragment(v2f_img i) : SV_Target { return fixed4(tex2D(_MainTex, i.uv).rgb, 1); }
            ENDCG
        }
    }
}
