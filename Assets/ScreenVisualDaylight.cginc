#ifndef SCREEN_VISUAL_DAYLIGHT_INCLUDED
#define SCREEN_VISUAL_DAYLIGHT_INCLUDED

float4 _SV_DaylightPatches[4]; // tree center X, base Y, half-width, height
float4 _SV_DaylightGrade; // direction X/Y, surface strength, patch count
float4 _SV_DaylightColor;
float _SV_Time;
float2 _SV_DaylightOpening; // horizontal opening and vertical canopy inset

float DaylightBand(float x, float center, float width)
{
    return 1 - smoothstep(0, width, abs(x - center));
}

float DaylightShaft(float2 uv, float drift)
{
    float along = 1 - uv.y;
    float fan = (uv.x - 0.5) / lerp(0.31, 1.0, saturate(along));
    float shaft = DaylightBand(fan + drift, -0.25, 0.17) * 0.63
                + DaylightBand(fan, -0.035, 0.20) * 0.79
                + DaylightBand(fan - drift, 0.22, 0.13) * 0.49;
    float lengthFade = smoothstep(0, 0.13, along) * (1 - smoothstep(0.38, 1, along));
    return shaft * lengthFade * (1 - smoothstep(0.30, 0.5, abs(uv.x - 0.5)));
}

float3 ApplySurfaceDaylight(float3 color, float2 world, float influence)
{
    if (_SV_DaylightGrade.z <= 0) return color;
    // Keep lighting attached to the world's pixel grid through the camera zoom.
    world = floor(world * 32 + 0.5) / 32;
    float2 down = _SV_DaylightGrade.xy;
    float2 across = float2(-down.y, down.x);
    float lit = 0, shade = 0;
    [loop] for (int i = 0; i < (int)_SV_DaylightGrade.w; i++)
    {
        float4 tree = _SV_DaylightPatches[i];
        if (abs(world.x - tree.x) > 24 || abs(world.y - tree.y) > 24) continue;
        float length = clamp(tree.w * 2.2, 9, 24);
        float2 source = float2(tree.x + tree.z * _SV_DaylightOpening.x,
            tree.y + tree.w + 1 - tree.w * _SV_DaylightOpening.y);
        float2 delta = world - source;
        float2 uv = float2(0.5 + dot(delta, across) / (length * 0.72), 1 - dot(delta, down) / length);
        float dapple = 0.74 + 0.26 * sin(world.x * 2.1 + sin(world.y * 2.7) * 1.25);
        lit = max(lit, DaylightShaft(uv, 0.014 * sin(_SV_Time * 0.47 + uv.y * 5)) * dapple);

        float x = (world.x - tree.x - tree.z * 0.29) / max(0.1, tree.z);
        float y = (world.y - tree.y) / max(0.1, tree.w);
        float contact = DaylightBand(x, 0.10, 0.85) * DaylightBand(y, -0.02, 0.24);
        float canopy = DaylightBand(x, 0.13, 1.17) * smoothstep(-0.14, 0.08, y) * (1 - smoothstep(0.3, 0.8, y));
        shade = max(shade, max(contact, canopy * 0.63) * (1 - 0.58 * saturate(lit)));
    }
    float amount = _SV_DaylightGrade.z * influence;
    color *= lerp(1, float3(0.57, 0.68, 0.82), saturate(shade * amount));
    // Light paints the existing surfaces and preserves the highlights' headroom.
    return color + (1 - saturate(color)) * _SV_DaylightColor.rgb * saturate(lit * amount) * 0.52;
}

#endif
