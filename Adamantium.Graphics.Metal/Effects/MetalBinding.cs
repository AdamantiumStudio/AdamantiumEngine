using System;
using Adamantium.EffectsCompiler;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>A resource a Metal shader is given: its number, what it is, and which resource of the pass that is.</summary>
internal sealed class MetalBinding
{
    public MetalBinding(Binding declared, EffectData.Pass pass, MetalPassLayout layout)
    {
        Kind = declared.Type;
        Index = (uint)declared.Index;
        Resource = layout.Find(Kind, Index);
        IsTextureTable = MetalPassLayout.IsTextureTable(pass.Resources[Resource]);
        if (Kind == BindingType.Texture)
        {
            var texture = new TextureBinding(declared.NativePointer, false);
            TextureType = texture.TextureType;
            DataType = texture.TextureDataType;
            Count = Math.Max(1u, (uint)texture.ArrayLength);
            IsChroma = layout.IsChroma(Resource, Index);
        }
    }

    public BindingType Kind { get; }

    /// <summary>Its number among the stage's buffers, textures or samplers.</summary>
    public uint Index { get; }

    /// <summary>Where the resource is in the pass's list.</summary>
    public int Resource { get; }

    public TextureType TextureType { get; }

    public DataType DataType { get; }

    public uint Count { get; } = 1;

    /// <summary>Whether it is the CbCr of a picture in planes, the picture's own number being its Y'.</summary>
    public bool IsChroma { get; }

    /// <summary>Whether it is an array of textures of no length, read from a table of their handles.</summary>
    public bool IsTextureTable { get; }
}
