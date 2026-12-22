using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Effects;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>Copies a picture scaled by drawing it: WebGPU has no copy that scales.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuBlit : IDisposable
{
    private const ulong PartSize = 16;
    private const ulong PartAlignment = 256;

    private const string Code = """
        struct Part {
            corner: vec2f,
            size: vec2f
        }

        struct Corner {
            @builtin(position) position: vec4f,
            @location(0) place: vec2f
        }

        @group(0) @binding(0) var picture: texture_2d<f32>;
        @group(0) @binding(1) var filtering: sampler;
        @group(0) @binding(2) var<uniform> part: Part;

        @vertex fn vertex(@builtin(vertex_index) index: u32) -> Corner {
            let place = vec2f(f32((index << 1u) & 2u), f32(index & 2u));
            return Corner(vec4f(place.x * 2 - 1, 1 - place.y * 2, 0, 1), part.corner + place * part.size);
        }

        @fragment fn fragment(corner: Corner) -> @location(0) vec4f {
            return textureSampleLevel(picture, filtering, corner.place, 0);
        }
        """;

    private readonly WebGpuMainGraphicsDevice _main;
    private readonly Dictionary<GpuTextureFormat, (GpuRenderPipeline Pipeline, GpuBindGroupLayout Layout)>
        _pipelines = [];
    private readonly GpuBindGroupEntry[] _entries = new GpuBindGroupEntry[3];
    private readonly GpuRenderPassColorAttachment?[] _targets = new GpuRenderPassColorAttachment?[1];
    private readonly GpuBindGroupDescriptor _group;
    private readonly GpuRenderPassDescriptor _pass;
    private GpuShaderModule _module;
    private GpuBuffer _whole;
    private GpuSampler _linear;
    private GpuSampler _nearest;

    public WebGpuBlit(WebGpuMainGraphicsDevice main)
    {
        _main = main;
        _group = new GpuBindGroupDescriptor { Layout = null, Entries = _entries };
        _pass = new GpuRenderPassDescriptor { ColorAttachments = _targets };
    }

    /// <summary>Makes <paramref name="level"/> of one layer from the level above it, half its size.</summary>
    public void Halve(GpuCommandEncoder encoder, GpuTexture image, SurfaceFormat format, uint layer, uint level)
    {
        using var source = ViewOf(image, layer, level - 1);
        using var target = ViewOf(image, layer, level);
        var part = new GpuBufferBinding { Buffer = WholePart(), Size = PartSize };
        Draw(encoder, source, part, TextureFilter.Linear, target, format, GpuLoadOp.Clear, null);
    }

    /// <summary>Draws a part of one texture over a part of another's first level.</summary>
    public void Draw(GpuCommandEncoder encoder, DynamicBufferPool pages, ITexture source, Rectangle<int> from,
        ITexture target, Rectangle<int> into, TextureFilter filter)
    {
        ReadOnlySpan<float> part =
        [
            from.X / (float)source.Width, from.Y / (float)source.Height, from.Width / (float)source.Width,
            from.Height / (float)source.Height
        ];
        var (page, offset) = pages.Allocate(PartSize, PartAlignment);
        page.SetData(part, (uint)offset);
        var memory = page.WebGpu;
        Draw(encoder, source.WebGpu.LevelOf(0),
            new GpuBufferBinding { Buffer = memory.Handle, Offset = memory.Offset + offset, Size = PartSize }, filter,
            target.WebGpu.LevelOf(0), target.SurfaceFormat, GpuLoadOp.Load, into);
    }

    public void Dispose()
    {
        foreach (var (pipeline, layout) in _pipelines.Values)
        {
            layout.Dispose();
            pipeline.Dispose();
        }

        _pipelines.Clear();
        _module?.Dispose();
        _whole?.Dispose();
    }

    private static GpuTextureView ViewOf(GpuTexture image, uint layer, uint level) =>
        image.CreateView(new GpuTextureViewDescriptor
        {
            Dimension = GpuTextureViewDimension.Dimension2D, BaseArrayLayer = layer, ArrayLayerCount = 1,
            BaseMipLevel = level, MipLevelCount = 1
        });

    private void Draw(GpuCommandEncoder encoder, GpuTextureView source, GpuBufferBinding part, TextureFilter filter,
        GpuTextureView target, SurfaceFormat format, GpuLoadOp load, Rectangle<int>? into)
    {
        var (pipeline, layout) = PipelineOf(format.WebGpuFormat(_main.GraphicsAdapter));
        var sampler = filter == TextureFilter.Linear
            ? _linear ??= SamplerOf(TextureFilter.Linear)
            : _nearest ??= SamplerOf(filter);
        _entries[0] = new GpuBindGroupEntry { Binding = 0, Resource = source };
        _entries[1] = new GpuBindGroupEntry { Binding = 1, Resource = sampler };
        _entries[2] = new GpuBindGroupEntry { Binding = 2, Resource = part };
        _group.Layout = layout;
        using var group = _main.Device.CreateBindGroup(_group);
        _targets[0] = new GpuRenderPassColorAttachment { View = target, LoadOp = load, StoreOp = GpuStoreOp.Store };
        var pass = encoder.BeginRenderPass(_pass);
        if (into is { } area)
        {
            pass.SetViewport(area.X, area.Y, area.Width, area.Height, 0, 1);
            pass.SetScissorRect((uint)area.X, (uint)area.Y, (uint)area.Width, (uint)area.Height);
        }

        pass.SetPipeline(pipeline);
        pass.SetBindGroup(0, group);
        pass.Draw(3);
        pass.End();
    }

    private GpuSampler SamplerOf(TextureFilter filter) => _main.Samplers.SamplerOf(new SamplerDescription
    {
        MagFilter = filter, MinFilter = filter, AddressModeU = TextureAddressMode.ClampToEdge,
        AddressModeV = TextureAddressMode.ClampToEdge
    });

    private GpuBuffer WholePart()
    {
        if (_whole == null)
        {
            _whole = _main.Device.CreateBuffer(new GpuBufferDescriptor
            {
                Size = PartSize, Usage = GpuBufferUsage.Uniform | GpuBufferUsage.CopyDst
            });
            ReadOnlySpan<float> part = [0, 0, 1, 1];
            _main.Device.Queue.WriteBuffer(_whole, 0, MemoryMarshal.AsBytes(part));
        }

        return _whole;
    }

    private (GpuRenderPipeline Pipeline, GpuBindGroupLayout Layout) PipelineOf(GpuTextureFormat format)
    {
        if (_pipelines.TryGetValue(format, out var made))
        {
            return made;
        }

        _module ??= _main.Device.CreateShaderModule(new GpuShaderModuleDescriptor { Code = Code });
        var pipeline = _main.Device.CreateRenderPipeline(new GpuRenderPipelineDescriptor
        {
            Layout = GpuAutoLayoutMode.Auto,
            Vertex = new GpuVertexState { Module = _module },
            Fragment = new GpuFragmentState
            {
                Module = _module, Targets = new[] { new GpuColorTargetState { Format = format } }
            }
        });
        made = (pipeline, pipeline.GetBindGroupLayout(0));
        _pipelines.Add(format, made);
        return made;
    }
}
