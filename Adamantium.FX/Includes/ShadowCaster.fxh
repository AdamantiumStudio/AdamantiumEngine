// What casts a shadow, drawn from its light into a ShadowCascade: how near the light it is, set back so that a surface
// does not shade itself.

// How far a surface is set back: x whatever way it faces, y at the most, where it lies along the light.
float2 ShadowSetBack;

// How many texels round a place its shadow is read, and one for where in its own the place lies.
static const float ShadowTexels = 2.5f;

// What a pixel of a caster leaves; for a fragment shader alone.
float4 ShadowOf(float depth)
{
    float slope = (abs(ddx(depth)) + abs(ddy(depth))) * ShadowTexels;
    return float4(depth - min(ShadowSetBack.x + slope, ShadowSetBack.y), 0.0f, 0.0f, 1.0f);
}
