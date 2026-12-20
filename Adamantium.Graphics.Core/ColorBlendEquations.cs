namespace Adamantium.Graphics.Core;

/// <summary>The blends drawing uses; straight-alpha blends take (One, OneMinusSourceAlpha) for alpha so a clear source leaves an opaque target opaque, and color already times its alpha (the font shaders') takes Premultiplied: a straight blend darkens glyph rims.</summary>
public static class ColorBlendEquations
{
    public static BlendEquation Opaque { get; } =
        New(BlendingFactor.One, BlendingFactor.Zero, BlendingOperation.Add, BlendingOperation.Add);

    public static BlendEquation Fonts { get; } = New(BlendingFactor.SourceAlpha, BlendingFactor.OneMinusSourceAlpha,
        BlendingOperation.Add, BlendingOperation.Subtract);

    public static BlendEquation Fonts2 { get; } = New(BlendingFactor.SourceAlpha, BlendingFactor.OneMinusSourceAlpha,
        BlendingOperation.Add, BlendingOperation.Add, BlendingFactor.One, BlendingFactor.OneMinusSourceAlpha);

    public static BlendEquation AlphaBlend { get; } = New(BlendingFactor.SourceAlpha,
        BlendingFactor.OneMinusSourceAlpha, BlendingOperation.Add, BlendingOperation.Add, BlendingFactor.One,
        BlendingFactor.OneMinusSourceAlpha);

    public static BlendEquation LightMap { get; } =
        New(BlendingFactor.One, BlendingFactor.One, BlendingOperation.Add, BlendingOperation.Add);

    public static BlendEquation Additive { get; } =
        New(BlendingFactor.SourceAlpha, BlendingFactor.One, BlendingOperation.Add, BlendingOperation.Add);

    public static BlendEquation NonPremultiplied { get; } = New(BlendingFactor.SourceAlpha,
        BlendingFactor.OneMinusSourceAlpha, BlendingOperation.Add, BlendingOperation.Add);

    public static BlendEquation Premultiplied { get; } = New(BlendingFactor.One, BlendingFactor.OneMinusSourceAlpha,
        BlendingOperation.Add, BlendingOperation.Add, BlendingFactor.One, BlendingFactor.OneMinusSourceAlpha);

    public static BlendEquation TimesSourceAlpha { get; } = New(BlendingFactor.Zero, BlendingFactor.SourceAlpha,
        BlendingOperation.Add, BlendingOperation.Add, BlendingFactor.Zero, BlendingFactor.SourceAlpha);

    public static BlendEquation Sum { get; } = New(BlendingFactor.One, BlendingFactor.One, BlendingOperation.Add,
        BlendingOperation.Add, BlendingFactor.One, BlendingFactor.One);

    public static BlendEquation Default => Opaque;

    private static BlendEquation New(BlendingFactor sourceColor, BlendingFactor destinationColor,
        BlendingOperation colorOperation, BlendingOperation alphaOperation,
        BlendingFactor sourceAlpha = BlendingFactor.One, BlendingFactor destinationAlpha = BlendingFactor.Zero) =>
        new(sourceColor, destinationColor, colorOperation, sourceAlpha, destinationAlpha, alphaOperation);
}
