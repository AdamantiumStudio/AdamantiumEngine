using System.Collections.Generic;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Adamantium.EffectsCompiler;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>A resource a WGSL shader declares: where it is bound, its name, and what it is.</summary>
[SupportedOSPlatform("browser")]
internal readonly partial record struct WgslBinding(uint Group, uint Binding, string Name, string Space, string Type,
    GpuTextureViewDimension Dimension, GpuTextureSampleType SampleType)
{
    private const string DeviceMemory = "DeviceMemory";
    private const string Number = @"_\d+$";

    public bool IsDeviceMemory => Name == DeviceMemory;

    public bool IsUniform => Space == "uniform";

    public bool IsSampler => Type.StartsWith("sampler");

    public bool IsComparison => Type == "sampler_comparison";

    public bool IsMultisampled => Type.Contains("multisampled");

    /// <summary>The bindings <paramref name="wgsl"/> declares, in the order it does.</summary>
    public static IEnumerable<WgslBinding> Read(string wgsl)
    {
        foreach (Match match in Declaration().Matches(wgsl))
        {
            var type = match.Groups["type"].Value.Replace(" ", "");
            yield return new WgslBinding(uint.Parse(match.Groups["group"].Value),
                uint.Parse(match.Groups["binding"].Value), WithoutNumber(match.Groups["name"].Value),
                match.Groups["space"].Value.Replace(" ", ""), type, DimensionOf(type), SampleTypeOf(type));
        }
    }

    /// <summary>Whether it is <paramref name="resource"/>, by name: SPIR-V numbers bindings otherwise.</summary>
    public bool Is(EffectData.PassResource resource) => resource.Type switch
    {
        EffectParameterType.UniformBuffer => IsUniform &&
                                             (resource.Name == WithoutNumber(Type) || resource.Name == Name),

        // A texture with a sampler of its own is two in WGSL.
        EffectParameterType.TextureWithSampler => Name == resource.Name + "_texture" ||
                                                  Name == resource.Name + "_sampler",
        _ => Name == resource.Name
    };

    /// <summary>The entry of a bind group's layout for it, seen by <paramref name="stages"/>.</summary>
    public GpuBindGroupLayoutEntry ToLayoutEntry(GpuShaderStage stages)
    {
        var entry = new GpuBindGroupLayoutEntry { Binding = Binding, Visibility = stages };
        switch (Space)
        {
            case "uniform":
                entry.Buffer = new GpuBufferBindingLayout { HasDynamicOffset = true };
                break;
            case "storage,read_write":
                entry.Buffer = new GpuBufferBindingLayout { Type = GpuBufferBindingType.Storage };
                break;
            case "storage" or "storage,read":
                entry.Buffer = new GpuBufferBindingLayout { Type = GpuBufferBindingType.ReadOnlyStorage };
                break;
            case var _ when IsSampler:
                entry.Sampler = new GpuSamplerBindingLayout
                {
                    Type = IsComparison ? GpuSamplerBindingType.Comparison : GpuSamplerBindingType.Filtering
                };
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

    [GeneratedRegex(@"@binding\((?<binding>\d+)\)\s*@group\((?<group>\d+)\)\s*" +
                    @"var(?:<(?<space>[^>]+)>)?\s+(?<name>\w+)\s*:\s*(?<type>[^;]+);")]
    private static partial Regex Declaration();

    private static string WithoutNumber(string name) => Regex.Replace(name, Number, "");

    private static GpuTextureViewDimension DimensionOf(string type) =>
        type.Split('<')[0].Replace("multisampled_", "").Replace("depth_", "") switch
        {
            "texture_1d" => GpuTextureViewDimension.Dimension1D,
            "texture_2d_array" => GpuTextureViewDimension.Dimension2DArray,
            "texture_3d" => GpuTextureViewDimension.Dimension3D,
            "texture_cube" => GpuTextureViewDimension.Cube,
            "texture_cube_array" => GpuTextureViewDimension.CubeArray,
            _ => GpuTextureViewDimension.Dimension2D
        };

    private static GpuTextureSampleType SampleTypeOf(string type) => type switch
    {
        _ when type.StartsWith("texture_depth") => GpuTextureSampleType.Depth,
        _ when type.EndsWith("<u32>") => GpuTextureSampleType.Uint,
        _ when type.EndsWith("<i32>") => GpuTextureSampleType.Sint,
        _ when type.Contains("multisampled") => GpuTextureSampleType.UnfilterableFloat,
        _ => GpuTextureSampleType.Float
    };
}
