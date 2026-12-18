Shader "IronBallGirl/Stage2 Sun Flare"
{
    Properties
    {
        [HideInInspector] _Source ("Viewport position, strength, aspect", Vector) = (0,0,0,1)
        [HideInInspector] _Band ("Viewport bottom, height", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "DisableBatching"="True" }
        GrabPass { "_Stage2BeforeFlare" }
        Cull Off ZWrite Off Lighting Off
        Blend One One
        ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Stage2Sunset.cginc"
            float4 _Source, _Band;
            sampler2D _Stage2BeforeFlare;

            struct Varyings { float4 vertex:SV_POSITION; float2 view:TEXCOORD0; float visible:TEXCOORD1; };

            // Sample the bright disk in the vertex stage, just four times per quad.
            float DiskLight(float2 offset)
            {
                float2 local = float2(_Source.x - 0.5, 0) + offset * _Band.w / float2(_Source.w, _Band.y);
                float4 grab = ComputeGrabScreenPos(UnityObjectToClipPos(float3(local, 0)));
                float3 rgb = tex2Dlod(_Stage2BeforeFlare, float4(grab.xy / grab.w, 0, 0)).rgb;
                float3 low = SunsetColor(float3(0.78, 0.64, 0.45));
                float3 high = SunsetColor(float3(0.94, 0.83, 0.65));
                float3 light = smoothstep(low, high, rgb);
                return min(light.r, min(light.g, light.b));
            }

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.view = float2(v.texcoord.x, _Band.x + v.texcoord.y * _Band.y);
                o.visible = 1;
                if (_Band.z > 0)
                {
                    float center = DiskLight(float2(0, 0));
                    float rim = DiskLight(float2(-0.5, 0)) + DiskLight(float2(0.5, 0))
                              + DiskLight(float2(0, -0.5)) + DiskLight(float2(0, 0.5));
                    o.visible = center * (0.2 + 0.2 * rim);
                }
                return o;
            }

            float Ghost(float2 ray, float radius)
            {
                float2 pixel = floor(ray * 384 + 0.5) / 384;
                float r = length(pixel) / radius;
                float edge = smoothstep(0.63, 0.89, r) * (1 - smoothstep(0.89, 1.06, r));
                return edge * 0.74 + (1 - smoothstep(0.15, 1, r)) * 0.26;
            }

            fixed4 frag(Varyings i) : SV_Target
            {
                float2 aspect = float2(_Source.w, 1);
                float2 ray = (i.view - _Source.xy) * aspect;
                float streak = (1 - smoothstep(0.017, 0.205, abs(ray.x))) * (1 - smoothstep(0.001, 0.010, abs(ray.y)));
                float2 axis = (0.5 - _Source.xy) * aspect;
                float3 gold = SunsetColor(float3(1, 0.84, 0.51));
                float3 copper = SunsetColor(float3(1, 0.53, 0.18));
                if (_Band.z > 0)
                {
                    float radiusSquared = dot(ray, ray);
                    float fade = 1 - smoothstep(0.14, 0.26, abs(ray.y));
                    float3 warmVeil = SunsetColor(float3(1, 0.60, 0.33)) * (0.75 * exp2(-radiusSquared * 53));
                    float3 paleGlare = SunsetColor(float3(1, 0.88, 0.70)) * (0.70 * exp2(-radiusSquared * 185));
                    float3 reflections = gold * (1.25 * streak + 0.88 * Ghost(ray - axis * 0.53, 0.025))
                                       + copper * (0.62 * Ghost(ray - axis * 1.48, 0.052))
                                       + gold * (0.94 * Ghost(ray - axis * 1.65, 0.012));
                    return float4(((warmVeil + paleGlare) * fade + reflections) * (_Band.z * _Source.z * i.visible), 0);
                }
                float glow = 1 - smoothstep(0.018, 0.115, length(ray));
                float2 first = lerp(_Source.xy, float2(0.5, 0.5), 0.53);
                float2 second = lerp(_Source.xy, float2(0.5, 0.5), 1.51);
                float nearGhost = Ghost((i.view - first) * aspect, 0.023);
                float farGhost = Ghost((i.view - second) * aspect, 0.034);
                float3 color = gold * (0.48 * streak + 0.15 * glow) + copper * (0.19 * nearGhost + 0.13 * farGhost);
                return float4(color * _Source.z, 0);
            }
            ENDCG
        }
    }
}
