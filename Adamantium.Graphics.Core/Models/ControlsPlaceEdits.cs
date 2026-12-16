using Adamantium.Mathematics;

namespace Adamantium.Graphics.Core.Models;

/// <summary>Where a plate of a part stands, as moved in the editor: in the part's own space.</summary>
public sealed record ControlsPlaceEdits
{
    /// <summary>Where the plate stands from the part's point, along the part's own axes.</summary>
    public Vector3F Position { get; set; }

    /// <summary>How the plate is turned against the part.</summary>
    public QuaternionF Rotation { get; set; } = QuaternionF.Identity;
}
