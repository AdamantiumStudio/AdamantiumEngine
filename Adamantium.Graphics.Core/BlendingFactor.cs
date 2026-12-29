namespace Adamantium.Graphics.Core;

/// <summary>What a blend multiplies the source or the destination by; values match VkBlendFactor.</summary>
public enum BlendingFactor
{
    Zero = 0,
    One = 1,
    SourceColor = 2,
    OneMinusSourceColor = 3,
    DestinationColor = 4,
    OneMinusDestinationColor = 5,
    SourceAlpha = 6,
    OneMinusSourceAlpha = 7,
    DestinationAlpha = 8,
    OneMinusDestinationAlpha = 9,
    ConstantColor = 10,
    OneMinusConstantColor = 11,
    ConstantAlpha = 12,
    OneMinusConstantAlpha = 13,
    SourceAlphaSaturate = 14,
    SecondSourceColor = 15,
    OneMinusSecondSourceColor = 16,
    SecondSourceAlpha = 17,
    OneMinusSecondSourceAlpha = 18
}
