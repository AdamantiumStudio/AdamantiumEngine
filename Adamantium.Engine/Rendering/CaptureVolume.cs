using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>An <see cref="Adamantium.ECS.Components.EnvironmentCapture"/> as the PBR shader reads it, for one view: its
/// box against the view, the way from the box to the directions its cubes are read along, and its blend band. Its cubes
/// are the ones bound at its place in the view's list.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CaptureVolume
{
    /// <summary>From view space to the box's, -1 to 1 across it.</summary>
    public Matrix4x4F BoxFromView;

    /// <summary>From a direction in the box's space to the one its cubes are read along.</summary>
    public Matrix4x4F CubeFromBox;

    /// <summary>xyz: half the box, in meters; w: how far in from its faces it gives way, in meters.</summary>
    public Vector4F HalfSizeBlend;

    /// <summary>The levels of its reflection cube.</summary>
    public uint ReflectionLevels;
    public uint Reserved0;
    public uint Reserved1;
    public uint Reserved2;
}
