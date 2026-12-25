using System;

namespace Adamantium.IOS.UIKit;

/// <summary>What scrolls.</summary>
[Flags]
public enum UIScrollTypeMask
{
    None = 0,

    /// <summary>A wheel, notch by notch.</summary>
    Discrete = 1,

    /// <summary>Fingers on a trackpad.</summary>
    Continuous = 2
}
