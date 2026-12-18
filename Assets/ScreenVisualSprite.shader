Shader "IronBallGirl/Screen Visual Sprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
        [HideInInspector] _SV_Layer ("Layer", Float) = 0
        [HideInInspector] _SV_EnvironmentReceiver ("Environment light receiver", Float) = 0
        [HideInInspector] _SV_ActorToneReceiver ("Actor tone receiver", Float) = 0
        [HideInInspector] _SV_SunsetContrast ("Sunset contrast", Float) = 0
        [HideInInspector] _SV_District ("Industrial district", Vector) = (1,1,1,1)
        [HideInInspector] _SV_DirectSunlight ("Direct sunlight, shelter count, player tint", Vector) = (0,0,0,0)
        [HideInInspector] _SolidSilhouette ("Solid silhouette", Float) = 0
        [HideInInspector] _GroundSeamEnabled ("Seam correction", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ PIXELSNAP_ON
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            #include "ScreenVisualLighting.cginc"
            #include "ScreenVisualDaylight.cginc"
            #include "GroundTileSeam.cginc"
            #include "Stage2Sunset.cginc"
            float _SV_Layer, _SV_EnvironmentReceiver, _SV_SunsetContrast, _SolidSilhouette;
            float4 _SV_District;
            float4 _SV_DirectSunlight;
            float4 _SV_SunlightShelters[6];
            float4 _SV_WorldTone;
            float _SV_WorldSaturation, _SV_ActorToneOnly, _SV_ActorToneReceiver;
            float _SV_ShadowStrength;
            struct SVOutput { float4 vertex:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; float2 world:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            SVOutput vert(appdata_t v)
            {
                v2f baseVertex = SpriteVert(v);
                SVOutput o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex=baseVertex.vertex; o.color=baseVertex.color; o.uv=baseVertex.texcoord;
                o.world=mul(unity_ObjectToWorld, UnityFlipSprite(v.vertex, _Flip)).xy;
                return o;
            }
            fixed4 frag(SVOutput i):SV_Target
            {
                fixed4 source = ApplyGroundSeam(SampleSpriteTexture(i.uv), i.world);
                fixed4 c = source * i.color;
                if (_SolidSilhouette > 0.5) c.a = step(0.42, source.a);
                if ((_SV_EnvironmentReceiver > 0.5 || _SV_DirectSunlight.z > 0) && _SV_DirectSunlight.x > 0)
                {
                    float shelter = 0;
                    [loop] for (int j = 0; j < (int)_SV_DirectSunlight.y; j++)
                    {
                        float4 area = _SV_SunlightShelters[j];
                        float2 inside = min(i.world - area.xy, area.zw - i.world);
                        shelter = max(shelter, smoothstep(-0.55, 1.10, min(inside.x, inside.y)));
                    }
                    float outdoor = (1 - 0.95 * shelter) * smoothstep(-13, -3, i.world.y);
                    float transmission = outdoor * (1 - _SV_DirectSunlight.w);
                    if (_SV_DirectSunlight.z > 0)
                    {
                        // Warm the painted colors without lifting black outlines or changing sprite alpha.
                        float3 warm = float3(1.08, 0.93, 0.74);
                        #ifndef UNITY_COLORSPACE_GAMMA
                        warm *= warm;
                        #endif
                        c.rgb *= lerp(1, warm, transmission * _SV_DirectSunlight.z);
                    }
                    else
                        c.rgb = Stage2DirectSunSurface(c.rgb, transmission, _SV_DirectSunlight.x);
                    c.rgb *= 1 - outdoor * _SV_DirectSunlight.w * _SV_DirectSunlight.x * 0.19;
                }
                else if (_SV_EnvironmentReceiver > 0.5 && _SV_SunsetContrast > 0)
                {
                    float sunlight = Stage2Sunlight(floor(i.world * 21) / 21);
                    c.rgb = Stage2SunlitSurface(c.rgb, smoothstep(0.10, 0.90, sunlight), _SV_SunsetContrast);
                }
                float3 lighting=ScreenVisualLight(i.world, _SV_Layer, 1, _SV_EnvironmentReceiver);
                if (_SV_EnvironmentReceiver > 0.5) c.rgb *= _SV_District.rgb;
                float litTone = smoothstep(0.05, 0.65, dot(c.rgb, float3(0.2126, 0.7152, 0.0722)));
                c.rgb *= lerp(1, lerp(0.83, 1.065, litTone), _SV_ShadowStrength);
                c.rgb = ApplySurfaceDaylight(c.rgb, i.world, lerp(1, 0.53, _SV_ActorToneReceiver));
                bool grade = _SV_ActorToneOnly < 0.5 || _SV_ActorToneReceiver > 0.5;
                if (grade && _SV_LightingEnabled > 0.5 && (_SV_WorldTone.a > 0.001 || _SV_WorldSaturation < 0.999))
                {
                    c.rgb*=lighting;
                    half luminance=dot(c.rgb,half3(0.2126,0.7152,0.0722));
                    c.rgb=lerp(luminance.xxx,c.rgb,_SV_WorldSaturation);
                    c.rgb=lerp(c.rgb,luminance*_SV_WorldTone.rgb,_SV_WorldTone.a);
                    c.rgb*=c.a;
                }
                else c.rgb*=lighting*c.a;
                return c;
            }
            ENDCG
        }
    }
}
