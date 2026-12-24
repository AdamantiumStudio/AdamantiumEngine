// The pixels of the lit passes that hide what is behind them, opaque and masked, by the simple lighting model and by
// the PBR one. Included after SHADED_PIXEL: a LIT_PIXEL, lit, and PathOfLight, what the lights come to it along.

[shader("fragment")]
float4 LitColored_PS(SHADED_PIXEL shaded) : SV_TARGET
{
    LIT_PIXEL input = shaded.lit;
    float3 lit = Shade(Linear(input.albedo.rgb), input.viewPosition, input.viewNormal, input.position.xy,
        shaded.PathOfLight());
    return float4(lit + EmissionOf(input), 1.0f);
}

[shader("fragment")]
float4 LitTextured_PS(SHADED_PIXEL shaded) : SV_TARGET
{
    LIT_PIXEL input = shaded.lit;
    float4 surface = SurfaceOf(input);
    float3 lit = Shade(surface.rgb, input.viewPosition, input.viewNormal, input.position.xy,
        shaded.PathOfLight());
    return float4(lit + EmissionOf(input), 1.0f);
}

[shader("fragment")]
float4 LitMaskedTextured_PS(SHADED_PIXEL shaded) : SV_TARGET
{
    LIT_PIXEL input = shaded.lit;
    // Lit before the cut: the lighting takes derivatives, which a pixel left out of its quad would make undefined.
    float4 surface = SurfaceOf(input);
    float3 lit = Shade(surface.rgb, input.viewPosition, input.viewNormal, input.position.xy,
        shaded.PathOfLight());
    CutOut(input, surface.a);
    return float4(lit + EmissionOf(input), 1.0f);
}

[shader("fragment")]
float4 PBROpaque_PS(SHADED_PIXEL shaded) : SV_TARGET
{
    LIT_PIXEL input = shaded.lit;
    return float4(ToTargetColorSpace(LitPBR(input, BaseColorOf(input), shaded.PathOfLight()).rgb), 1.0f);
}

[shader("fragment")]
float4 PBRMasked_PS(SHADED_PIXEL shaded) : SV_TARGET
{
    LIT_PIXEL input = shaded.lit;
    // Lit before the cut: the lighting takes derivatives, which a pixel left out of its quad would make undefined.
    float4 base = BaseColorOf(input);
    float3 lit = LitPBR(input, base, shaded.PathOfLight()).rgb;
    clip(base.a - input.alphaCutoff);
    return float4(ToTargetColorSpace(lit), 1.0f);
}
