using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.WebGpu.Effects;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>What a shader reads where nothing is bound: clear textures, a linear sampler, an empty buffer.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuStandIns : IDisposable
{
    private const uint CubeFaces = 6;

    private static readonly SamplerDescription Comparison =
        SamplerStates.LinearClampToEdge.Description with { CompareEnabled = true };

    private readonly WebGpuMainGraphicsDevice _main;
    private readonly Dictionary<(GpuTextureViewDimension, GpuTextureSampleType, bool),
        (GpuTexture Texture, GpuTextureView View)> _textures = [];
    private OwnedGpuBuffer _buffer;

    public WebGpuStandIns(WebGpuMainGraphicsDevice main)
    {
        _main = main;
    }

    public GpuBuffer Buffer => (_buffer ??= new OwnedGpuBuffer(_main.Device.CreateBuffer(new GpuBufferDescriptor
    {
        Size = 256, Usage = GpuBufferUsage.Storage
    }))).Handle;

    /// <summary>The sampler of the kind <paramref name="declared"/> asks for.</summary>
    public GpuSampler SamplerOf(in WgslBinding declared) =>
        _main.Samplers.SamplerOf(declared.IsComparison ? Comparison : SamplerStates.LinearClampToEdge.Description);

    /// <summary>The view of a clear texture of the kind <paramref name="declared"/> asks for.</summary>
    public GpuTextureView TextureOf(in WgslBinding declared)
    {
        var kind = (declared.Dimension, declared.SampleType, declared.IsMultisampled);
        if (_textures.TryGetValue(kind, out var made))
        {
            return made.View;
        }

        var usage = GpuTextureUsage.TextureBinding;
        var texture = _main.Device.CreateTexture(new GpuTextureDescriptor
        {
            Label = "Nothing bound",
            Size = new GpuExtent3D(1, 1,
                declared.Dimension is GpuTextureViewDimension.Cube or GpuTextureViewDimension.CubeArray
                    ? CubeFaces
                    : 1),
            SampleCount = declared.IsMultisampled ? 4u : 1,
            Dimension = declared.Dimension switch
            {
                GpuTextureViewDimension.Dimension1D => GpuTextureDimension.Dimension1D,
                GpuTextureViewDimension.Dimension3D => GpuTextureDimension.Dimension3D,
                _ => GpuTextureDimension.Dimension2D
            },
            Format = declared.SampleType switch
            {
                GpuTextureSampleType.Depth => GpuTextureFormat.Depth16Unorm,
                GpuTextureSampleType.Uint => GpuTextureFormat.Rgba8Uint,
                GpuTextureSampleType.Sint => GpuTextureFormat.Rgba8Sint,
                _ => GpuTextureFormat.Rgba8Unorm
            },
            Usage = declared.IsMultisampled ? usage | GpuTextureUsage.RenderAttachment : usage
        });
        var view = texture.CreateView(new GpuTextureViewDescriptor { Dimension = declared.Dimension });
        _textures.Add(kind, (texture, view));
        return view;
    }

    public void Dispose()
    {
        foreach (var (texture, view) in _textures.Values)
        {
            view.Dispose();
            texture.Destroy();
            texture.Dispose();
        }

        _textures.Clear();
        _buffer?.Dispose();
        _buffer = null;
    }
}
