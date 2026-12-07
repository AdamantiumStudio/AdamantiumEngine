namespace Adamantium.Imaging;

/// <summary>The values a picture's Y'CbCr take: of 8 bits, all 0-255, or those television keeps - Y' 16-235, Cb and Cr
/// 16-240.</summary>
public enum YCbCrRange
{
    /// <summary>Television's: Y' 16-235, Cb and Cr 16-240 of 8 bits - what most video is in.</summary>
    Limited,

    /// <summary>All the values: 0-255 of 8 bits, as JPEG and some cameras write them.</summary>
    Full
}
