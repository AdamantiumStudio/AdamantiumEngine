using System;
using System.Text.RegularExpressions;
using Adamantium.EffectsCompiler;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>A resource a Metal shader is given: its number, what it is, and which resource of the pass that is.</summary>
internal sealed partial class MetalBinding
{
    private const string TexturePart = "_texture";
    private const string SamplerPart = "_sampler";
    private const string LayoutSuffix = "_std140";

    public MetalBinding(Binding declared, EffectData.Pass pass, EffectData.Shader shader)
    {
        Kind = declared.Type;
        Index = (uint)declared.Index;
        var name = RemoveNumber(declared.Name);
        var type = RemoveNumber(Regex.Match(shader.Metal, $@"(\w+) constant\*\s*{declared.Name}\s*\[\[").Groups[1].Value);
        Resource = pass.Resources.FindIndex(resource => Is(resource, Kind, name, type));
        if (Resource < 0)
        {
            throw new NotSupportedException($"{name} of the shader in Metal's language is not a parameter of the pass.");
        }

        var resource = pass.Resources[Resource];
        if (Kind == BindingType.Texture)
        {
            var texture = new TextureBinding(declared.NativePointer, false);
            TextureType = texture.TextureType;
            DataType = texture.TextureDataType;
            IsDepth = texture.IsDepthTexture;
            Count = Math.Max(1u, (uint)texture.ArrayLength);
        }
        else if (resource.Type == EffectParameterType.UniformBuffer)
        {
            Constants = MetalConstants.Read(new BufferBinding(declared.NativePointer, false),
                shader.ConstantBuffers.Find(buffer => buffer.Name == resource.Name));
        }

        IsTextureTable = Kind == BindingType.Buffer && resource.Count == 0;
    }

    public BindingType Kind { get; }

    /// <summary>Its number among the stage's buffers, textures or samplers.</summary>
    public uint Index { get; }

    /// <summary>Where the resource is in the pass's list.</summary>
    public int Resource { get; }

    public TextureType TextureType { get; }

    public DataType DataType { get; }

    public bool IsDepth { get; }

    public uint Count { get; } = 1;

    /// <summary>Whether it is an array of textures of no length, read from a table of their handles.</summary>
    public bool IsTextureTable { get; }

    /// <summary>How the shader lays the constants out; null for anything else.</summary>
    public MetalConstants Constants { get; }

    /// <summary>The name in the effect of <paramref name="name"/>: the shader compiler numbers those it writes.</summary>
    public static string RemoveNumber(string name) => MatchNumber().Replace(name, "");

    [GeneratedRegex(@"_\d+$")]
    private static partial Regex MatchNumber();

    private static bool Is(EffectData.PassResource resource, BindingType kind, string name, string type) =>
        resource.Type switch
        {
            // SPIR-V names a constant buffer by its structure.
            EffectParameterType.UniformBuffer => kind == BindingType.Buffer && type + LayoutSuffix == resource.Name,

            // A texture with a sampler of its own is two in Metal's language.
            EffectParameterType.TextureWithSampler => name == resource.Name +
                (kind == BindingType.Sampler ? SamplerPart : TexturePart),
            _ => name == resource.Name
        };
}
