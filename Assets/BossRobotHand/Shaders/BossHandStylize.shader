Shader "Hidden/BossHand/Stylize"
{
    Properties { _MainTex ("Capture", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragment
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex, _SurfaceData;
            float4 _SurfaceControls, _EdgeControls;
            float4 _MainTex_TexelSize;
            float4 _SilhouetteInk, _OcclusionInk;
            float _Shades, _PaletteLevels;
            float occupied(float2 uv) { return step(0.25, tex2D(_MainTex, uv).a); }
            float3 surfaceNormal(float4 geometry)
            {
                float2 oct = geometry.rg * 2 - 1;
                float3 n = float3(oct, 1 - abs(oct.x) - abs(oct.y));
                n.xy -= (step(0, n.xy) * 2 - 1) * max(-n.z, 0);
                return normalize(n);
            }

            float silhouetteAt(float2 uv, float2 texel)
            {
                float coverage = 0;
                int rings = (int)ceil(_EdgeControls.x);
                [loop]
                for (int ring = 1; ring <= rings; ring++)
                {
                    float weight = saturate(_EdgeControls.x - ring + 1);
                    float2 x = float2(texel.x, 0) * ring;
                    float2 y = float2(0, texel.y) * ring;
                    float4 neighbors = float4(occupied(uv+x), occupied(uv-x), occupied(uv+y), occupied(uv-y));
                    // Preserve narrow openings between two facing edges.
                    if (neighbors.x * neighbors.y + neighbors.z * neighbors.w > 0) return 0;
                    coverage = max(coverage, weight * max(max(neighbors.x, neighbors.y), max(neighbors.z, neighbors.w)));
                    float diagonals = max(max(occupied(uv+x+y), occupied(uv+x-y)),
                                          max(occupied(uv-x+y), occupied(uv-x-y)));
                    coverage = max(coverage, diagonals * saturate(_EdgeControls.x - ring * 1.4142 + 1));
                }
                return coverage;
            }

            float occlusionAt(float2 uv, float2 direction, float4 center, int ring)
            {
                float2 boundary = uv + direction * ring;
                float4 nearSide = tex2D(_SurfaceData, boundary);
                if (nearSide.a < .01) return 0;
                float jump = (center.b - nearSide.b) * 10;
                float sensitivity = _EdgeControls.w;
                bool samePart = center.a == nearSide.a;
                float threshold = _EdgeControls.z * (samePart
                    ? lerp(3.0, 1.8, sensitivity) : lerp(1.4, .75, sensitivity));
                if (jump <= threshold) return 0;

                float4 farSupport = tex2D(_SurfaceData, uv - direction);
                float4 nearSupport = tex2D(_SurfaceData, boundary + direction);
                // Reduce gradual slopes across either side of the boundary.
                float farSlope = farSupport.a == center.a ? abs(farSupport.b - center.b) : 0;
                float nearSlope = nearSupport.a == nearSide.a ? abs(nearSide.b - nearSupport.b) : 0;
                float residual = jump - max(farSlope, nearSlope) * 10 * ring;
                return smoothstep(threshold, threshold * 1.6, residual);
            }

            float occlusionStroke(float2 uv, float2 texel)
            {
                float4 center = tex2D(_SurfaceData, uv);
                if (center.a < .01) return 0;
                float stroke = 0;
                float2 x = float2(texel.x, 0), y = float2(0, texel.y);
                int rings = (int)ceil(_EdgeControls.y);
                [loop]
                for (int ring = 1; ring <= rings; ring++)
                {
                    float weight = saturate(_EdgeControls.y - ring + 1);
                    float spanX = max(occlusionAt(uv, x, center, ring), occlusionAt(uv, -x, center, ring));
                    float spanY = max(occlusionAt(uv, y, center, ring), occlusionAt(uv, -y, center, ring));
                    stroke = max(stroke, weight * max(spanX, spanY));
                }
                return stroke;
            }

            float contactSample(float2 uv, float depth)
            {
                float other = tex2D(_SurfaceData, uv).b;
                float gap = (depth - other) * 10;
                return smoothstep(.025, .08, gap) * (1 - smoothstep(.20, .45, gap)) * step(.01, other);
            }

            float3 shadeArmor(float2 uv, float2 texel, float3 color)
            {
                float4 center = tex2D(_SurfaceData, uv);
                if (center.a < .01) return color;
                float3 normal = surfaceNormal(center);
                if (_SurfaceControls.w > 0)
                {
                    float facing = saturate(.5 + .5 * dot(normal, float3(-.38, .59, .714)));
                    float levels = max(1, _Shades - 1);
                    float tone = floor(facing * levels + .5) / levels;
                    color *= lerp(.76, 1.06, tone);
                }
                color *= 1 - _SurfaceControls.z * smoothstep(4.65, 6.5, center.b * 10);
                UNITY_BRANCH
                if (_SurfaceControls.y > 0)
                {
                    float2 reach = max(texel * 2, float2(.014, .014));
                    float ao = contactSample(uv + float2(reach.x, 0), center.b) +
                               contactSample(uv - float2(reach.x, 0), center.b) +
                               contactSample(uv + float2(0, reach.y), center.b) +
                               contactSample(uv - float2(0, reach.y), center.b);
                    color *= 1 - _SurfaceControls.y * saturate(ao * .4);
                }
                return color;
            }

            fixed4 fragment(v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                float4 pixel = tex2D(_MainTex, uv);
                float2 texel = abs(_MainTex_TexelSize.xy);
                if (pixel.a < 0.25)
                {
                    float coverage = 0;
                    UNITY_BRANCH
                    if (_EdgeControls.x > 0) coverage = silhouetteAt(uv, texel);
                    return fixed4(_SilhouetteInk.rgb, coverage * _SilhouetteInk.a);
                }

                if (pixel.a > 0.75)
                {
                    float3 color = LinearToGammaSpace(pixel.rgb);
                    UNITY_BRANCH
                    if (dot(_SurfaceControls.yzw, float3(1,1,1)) > 0)
                        color = shadeArmor(uv, texel, color);
                    float value = max(color.r, max(color.g, color.b));
                    if (_Shades > 1)
                    {
                        // Quantize the highlights within the existing dark/bright armor bands.
                        float band = floor(value * 3.99);
                        float stepValue = floor(frac(value * 4) * (_Shades - 1) + .5) / (_Shades - 1);
                        color *= min(1.0, (band + stepValue) * .25) / max(value, .001);
                    }

                    if (_PaletteLevels > 0)
                    {
                        float blue = color.b - color.r;
                        float family = blue > .18 ? 3 : blue > .105 ? 2 : blue > .04 ? 1 : 0;
                        float lum = dot(color, float3(.26,.56,.18));
                        lum = floor(lum * (_PaletteLevels-1) + .5) / (_PaletteLevels-1);
                        float3 bias = family * float3(-.027,-.018,.040);
                        color = saturate(lum + bias * saturate(lum * 8) * (1 - .7 * lum));
                    }
                    pixel.rgb = GammaToLinearSpace(color);
                    UNITY_BRANCH
                    if (_SurfaceControls.x > 0 && _EdgeControls.y > 0)
                    {
                        float stroke = occlusionStroke(uv, texel) * _OcclusionInk.a;
                        pixel.rgb = lerp(pixel.rgb, _OcclusionInk.rgb, stroke);
                    }
                }

                return fixed4(pixel.rgb, 1);
            }
            ENDCG
        }
    }
}
