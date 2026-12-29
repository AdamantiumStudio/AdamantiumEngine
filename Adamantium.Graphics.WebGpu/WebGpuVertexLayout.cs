using System;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Imaging;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The vertex buffers drawn together, a structure each, their inputs numbered through all of them.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuVertexLayout
{
    private readonly Type[] _types;

    public WebGpuVertexLayout(ReadOnlySpan<Type> types)
    {
        _types = types.ToArray();
        Buffers = new GpuVertexBufferLayout[types.Length];
        var location = 0u;
        for (var i = 0; i < types.Length; i++)
        {
            var structure = VertexStructure.Of(types[i]);
            var attributes = new GpuVertexAttribute[structure.Inputs.Count];
            for (var input = 0; input < attributes.Length; input++)
            {
                attributes[input] = new GpuVertexAttribute
                {
                    Format = FormatOf(structure.Inputs[input].Format), Offset = structure.Inputs[input].Offset,
                    ShaderLocation = location++
                };
            }

            Buffers[i] = new GpuVertexBufferLayout
            {
                ArrayStride = structure.Stride, Attributes = attributes,
                StepMode = structure.IsPerInstance ? GpuVertexStepMode.Instance : GpuVertexStepMode.Vertex
            };
        }
    }

    public ReadOnlySpan<Type> Types => _types;

    public GpuVertexBufferLayout[] Buffers { get; }

    private static GpuVertexFormat FormatOf(PixelFormat format) => format switch
    {
        PixelFormat.R32_SFLOAT => GpuVertexFormat.Float32,
        PixelFormat.R32G32_SFLOAT => GpuVertexFormat.Float32x2,
        PixelFormat.R32G32B32_SFLOAT => GpuVertexFormat.Float32x3,
        PixelFormat.R32G32B32A32_SFLOAT => GpuVertexFormat.Float32x4,
        PixelFormat.R32_UINT => GpuVertexFormat.Uint32,
        PixelFormat.R32G32_UINT => GpuVertexFormat.Uint32x2,
        PixelFormat.R32G32B32_UINT => GpuVertexFormat.Uint32x3,
        PixelFormat.R32G32B32A32_UINT => GpuVertexFormat.Uint32x4,
        PixelFormat.R32_SINT => GpuVertexFormat.Sint32,
        PixelFormat.R32G32_SINT => GpuVertexFormat.Sint32x2,
        PixelFormat.R32G32B32_SINT => GpuVertexFormat.Sint32x3,
        PixelFormat.R32G32B32A32_SINT => GpuVertexFormat.Sint32x4,
        PixelFormat.R16G16_SFLOAT => GpuVertexFormat.Float16x2,
        PixelFormat.R16G16B16A16_SFLOAT => GpuVertexFormat.Float16x4,
        PixelFormat.R16G16_UNORM => GpuVertexFormat.Unorm16x2,
        PixelFormat.R16G16B16A16_UNORM => GpuVertexFormat.Unorm16x4,
        PixelFormat.R16G16_SNORM => GpuVertexFormat.Snorm16x2,
        PixelFormat.R16G16B16A16_SNORM => GpuVertexFormat.Snorm16x4,
        PixelFormat.R8G8B8A8_UNORM => GpuVertexFormat.Unorm8x4,
        PixelFormat.R8G8B8A8_SNORM => GpuVertexFormat.Snorm8x4,
        PixelFormat.R8G8B8A8_UINT => GpuVertexFormat.Uint8x4,
        PixelFormat.R8G8B8A8_SINT => GpuVertexFormat.Sint8x4,
        PixelFormat.B8G8R8A8_UNORM => GpuVertexFormat.Unorm8x4Bgra,
        PixelFormat.A2B10G10R10_UNORM_PACK32 => GpuVertexFormat.Unorm10_10_10_2,
        _ => throw new NotSupportedException($"WebGPU reads no vertex field of {format}.")
    };
}
