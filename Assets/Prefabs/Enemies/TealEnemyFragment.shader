Shader "IronBallGirl/Teal Enemy Fragment"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment TealFrag
            #pragma multi_compile_instancing
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            fixed4 TealFrag(v2f input) : SV_Target
            {
                float4 c = SampleSpriteTexture(input.texcoord);
                // Repaint saturated orange panels, keeping steel, shadows and sparks.
                float paint = smoothstep(0.50, 0.80, (c.r - max(c.g, c.b)) / max(c.r, 0.001));
                float3 teal = float3(0.08 * c.r + 0.35 * c.b, c.r, 0.76 * c.r + 0.32 * c.g);
                c.rgb = lerp(c.rgb, teal, paint);
                c *= input.color;
                c.rgb *= c.a;
                return c;
            }
            ENDCG
        }
    }
}
