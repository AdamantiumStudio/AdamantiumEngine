namespace Adamantium.IOS.UIKit;

/// <summary>What a drag does where it is dropped.</summary>
public enum UIDropOperation
{
    /// <summary>Nothing: it goes back to where it is from.</summary>
    Cancel = 0,

    /// <summary>Nothing, and the user is shown that it would.</summary>
    Forbidden = 1,

    /// <summary>What it carries is copied.</summary>
    Copy = 2,

    /// <summary>What it carries is moved; within one application only.</summary>
    Move = 3
}
