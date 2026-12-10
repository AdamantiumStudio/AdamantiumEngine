// How much of the sunlight gets through the planets' air round a point lit: read from each air's table, so every pixel
// of the ground has the sun of where it is - red along the line of sunset, white at noon, whatever the camera.

// A ball of air, in view space (SunlightAir in C#).
struct SunlightAir
{
    float3 centre;
    // How many metres one of the lengths below spans.
    float unitLength;
    float bottom;
    float top;
    // The table: four halves a texel, row after row - the light's share, and how far through the haze it goes.
    uint2* transmittance;
    // How much more light the haze takes over a length than the table says.
    float3 haze;
    float padding;
    // The shade: how much of the light gets through what hangs in the air - clouds - a texel a straight way towards the
    // light, row after row; this many texels a side, none when nought.
    float* shade;
    uint shadeSide;
    // How high over the ground what hangs in the air begins, shading all it shades under it, and ends.
    float shadeBottom;
    // Where across and down the shade a position lies, 0 to 1 on it: the position along xyz, and w.
    float4 shadeAcross;
    float4 shadeDown;
    float shadeTop;
    float3 morePadding;
};

SunlightAir* SunlightAirs;
uint SunlightAirCount;

static const uint2 AirTableSize = uint2(256, 64);
// How far over and under the horizon the sun's disc still shows in part, as the sine of its angular radius.
static const float SunSine = 0.0047f;

float4 AirTexel(uint2* table, uint2 at)
{
    uint2 value = table[at.y * AirTableSize.x + at.x];
    return float4(f16tof32(value.x & 0xFFFF), f16tof32(value.x >> 16), f16tof32(value.y & 0xFFFF),
        f16tof32(value.y >> 16));
}

// How much light gets through an air from its top to a point height over its ground, from cosine mu to the up there.
float3 AirTransmittance(SunlightAir air, float height, float mu)
{
    float thick = air.top - air.bottom;
    float r = air.bottom + height;
    float horizon = sqrt(thick * (air.top + air.bottom));
    float rho = sqrt(max(height * (2.0f * air.bottom + height), 0.0f));
    float distance = max(0.0f, -r * mu + sqrt(max(r * r * mu * mu + (thick - height) * (air.top + r), 0.0f)));
    float least = thick - height;
    float most = rho + horizon;
    float2 spot = float2(saturate((distance - least) / max(most - least, 1e-6f)), saturate(rho / horizon));
    float2 at = spot * float2(AirTableSize - 1);
    uint2 first = min(uint2(at), AirTableSize - 2);
    float2 share = saturate(at - float2(first));
    float4 low = lerp(AirTexel(air.transmittance, first), AirTexel(air.transmittance, first + uint2(1, 0)), share.x);
    float4 high = lerp(AirTexel(air.transmittance, first + uint2(0, 1)), AirTexel(air.transmittance, first + uint2(1, 1)),
        share.x);
    float4 through = lerp(low, high, share.y);
    return min(through.rgb * exp(min(-air.haze * through.a, 8.0f)), 1.0f);
}

// How close to the shade's edge it fades out, as a share of its side.
static const float ShadeEdge = 0.06f;

// How much of the light what hangs in an air lets through to a position in view space, height over the ground there.
float LightUnderShade(SunlightAir air, float3 position, float height)
{
    if (air.shadeSide == 0 || height >= air.shadeTop)
    {
        return 1.0f;
    }

    float2 spot = float2(dot(air.shadeAcross.xyz, position) + air.shadeAcross.w,
        dot(air.shadeDown.xyz, position) + air.shadeDown.w);
    float2 inside = min(spot, 1.0f - spot);
    float held = saturate(min(inside.x, inside.y) / ShadeEdge);
    if (held <= 0.0f)
    {
        return 1.0f;
    }

    float2 at = clamp(spot * air.shadeSide - 0.5f, 0.0f, air.shadeSide - 1.001f);
    uint2 first = uint2(at);
    float2 part = at - float2(first);
    uint index = first.y * air.shadeSide + first.x;
    float low = lerp(air.shade[index], air.shade[index + 1], part.x);
    float high = lerp(air.shade[index + air.shadeSide], air.shade[index + air.shadeSide + 1], part.x);
    float rise = saturate((height - air.shadeBottom) / max(air.shadeTop - air.shadeBottom, 1e-6f));
    return lerp(1.0f, lerp(low, high, part.y), held * (1.0f - rise));
}

// The share of the light coming from toLight that gets through one air to a position in view space.
float3 SunlightThroughAir(SunlightAir air, float3 position, float3 toLight)
{
    float3 at = (position - air.centre) / air.unitLength;
    float r = length(at);
    if (r > air.top)
    {
        // Over the air: where the way to the sun enters it, if it does.
        float b = dot(at, toLight);
        float discriminant = b * b - (r - air.top) * (r + air.top);
        if (b >= 0.0f || discriminant <= 0.0f)
        {
            return 1.0f;
        }

        at += toLight * (-b - sqrt(discriminant));
        r = air.top;
        // Through the air there and out again: as from its lowest point both ways.
        float lowest = sqrt(max(dot(at, at) - dot(at, toLight) * dot(at, toLight), 0.0f));
        float over = lowest - air.bottom;
        if (over <= 0.0f)
        {
            return 0.0f;
        }

        float3 half = AirTransmittance(air, over, 0.0f);
        return half * half;
    }

    float height = max(r - air.bottom, 0.0f);
    float mu = dot(at, toLight) / max(r, 1e-6f);
    // The horizon there, a little under level from a height; the sun sets behind it.
    float down = air.bottom / (air.bottom + height);
    float horizonMu = -sqrt(max(1.0f - down * down, 0.0f));
    float risen = smoothstep(horizonMu - SunSine, horizonMu + SunSine, mu);
    return risen <= 0.0f
        ? 0.0f
        : AirTransmittance(air, height, max(mu, horizonMu)) * risen * LightUnderShade(air, position, height);
}

// The share of the sunlight coming from toLight that gets to a position in view space.
float3 SunlightThrough(float3 position, float3 toLight)
{
    float3 share = 1.0f;
    for (uint i = 0; i < SunlightAirCount; i++)
    {
        share *= SunlightThroughAir(SunlightAirs[i], position, toLight);
    }

    return share;
}
