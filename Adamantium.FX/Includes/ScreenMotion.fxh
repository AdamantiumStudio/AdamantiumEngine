// How far a point that moved by itself went on the screen, as SmoothingEffect reads it.

// From where it is to where it was, in clip space with no shift: as shares of the view, and the depth it was at. Never
// nought: that is what nothing drawn leaves.
float4 MotionBetween(float4 now, float4 before)
{
    if (before.w <= 0.0f)
    {
        return float4(2.0f, 2.0f, 2.0f, 0.0f);
    }

    float2 motion = (before.xy / before.w - now.xy / now.w) * 0.5f;
    return float4(all(abs(motion) < 1e-6f) ? float2(1e-6f, 0.0f) : motion, before.z / before.w, 0.0f);
}
