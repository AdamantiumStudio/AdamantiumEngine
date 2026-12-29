using System.Runtime.Versioning;
using Adamantium.EffectsCompiler;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>A resource a shader reads, as the effects compiler tells of it, in WebGPU's words.</summary>
[SupportedOSPlatform("browser")]
internal readonly record struct WebGpuBinding(EffectData.WgslResource Resource)
{
    public uint Group => Resource.Group;

    public uint Binding => Resource.Binding;

    public string Name => Resource.Name;

    public bool IsDeviceMemory => Name == EffectData.WgslResource.DeviceMemory;

    public bool IsUniform => Resource.Type == EffectParameterType.UniformBuffer;

    public bool IsSampler => Resource.Type == EffectParameterType.Sampler;

    public bool IsMultisampled => Resource.IsMultisampled;

    public GpuTextureViewDimension Dimension => Resource.Type switch
    {
        EffectParameterType.SampledImage1D => GpuTextureViewDimension.Dimension1D,
        EffectParameterType.SampledImage3D => GpuTextureViewDimension.Dimension3D,
        EffectParameterType.SampledImageCube => Resource.IsArrayed
            ? GpuTextureViewDimension.CubeArray
            : GpuTextureViewDimension.Cube,
        _ => Resource.IsArrayed ? GpuTextureViewDimension.Dimension2DArray : GpuTextureViewDimension.Dimension2D
    };

    public GpuTextureSampleType SampleType => Resource.Texel switch
    {
        _ when Resource.IsDepth => GpuTextureSampleType.Depth,
        EffectParameterType.UInt => GpuTextureSampleType.Uint,
        EffectParameterType.Int => GpuTextureSampleType.Sint,
        _ => Resource.IsMultisampled ? GpuTextureSampleType.UnfilterableFloat : GpuTextureSampleType.Float
    };

    /// <summary>The entry of a bind group's layout for it, seen by <paramref name="stages"/>.</summary>
    public GpuBindGroupLayoutEntry ToLayoutEntry(GpuShaderStage stages)
    {
        var entry = new GpuBindGroupLayoutEntry { Binding = Binding, Visibility = stages };
        switch (Resource.Type)
        {
            case EffectParameterType.UniformBuffer:
                entry.Buffer = new GpuBufferBindingLayout { HasDynamicOffset = true };
                break;
            case EffectParameterType.StorageBuffer:
                entry.Buffer = new GpuBufferBindingLayout
                {
                    Type = Resource.Access == EffectResourceAccess.ReadOnly
                        ? GpuBufferBindingType.ReadOnlyStorage
                        : GpuBufferBindingType.Storage
                };
                break;
            case EffectParameterType.Sampler:
                entry.Sampler = new GpuSamplerBindingLayout();
                break;
            default:
                entry.Texture = new GpuTextureBindingLayout
                {
                    SampleType = SampleType, ViewDimension = Dimension, Multisampled = IsMultisampled
                };
                break;
        }

        return entry;
    }
}
