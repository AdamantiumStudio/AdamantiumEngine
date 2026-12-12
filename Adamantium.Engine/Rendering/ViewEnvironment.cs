using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>The environment a view's PBR surfaces are lit by, as the engine's shaders read it
/// (<c>Includes/PBRLighting.fxh</c>): the sky's light and reflections, and the environment captures the view lies among.
/// Good while the view it was made for is drawn.</summary>
public sealed class ViewEnvironment
{
    private readonly ITexture[] captureIrradiance;
    private readonly ITexture[] captureReflection;

    internal ViewEnvironment(int captures)
    {
        captureIrradiance = new ITexture[captures];
        captureReflection = new ITexture[captures];
    }

    /// <summary>How strong the sky's light is: the skybox's strength, or the ambient light where there is no skybox.</summary>
    public Vector3F Intensity { get; internal set; }

    /// <summary>From the view's space into the sky's.</summary>
    public Matrix4x4F SkyFromView { get; internal set; }

    /// <summary>The light round a normal from the sky.</summary>
    public ITexture Irradiance { get; internal set; }

    /// <summary>The sky's reflections, rougher down its mips.</summary>
    public ITexture Reflection { get; internal set; }

    /// <summary>From the view's space into the captures' cubes' directions.</summary>
    public Matrix4x4F CubeFromView { get; internal set; }

    /// <summary>The address of the captures the view lies among, the smaller boxes first; 0 for none.</summary>
    public ulong Captures { get; internal set; }

    /// <summary>How many captures the view lies among.</summary>
    public uint CaptureCount { get; internal set; }

    /// <summary>Each capture's light round a normal, by its place in <see cref="Captures"/>; past
    /// <see cref="CaptureCount"/>, the sky's, never read.</summary>
    public IReadOnlyList<ITexture> CaptureIrradiance => captureIrradiance;

    /// <summary>Each capture's reflections, by its place in <see cref="Captures"/>; past <see cref="CaptureCount"/>, the
    /// sky's, never read.</summary>
    public IReadOnlyList<ITexture> CaptureReflection => captureReflection;

    internal void SetCapture(int index, ITexture irradiance, ITexture reflection)
    {
        captureIrradiance[index] = irradiance;
        captureReflection[index] = reflection;
    }
}
