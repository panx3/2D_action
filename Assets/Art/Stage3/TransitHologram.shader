Shader "IronBallGirl/Stage3 Transit Hologram"
{
    Properties
    {
        _SignalColor ("Projection Color", Color) = (0.24, 0.87, 1, 1)
        _Brightness ("Projection Opacity", Range(0, 1)) = 0.73
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Lighting Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            fixed4 _SignalColor;
            float _Brightness;
            float _SV_Backlight;

            struct Varyings
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float offset : TEXCOORD1;
            };

            Varyings Vert(appdata_base input)
            {
                Varyings output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = input.texcoord;
                output.offset = dot(mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xy, float2(0.183, 0.07));
                return output;
            }

            float Line(float2 samplePosition, float2 start, float2 end, float width)
            {
                float2 delta = end - start;
                float along = saturate(dot(samplePosition - start, delta) / dot(delta, delta));
                return 1 - smoothstep(width * 0.45, width, length(samplePosition - start - delta * along));
            }

            float Station(float2 samplePosition, float2 position)
            {
                float radius = length((samplePosition - position) * float2(1.24, 1));
                return 1 - smoothstep(0.014, 0.026, abs(radius - 0.024));
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                float time = _Time.y + input.offset;
                float faultTime = frac(time / 5.6) * 5.6;
                float dropout = smoothstep(4.65, 4.74, faultTime) * (1 - smoothstep(4.91, 5.14, faultTime));
                float2 uv = input.uv;
                float damagedRow = step(0.6, uv.y) * step(uv.y, 0.78);
                uv.x += damagedRow * dropout * 0.04 * sin(floor(time * 21));
                float width = lerp(0.035, 0.45, saturate(uv.y / 0.36));
                float beam = (1 - smoothstep(0.08, 1, abs(uv.x - 0.5) / width))
                    * (1 - smoothstep(0.24, 0.50, uv.y)) * smoothstep(0, 0.045, uv.y);
                float2 frameOffset = abs(uv - float2(0.5, 0.65));
                float frameEdge = max(frameOffset.x / 0.45, frameOffset.y / 0.30)
                    + saturate((frameOffset.x - 0.37) * 12) * saturate((frameOffset.y - 0.23) * 13) * 0.15;
                float within = 1 - smoothstep(0.99, 1.01, frameEdge);
                float border = (1 - smoothstep(0.015, 0.04, abs(frameEdge - 0.98))) * within;
                float grid = max(1 - smoothstep(0, 0.045, abs(frac(uv.x * 9) - 0.5)),
                                 1 - smoothstep(0, 0.045, abs(frac(uv.y * 9) - 0.5)));

                // A broken-station route map, with a separate spur and a traveling signal.
                float2 west = float2(0.18, 0.52);
                float2 junction = float2(0.35, 0.68);
                float2 terminal = float2(0.50, 0.68);
                float2 east = float2(0.62, 0.82);
                float2 spur = float2(0.45, 0.48);
                float2 branch = float2(0.59, 0.48);
                float trunk = max(Line(uv, west, junction, 0.020), Line(uv, junction, terminal, 0.020));
                trunk = max(trunk, Line(uv, terminal, east, 0.020));
                float secondary = max(Line(uv, junction, spur, 0.016), Line(uv, spur, branch, 0.018));
                float stations = max(max(Station(uv, west), Station(uv, junction)),
                    max(Station(uv, east), Station(uv, branch)));
                float travel = frac(time * 0.42);
                float relayProgress = trunk * (1 - smoothstep(0.006, 0.12, abs(uv.x - lerp(0.17, 0.63, travel))));
                float ringDistance = length((uv - float2(0.79, 0.68)) * float2(1.4, 1));
                float ring = 1 - smoothstep(0.012, 0.026, abs(ringDistance - 0.08));
                float bars = Line(uv, float2(0.73, 0.50), float2(0.84, 0.50), 0.014)
                    + Line(uv, float2(0.73, 0.45), float2(0.79, 0.45), 0.013);
                float scan = 0.71 + 0.29 * step(0.28, frac(uv.y * 48 - time * 1.15));
                float panel = within * (0.062 + 0.12 * grid + 0.39 * border
                    + 0.63 * trunk + 0.32 * secondary + 0.57 * stations
                    + 0.34 * ring + 0.37 * bars + 0.35 * relayProgress);
                float alpha = saturate(_Brightness * (beam * 0.24 + panel * scan * (1 - 0.78 * dropout)));
                float3 color = lerp(_SignalColor.rgb, float3(0.77, 0.98, 1), saturate(0.45 * relayProgress + 0.38 * stations));
                return fixed4(color * alpha * (1 - _SV_Backlight), alpha);
            }
            ENDCG
        }
    }
}
