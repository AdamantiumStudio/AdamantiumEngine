using System;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>The vertex buffers drawn together, a structure each, their inputs numbered through all of them.</summary>
internal sealed class MetalVertexLayout
{
    // Buffers of a shader's own are numbered from 0, so these go down from the last there is.
    private const uint LastBuffer = MetalArguments.BufferCount - 1;

    private readonly Type[] _types;
    private readonly VertexStructure[] _structures;

    public MetalVertexLayout(ReadOnlySpan<Type> types)
    {
        _types = types.ToArray();
        _structures = Array.ConvertAll(_types, VertexStructure.Of);
    }

    public ReadOnlySpan<Type> Types => _types;

    /// <summary>The number the vertex buffer of <paramref name="index"/> has among a shader's.</summary>
    public static uint GetBufferIndex(int index) => LastBuffer - (uint)index;

    /// <summary>Describes the inputs for a pipeline.</summary>
    public void Describe(VertexDescriptor descriptor)
    {
        var attributes = descriptor.Attributes;
        var layouts = descriptor.Layouts;
        var location = 0u;
        for (var i = 0; i < _structures.Length; i++)
        {
            var structure = _structures[i];
            foreach (var input in structure.Inputs)
            {
                var attribute = attributes[location++];
                attribute.Format = GetFormat(input.Format);
                attribute.Offset = input.Offset;
                attribute.BufferIndex = GetBufferIndex(i);
            }

            var layout = layouts[GetBufferIndex(i)];
            layout.Stride = structure.Stride;
            layout.StepFunction = structure.IsPerInstance ? VertexStepFunction.PerInstance : VertexStepFunction.PerVertex;
        }
    }

    private static VertexFormat GetFormat(PixelFormat format) => format switch
    {
        PixelFormat.R32_SFLOAT => VertexFormat.Float,
        PixelFormat.R32G32_SFLOAT => VertexFormat.Float2,
        PixelFormat.R32G32B32_SFLOAT => VertexFormat.Float3,
        PixelFormat.R32G32B32A32_SFLOAT => VertexFormat.Float4,
        PixelFormat.R32_UINT => VertexFormat.UInt,
        PixelFormat.R32G32_UINT => VertexFormat.UInt2,
        PixelFormat.R32G32B32_UINT => VertexFormat.UInt3,
        PixelFormat.R32G32B32A32_UINT => VertexFormat.UInt4,
        PixelFormat.R32_SINT => VertexFormat.Int,
        PixelFormat.R32G32_SINT => VertexFormat.Int2,
        PixelFormat.R32G32B32_SINT => VertexFormat.Int3,
        PixelFormat.R32G32B32A32_SINT => VertexFormat.Int4,
        PixelFormat.R16_SFLOAT => VertexFormat.Half,
        PixelFormat.R16G16_SFLOAT => VertexFormat.Half2,
        PixelFormat.R16G16B16A16_SFLOAT => VertexFormat.Half4,
        PixelFormat.R16G16_UINT => VertexFormat.UShort2,
        PixelFormat.R16G16B16A16_UINT => VertexFormat.UShort4,
        PixelFormat.R16G16_SINT => VertexFormat.Short2,
        PixelFormat.R16G16B16A16_SINT => VertexFormat.Short4,
        PixelFormat.R16G16_UNORM => VertexFormat.UShort2Normalized,
        PixelFormat.R16G16B16A16_UNORM => VertexFormat.UShort4Normalized,
        PixelFormat.R16G16_SNORM => VertexFormat.Short2Normalized,
        PixelFormat.R16G16B16A16_SNORM => VertexFormat.Short4Normalized,
        PixelFormat.R8G8B8A8_UNORM => VertexFormat.UChar4Normalized,
        PixelFormat.R8G8B8A8_SNORM => VertexFormat.Char4Normalized,
        PixelFormat.R8G8B8A8_UINT => VertexFormat.UChar4,
        PixelFormat.R8G8B8A8_SINT => VertexFormat.Char4,
        PixelFormat.B8G8R8A8_UNORM => VertexFormat.UChar4Normalized_BGRA,
        PixelFormat.A2B10G10R10_UNORM_PACK32 => VertexFormat.UInt1010102Normalized,
        _ => throw new NotSupportedException($"The Metal back end reads no vertex field of {format}.")
    };
}
