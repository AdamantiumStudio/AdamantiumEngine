// Colors between the screen's sRGB and linear light, and the AgX tone curve that brings linear light without a ceiling to
// the screen.

// 1 when the frame holds linear light without a ceiling, for the tone curve to bring to the screen; 0 when it holds what
// the screen shows.
uint LinearFrame;

float3 Linear(float3 srgb)
{
    return srgb <= 0.04045f ? srgb / 12.92f : pow((srgb + 0.055f) / 1.055f, 2.4f);
}

float3 Srgb(float3 linear)
{
    float3 c = saturate(linear);
    return c <= 0.0031308f ? c * 12.92f : 1.055f * pow(c, 1.0f / 2.4f) - 0.055f;
}

// Linear light as the frame takes it: as it is into a linear frame, in sRGB into one the screen shows.
float3 LightInFrame(float3 light)
{
    return LinearFrame != 0 ? light : Srgb(light);
}

// AgX (Troy Sobotka), as fitted for real time by Benjamin Wrensch: the light into a log space a little narrower than the
// sRGB gamut, a sigmoid over it, and back - bright colors go to white as film does, not to a flat hue.
float3 AgxContrast(float3 x)
{
    float3 x2 = x * x;
    float3 x4 = x2 * x2;
    return 15.5f * x4 * x2 - 40.14f * x4 * x + 31.96f * x4 - 6.868f * x2 * x + 0.4298f * x2 + 0.1191f * x - 0.00232f;
}

float3 Agx(float3 light)
{
    const float3x3 inset = float3x3(
        0.842479062253094f, 0.0423282422610123f, 0.0423756549057051f,
        0.0784335999999992f, 0.878468636469772f, 0.0784336f,
        0.0792237451477643f, 0.0791661274605434f, 0.879142973793104f);
    const float3x3 outset = float3x3(
        1.19687900512017f, -0.0528968517574562f, -0.0529716355144438f,
        -0.0980208811401368f, 1.15190312990417f, -0.0980434501171241f,
        -0.0990297440797205f, -0.0989611768448433f, 1.15107367264116f);
    const float lowest = -12.47393f;
    const float highest = 4.026069f;
    float3 c = mul(max(light, 0.0f), inset);
    c = clamp(log2(max(c, 1e-10f)), lowest, highest);
    c = AgxContrast((c - lowest) / (highest - lowest));
    return pow(max(mul(c, outset), 0.0f), 2.2f);
}
