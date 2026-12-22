namespace Adamantium.Graphics.Core;

/// <summary>How the engine draws, whatever the back end. The application gives it; each back end has settings of its
/// own, given where the back end is chosen.</summary>
public sealed class GraphicsSettings
{
    /// <summary>How shaders reach their resources: <see cref="DescriptorModel.Auto"/> takes the heap where the device has
    /// one.</summary>
    public DescriptorModel DescriptorModel { get; set; } = DescriptorModel.Auto;

    /// <summary>How many textures a shader's texture array of no length starts with on descriptor sets. It doubles when
    /// full, up to what the device allows.</summary>
    public uint TextureArrayCapacity { get; set; } = 1024;

    /// <summary>How many frames the CPU may record ahead of the GPU before it waits for the oldest.</summary>
    public uint FramesInFlight { get; set; } = 3;

    /// <summary>How text's edges blend; it may change while the application runs.</summary>
    public TextEdgeSettings TextEdges { get; } = new();

    /// <summary>The settings the engine runs with unless the application changes them.</summary>
    public static GraphicsSettings CreateDefault() => new();
}
