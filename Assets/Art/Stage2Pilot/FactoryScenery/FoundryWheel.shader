Shader "IronBallGirl/Foundry Wheel"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite bounds", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = (v.texcoord.xy - 0.5) * 160;
                return o;
            }

            // A 24-tooth wheel on a 160-dot grid.
            float profile(float2 p, out float r, out float spoke, out float phase)
            {
                r = length(p);
                phase = atan2(p.y, p.x + 0.0001) * (8.0 / 6.2831853);
                float tooth = abs(frac(phase * 3 + 0.5) - 0.5) * 18.326;
                float rim = max(65 - r, min(75 - r, 4.25 - tooth - (r - 70) * 0.23));
                spoke = abs(frac(phase + 0.5) - 0.5) * r * 0.785398;
                float web = 5.4 + max(0, abs(r - 36) - 9) * 0.46 - spoke;
                return max(max(min(rim, r - 51), min(web, 55 - r)), 21 - r);
            }

            float grain(float2 p)
            {
                float3 q = frac(p.xyx * float3(0.1031,0.11369,0.13787));
                q += dot(q, q.yzx + 19.19);
                return frac((q.x + q.y) * q.z);
            }

            fixed4 frag(Varyings i):SV_Target
            {
                // World-fixed lighting and back plate, even on the mirrored axle.
                float2 dx = normalize(ddx(i.uv));
                float2 dy = float2(-dx.y, dx.x) * sign(dot(ddy(i.uv), float2(-dx.y, dx.x))) * _ProjectionParams.x;
                float2 p = floor(i.uv) + 0.5;
                float2 key = dy * 0.8 - dx * 0.6;
                float r, spoke, phase, a, b, c;
                float face = profile(p, r, spoke, phase);
                float back = profile(p + dx * 3 + dy * 4, a, b, c);
                clip(max(face,back) + 0.85);
                float2 n = p / max(1,r);
                float light = dot(n,key);
                float wear = grain(floor(p * 0.48));
                float oxide = grain(floor(p / 5)) * 0.68 + wear * 0.32;
                float glint = pow(abs(dot(n,normalize(key + dx * 0.34))), 16);
                float edge = face - profile(p + key * 1.6, a, b, c);
                float3 iron = float3(0.235,0.315,0.345);
                float3 bronze = float3(0.35,0.32,0.24);
                float3 ink = float3(0.045,0.065,0.105);
                float3 col = iron;
                if (r < 51) col *= spoke < 2.7 ? 0.66 : 1.05;
                if (r > 65) col *= 1.17;
                if (r < 21 || (r > 53 && r < 57)) col = bronze;
                if (abs(r-59)<0.8 || abs(r-52)<0.65 || abs(r-17)<1 || abs(r-10)<1.1) col = ink;
                if (r < 9) col = r < 6 ? iron * 0.54 : iron * 1.28;
                if (r < 3.5) col = ink;
                col *= 0.84 + 0.25 * light + 0.14 * wear;
                if (oxide > 0.72) col = lerp(col,bronze * 0.64,0.47);
                if (oxide < 0.16) col *= 0.68;
                float ring = abs(r-56)<0.85 || abs(r-19)<0.9 || abs(r-8)<0.7 || abs(r-63)<0.65;
                col += float3(0.16,0.15,0.11) * (ring * saturate(light + 0.30) + glint * (r > 50 ? 0.60 : 0.26));
                if (face < 2) col = edge > 0.45 ? lerp(iron,float3(0.50,0.53,0.46),wear * 0.66 + 0.21) : col * 0.4;
                // Raised rivets, with dark recessed sockets in the cast rim and hub.
                float boltRadius = r < 30 ? 13.8 : 60.5;
                float2 bolt = float2(r - boltRadius, (frac(phase + 0.5)-0.5) * boltRadius * 0.785398);
                float d = length(bolt);
                if (d < 3.1) col = ink;
                if (d < 2.05) col = bronze * (1 + 0.45 * dot(bolt,float2(light,dot(float2(-n.y,n.x),key))));
                if (face < 0) col = back < 0.8 ? ink : iron * (0.28 + 0.26 * saturate(light + 0.5));
                // Match the cool haze of the painted machinery behind the press.
                col = lerp(float3(0.053,0.108,0.145), col, 0.48);
                col = floor(col * 48 + 0.5) / 48;
                #ifndef UNITY_COLORSPACE_GAMMA
                col = GammaToLinearSpace(col);
                #endif
                return fixed4(col,1);
            }
            ENDCG
        }
    }
}
