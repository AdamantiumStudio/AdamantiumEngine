// What is stored for a pixel, in few bits: light, a way and a depth.

// The depth of a pixel that sees nothing.
static const float NoSurface = 1e30f;
// No light packs to it.
static const uint NoImage = 0xFFFFFFFFu;

// Light in 32 bits: 9 for each color and 5 for the exponent they share, as in the format E5B9G9R9.
uint Packed(float3 light)
{
    // Below the brightest, whose bits are NoImage's.
    light = clamp(light, 0.0f, 65000.0f);
    float exponent = max(floor(log2(max(MostOf(light), 1e-10f))), -16.0f) + 16.0f;
    float step = exp2(exponent - 24.0f);
    if (MostOf(light) / step >= 511.5f)
    {
        exponent += 1.0f;
        step *= 2.0f;
    }

    uint3 parts = (uint3)(light / step + 0.5f);
    return parts.x | parts.y << 9 | parts.z << 18 | (uint)exponent << 27;
}

float3 Unpacked(uint packed)
{
    return float3(packed & 0x1FF, packed >> 9 & 0x1FF, packed >> 18 & 0x1FF) * exp2((float)(packed >> 27) - 24.0f);
}

// A way of unit length in 32 bits: its place on an octahedron unfolded to a square.
uint PackedWay(float3 way)
{
    way /= abs(way.x) + abs(way.y) + abs(way.z);
    float2 signs = float2(way.x >= 0.0f ? 1.0f : -1.0f, way.y >= 0.0f ? 1.0f : -1.0f);
    float2 place = way.z >= 0.0f ? way.xy : (1.0f - abs(way.yx)) * signs;
    uint2 parts = (uint2)round((place * 0.5f + 0.5f) * 65535.0f);
    return parts.x | parts.y << 16;
}

float3 UnpackedWay(uint packed)
{
    float2 place = float2(packed & 0xFFFF, packed >> 16) / 65535.0f * 2.0f - 1.0f;
    float3 way = float3(place, 1.0f - abs(place.x) - abs(place.y));
    float under = saturate(-way.z);
    way.x += way.x >= 0.0f ? -under : under;
    way.y += way.y >= 0.0f ? -under : under;
    return normalize(way);
}

// A number for a depth in view space that a flat surface changes evenly across the view. Not the depth on the target:
// in a flat view that is too coarse to tell two sides of an edge apart.
float EvenDepth(float depth)
{
    return ClusterW.x != 0.0f ? 1.0f / (depth * ClusterW.x + ClusterW.y) : depth;
}

float DepthFromEven(float even)
{
    return ClusterW.x != 0.0f ? (1.0f / even - ClusterW.y) / ClusterW.x : even;
}
