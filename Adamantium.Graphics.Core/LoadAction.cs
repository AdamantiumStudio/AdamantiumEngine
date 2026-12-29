namespace Adamantium.Graphics.Core;

/// <summary>How a target begins a rendering: with what it held, cleared, or with what it held let go.</summary>
public enum LoadAction
{
    Load = 0,
    Clear = 1,
    DontCare = 2,
}
