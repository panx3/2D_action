#ifndef STAGE2_SUNSET_INCLUDED
#define STAGE2_SUNSET_INCLUDED

float SunsetLuminance(float3 color)
{
    return dot(color, float3(0.2126, 0.7152, 0.0722));
}

float3 SunsetColor(float3 srgb)
{
    #ifdef UNITY_COLORSPACE_GAMMA
    return srgb;
    #else
    return GammaToLinearSpace(srgb);
    #endif
}

float Stage2Sunlight(float2 world)
{
    // Light reaches the city through three openings along the same diagonal.
    float projectedX = world.x - (world.y - 5) * 0.36;
    float3 distanceToOpening = abs(projectedX - float3(-4, 48, 118));
    float3 openings = 1 - smoothstep(float3(3, 3.5, 4), float3(14, 16, 17), distanceToOpening);
    return max(openings.x, max(openings.y, openings.z));
}

float3 Stage2SunlitSurface(float3 color, float sunlight, float contrast)
{
    float peak = max(color.r, max(color.g, color.b));
    // Preserve the baked high points on lamps, furnaces and footholds.
    float amount = contrast * (1 - smoothstep(0.49, 0.96, peak));
    float3 shifted = color * lerp(float3(1.06, 0.95, 0.79), float3(1.19, 1.03, 0.69), sunlight);
    shifted *= max(0.001, SunsetLuminance(color)) / max(0.001, SunsetLuminance(shifted));
    float exposure = 1 + amount * lerp(-0.18, 0.15, sunlight);
    #ifndef UNITY_COLORSPACE_GAMMA
    // Work in approximate display brightness so the shadow limit also holds in Linear projects.
    exposure *= exposure;
    #endif
    return lerp(color, shifted, amount) * exposure;
}

float3 Stage2DirectSunSurface(float3 color, float transmission, float strength)
{
    // Use the sprite's painted metal edges as the highlight mask.
    float3 displayColor = saturate(color);
    #ifndef UNITY_COLORSPACE_GAMMA
    displayColor = LinearToGammaSpace(displayColor);
    #endif
    float paintedHighlight = smoothstep(0.29, 0.72, SunsetLuminance(displayColor));
    float copper = smoothstep(-0.06, 0.28, displayColor.r - displayColor.b);
    float3 warmResponse = float3(1.19, 1.06, 0.91);
    float3 shadowResponse = float3(0.84, 0.92, 1.08);
    #ifndef UNITY_COLORSPACE_GAMMA
    warmResponse *= warmResponse;
    shadowResponse *= shadowResponse;
    #endif
    float3 lit = color * warmResponse;
    float highlight = paintedHighlight * lerp(0.15, 0.47, copper);
    lit += saturate(1 - lit) * SunsetColor(float3(1, 0.77, 0.47)) * highlight;
    return lerp(color, lerp(color * shadowResponse, lit, transmission), strength);
}

float3 Stage2LuminousSun(float3 color, float2 ray, float amount, float cloud)
{
    float distanceSquared = dot(ray, ray);
    float warmVeil = exp2(-distanceSquared * 0.105);
    float nearDisk = exp2(-distanceSquared * 0.54);
    float horizon = exp2(-ray.y * ray.y * 0.38) * exp2(-ray.x * ray.x * 0.025);
    float3 tintedAir = SunsetColor(float3(1, 0.52, 0.25)) * (0.37 * warmVeil + 0.12 * horizon);
    float3 brightAir = SunsetColor(float3(1, 0.84, 0.55)) * (0.51 * nearDisk);
    color += saturate(1 - color) * (tintedAir + brightAir) * amount;

    float2 diskPixel = floor(ray * 36 + 0.5) / 36;
    float diskDistance = length(diskPixel);
    float disk = 1 - smoothstep(0.97, 1.025, diskDistance);
    float3 diskColor = lerp(SunsetColor(float3(1, 0.80, 0.48)),
        SunsetColor(float3(1, 0.988, 0.923)), 1 - smoothstep(0.20, 0.96, diskDistance));
    return lerp(color, diskColor, disk * amount * (1 - 0.21 * cloud));
}

#endif
