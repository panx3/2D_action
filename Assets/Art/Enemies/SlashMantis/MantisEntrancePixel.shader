Shader "IronBallGirl/Mantis Entrance Pixel"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _TexelsPerDot ("Source Texels Per Dot", Range(4,24)) = 14
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment PixelImpact
            #pragma multi_compile_instancing
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            float4 _MainTex_TexelSize;
            float _TexelsPerDot;

            fixed4 PixelImpact(v2f input) : SV_Target
            {
                float2 grid = _MainTex_TexelSize.xy * _TexelsPerDot;
                float2 sampleUv = (floor(input.texcoord / grid) + 0.5) * grid;
                fixed4 ink = SampleSpriteTexture(sampleUv);
                ink.rgb = floor(ink.rgb * 7.0 + 0.5) / 7.0;
                ink.a = floor(ink.a * 4.0 + 0.25) * 0.25;
                ink *= input.color;
                ink.rgb *= ink.a;
                return ink;
            }
            ENDCG
        }
    }
}
