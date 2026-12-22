#ifndef SCREEN_VISUAL_DEPTH_BLUR_INCLUDED
#define SCREEN_VISUAL_DEPTH_BLUR_INCLUDED

// These renderers use standalone sprites. Clamp to the sprite's own UV rectangle
// and accumulate premultiplied colors so transparent artwork cannot leave a fringe.
float4 VisualPremultiply(float4 color)
{
    color.rgb *= color.a;
    return color;
}

float4 VisualGaussian(float2 uv, float2 texel, float4 bounds, int radius)
{
    float4 sum = 0;
    // Both callers pass a constant radius. Keep texture derivatives outside dynamic loops.
    [unroll] for (int y = -radius; y <= radius; y++)
    {
        float weightY = radius == 1 ? 2 - abs(y) : (y == 0 ? 6 : (abs(y) == 1 ? 4 : 1));
        [unroll] for (int x = -radius; x <= radius; x++)
        {
            float weightX = radius == 1 ? 2 - abs(x) : (x == 0 ? 6 : (abs(x) == 1 ? 4 : 1));
            float2 sampleUV = clamp(uv + float2(x, y) * texel, bounds.xy, bounds.zw);
            sum += VisualPremultiply(SampleSpriteTexture(sampleUV)) * (weightX * weightY);
        }
    }
    return sum * (radius == 1 ? 1.0 / 16.0 : 1.0 / 256.0);
}

#endif
