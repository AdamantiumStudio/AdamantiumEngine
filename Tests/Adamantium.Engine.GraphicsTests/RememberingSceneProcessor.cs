extern alias engine;
using Adamantium.Graphics.Core;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Rendering;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A scene processor that draws nothing of its own into the scene, and remembers the lights and the environment
/// it was given there for its output's own view, not an environment capture's face.</summary>
internal sealed class RememberingSceneProcessor : ForwardPlusRenderingProcessor
{
    /// <summary>The lights its output's view was given, the last time it was drawn.</summary>
    public ViewLights Lights { get; private set; }

    /// <summary>How many environment captures its output's view lay among, the last time it was drawn.</summary>
    public uint CaptureCount { get; private set; }

    /// <summary>The address of those captures.</summary>
    public ulong Captures { get; private set; }

    /// <summary>The sky's light round a normal, and its reflections.</summary>
    public ITexture SkyIrradiance { get; private set; }

    public ITexture SkyReflection { get; private set; }

    /// <summary>The first capture place's light round a normal; the second's, and its reflections.</summary>
    public ITexture FirstCaptureIrradiance { get; private set; }

    public ITexture SecondCaptureIrradiance { get; private set; }

    public ITexture SecondCaptureReflection { get; private set; }

    protected override int DrawIntoScene()
    {
        if (ReferenceEquals(ActiveCamera, Window.Camera))
        {
            var environment = ViewEnvironment;
            Lights = ViewLights;
            CaptureCount = environment.CaptureCount;
            Captures = environment.Captures;
            SkyIrradiance = environment.Irradiance;
            SkyReflection = environment.Reflection;
            FirstCaptureIrradiance = environment.CaptureIrradiance[0];
            SecondCaptureIrradiance = environment.CaptureIrradiance[1];
            SecondCaptureReflection = environment.CaptureReflection[1];
        }

        return 0;
    }
}
