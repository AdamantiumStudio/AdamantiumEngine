namespace Adamantium.IOS.UIKit;

/// <summary>What is printed, which decides the quality.</summary>
public enum UIPrintInfoOutputType : long
{
    /// <summary>Text, drawings and pictures together.</summary>
    General,

    /// <summary>Pictures, at the best quality.</summary>
    Photo,

    /// <summary>As <see cref="General"/>, in shades of gray.</summary>
    Grayscale,

    /// <summary>As <see cref="Photo"/>, in shades of gray.</summary>
    PhotoGrayscale,
}
