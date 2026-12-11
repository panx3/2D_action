Shader "Hidden/IronBallGirl/TiltShift"
{
    Properties { [PerRendererData] _MainTex ("Canvas Texture", 2D) = "white" {} }

    SubShader
    {
        Tags { "Queue" = "Transparent" }
        Cull Off ZWrite Off ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"

        sampler2D _GrabTexture;
        float4 _GrabTexture_TexelSize;
        float4 _FocusSettings; // top focus edge, bottom focus edge, top transition, bottom transition
        float2 _BlurStrength;
        float2 _DarkeningStrength;
        static const float MinSigma = 0.25;

        struct Varyings
        {
            float4 position : SV_POSITION;
            float4 grabPosition : TEXCOORD0;
            float yFromTop : TEXCOORD1;
        };

        Varyings vert(appdata_base input)
        {
            Varyings output;
            output.position = UnityObjectToClipPos(input.vertex);
            output.grabPosition = ComputeGrabScreenPos(output.position);
            output.yFromTop = 1.0 - input.texcoord.y;
            return output;
        }

        float2 GetEdgeWeights(float y)
        {
            float top = smoothstep(0.0, _FocusSettings.z, _FocusSettings.x - y);
            float bottom = smoothstep(0.0, _FocusSettings.w, y - _FocusSettings.y);
            return float2(top, bottom);
        }

        float4 SampleFrame(float2 uv)
        {
            float2 inset = abs(_GrabTexture_TexelSize.xy) * 0.5;
            return tex2Dlod(_GrabTexture, float4(clamp(uv, inset, 1.0 - inset), 0, 0));
        }

        float3 Gaussian(float2 uv, float2 axis, float3 center, float sigma)
        {
            // Keep the taps adjacent at standard resolutions. Bound the work at large render sizes.
            const float maxRadius = 48.0;
            float desiredRadius = 2.5 * sigma;
            float stride = max(1.0, desiredRadius / maxRadius);
            int radius = 2 * (int)ceil(0.5 * min(maxRadius, desiredRadius));
            float sigmaInSamples = sigma / stride;
            float ratioStep = exp(-1.0 / (sigmaInSamples * sigmaInSamples));
            float weight = sqrt(ratioStep);
            float nextRatio = weight * ratioStep;
            float3 sum = center;
            float totalWeight = 1.0;

            // Combine neighboring Gaussian weights in a bilinear sample, on both sides of the center.
            [loop] for (int tap = 1; tap < radius; tap += 2)
            {
                float nextWeight = weight * nextRatio;
                float pairWeight = weight + nextWeight;
                float offset = (tap + nextWeight / pairWeight) * stride;
                float2 delta = axis * offset;
                sum += (SampleFrame(uv - delta).rgb + SampleFrame(uv + delta).rgb) * pairWeight;
                totalWeight += 2.0 * pairWeight;

                weight = nextWeight * nextRatio * ratioStep;
                nextRatio *= ratioStep * ratioStep;
            }
            return sum / totalWeight;
        }

        float GetSigma(float2 edgeWeights)
        {
            // The radius scales with frame height. Both axes use the same radius in pixels.
            return dot(edgeWeights, _BlurStrength) * (0.0175 * _GrabTexture_TexelSize.w);
        }

        float4 BlurHorizontal(Varyings input) : SV_Target
        {
            float sigma = GetSigma(GetEdgeWeights(input.yFromTop));
            if (sigma < MinSigma)
                discard;

            float2 uv = input.grabPosition.xy / input.grabPosition.w;
            float4 color = SampleFrame(uv);
            color.rgb = Gaussian(uv, float2(abs(_GrabTexture_TexelSize.x), 0), color.rgb, sigma);
            return color;
        }

        float4 BlurVerticalAndDarken(Varyings input) : SV_Target
        {
            float2 edgeWeights = GetEdgeWeights(input.yFromTop);
            float sigma = GetSigma(edgeWeights);
            float darkening = dot(edgeWeights, _DarkeningStrength);
            if (sigma < MinSigma && darkening <= 0.0)
                discard;

            float2 uv = input.grabPosition.xy / input.grabPosition.w;
            float4 color = SampleFrame(uv);
            UNITY_BRANCH if (sigma >= MinSigma)
                color.rgb = Gaussian(uv, float2(0, abs(_GrabTexture_TexelSize.y)), color.rgb, sigma);
            color.rgb *= 1.0 - darkening;
            return color;
        }
        ENDCG

        // Each capture belongs to this camera draw, including when two cameras render in a frame.
        GrabPass { Tags { "LightMode" = "Always" } }
        Pass
        {
            Name "TILT_SHIFT_HORIZONTAL"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment BlurHorizontal
            ENDCG
        }

        GrabPass { Tags { "LightMode" = "Always" } }
        Pass
        {
            Name "TILT_SHIFT_VERTICAL"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment BlurVerticalAndDarken
            ENDCG
        }
    }
}
