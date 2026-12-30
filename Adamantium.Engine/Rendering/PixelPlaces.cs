using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>Places spread evenly over a pixel, however many of them are taken (Halton).</summary>
internal static class PixelPlaces
{
    /// <summary>The place of that number, from 0 on, from the pixel's middle.</summary>
    public static Vector2F Of(uint number) =>
        new(MirrorDigits(number + 1, 2) - 0.5f, MirrorDigits(number + 1, 3) - 0.5f);

    // The digits of a number after the point, in reverse.
    private static float MirrorDigits(uint number, uint digits)
    {
        var share = 1f;
        var mirrored = 0f;
        for (; number > 0; number /= digits)
        {
            share /= digits;
            mirrored += share * (number % digits);
        }

        return mirrored;
    }
}
