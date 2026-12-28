namespace Adamantium.IOS.UIKit;

/// <summary>Where an animation ended.</summary>
public enum UIViewAnimatingPosition
{
    /// <summary>At its end, as it was meant to.</summary>
    End = 0,

    /// <summary>Back where it had started.</summary>
    Start = 1,

    /// <summary>On the way.</summary>
    Current = 2
}
