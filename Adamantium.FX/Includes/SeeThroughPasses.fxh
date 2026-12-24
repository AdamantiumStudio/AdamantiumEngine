// The pixels of the see-through layers, by the simple lighting model and by the PBR one. Included after
// SEE_THROUGH_PIXEL: a LIT_PIXEL, lit, and PathOfLight, what the lights come to it along.

[shader("fragment")]
WEIGHTED_PIXEL LitWeightedColored_PS(SEE_THROUGH_PIXEL shaded)
{
    LIT_PIXEL input = shaded.lit;
    float3 lit = Shade(Linear(input.albedo.rgb), input.viewPosition, input.viewNormal, input.position.xy,
        shaded.PathOfLight());
    return Weighted(lit + EmissionOf(input), input.albedo.a, input.viewPosition.z);
}

[shader("fragment")]
WEIGHTED_PIXEL LitWeightedTextured_PS(SEE_THROUGH_PIXEL shaded)
{
    LIT_PIXEL input = shaded.lit;
    float4 surface = SurfaceOf(input);
    float3 lit = Shade(surface.rgb, input.viewPosition, input.viewNormal, input.position.xy,
        shaded.PathOfLight());
    return Weighted(lit + EmissionOf(input), surface.a * input.albedo.a, input.viewPosition.z);
}

[shader("fragment")]
WEIGHTED_PIXEL PBRWeighted_PS(SEE_THROUGH_PIXEL shaded)
{
    LIT_PIXEL input = shaded.lit;
    float4 lit = LitPBR(input, BaseColorOf(input), shaded.PathOfLight());
    return Weighted(ToTargetColorSpace(lit.rgb), lit.a, input.viewPosition.z);
}
