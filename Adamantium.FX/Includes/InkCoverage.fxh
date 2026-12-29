// How text's edges blend over what is under them - for the glyph quads, and for whoever fills letters another way and
// wants them as heavy.

// As TextEdgeSettings gives them; sizes are a quarter of the font's size in screen pixels.
float LightInkGamma;
float SmallDarkInkGamma;
float LargeDarkInkGamma;
float LargeTextFrom;
float LargeTextAt;

// Coverage as the alpha that blends the ink over the paper as light adds up, the blend itself being one of encoded
// values: light ink on dark paper takes coverage raised by 1/LightInkGamma; dark ink on light paper, once its stems are
// a few pixels wide, what it leaves uncovered raised by 1/LargeDarkInkGamma - raised the other way, a large dark
// letter's partly covered pixels came out nearly as dark as its inside, a gray rim round bold text and its slanted
// edges stepping. Small dark text keeps its coverage raised, by 1/SmallDarkInkGamma, so a stem a pixel wide across two
// pixels stays dark rather than fading; the two blend as the size, `pxRange`, goes from LargeTextFrom to LargeTextAt.
// Ink between light and dark takes a share of each by its lightness.
float InkCoverage(float coverage, float3 ink, float pxRange)
{
    float light = saturate(dot(ink, float3(0.2126, 0.7152, 0.0722)));
    float onDark = pow(coverage, 1.0 / LightInkGamma);
    float grown = saturate((pxRange - LargeTextFrom) / max(LargeTextAt - LargeTextFrom, 0.001));
    float onLight = lerp(pow(coverage, 1.0 / SmallDarkInkGamma), 1.0 - pow(1.0 - coverage, 1.0 / LargeDarkInkGamma),
                         grown);
    return lerp(onLight, onDark, light);
}
