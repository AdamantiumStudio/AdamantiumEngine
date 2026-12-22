using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Imaging;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>Copies a picture scaled by drawing it: WebGPU has no copy that scales.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuBlit : IDisposable
{
    private const string Code = """
        struct Corner {
            @builtin(position) position: vec4f,
            @location(0) place: vec2f
        }

        @group(0) @binding(0) var picture: texture_2d<f32>;
        @group(0) @binding(1) var filtering: sampler;

        @vertex fn vertex(@builtin(vertex_index) index: u32) -> Corner {
            let place = vec2f(f32((index << 1u) & 2u), f32(index & 2u));
            return Corner(vec4f(place.x * 2 - 1, 1 - place.y * 2, 0, 1), place);
        }

        @fragment fn fragment(corner: Corner) -> @location(0) vec4f {
            return textureSample(picture, filtering, corner.place);
        }
        """;

    private readonly WebGpuMainGraphicsDevice _main;
    private readonly Dictionary<GpuTextureFormat, GpuRenderPipeline> _pipelines = [];
    private GpuShaderModule _module;
    private GpuSampler _linear;

    public WebGpuBlit(WebGpuMainGraphicsDevice main)
    {
        _main = main;
    }

    /// <summary>Makes <paramref name="level"/> of one layer from the level above it, half its size.</summary>
    public void Halve(GpuTexture image, SurfaceFormat format, uint layer, uint level)
    {
        using var source = ViewOf(image, layer, level - 1);
        using var target = ViewOf(image, layer, level);
        var pipeline = PipelineOf(format.WebGpuFormat(_main.Adapter));
        _linear ??= _main.Device.CreateSampler(new GpuSamplerDescriptor
        {
            MagFilter = GpuFilterMode.Linear, MinFilter = GpuFilterMode.Linear
        });
        using var layout = pipeline.GetBindGroupLayout(0);
        using var group = _main.Device.CreateBindGroup(new GpuBindGroupDescriptor
        {
            Layout = layout,
            Entries =
            [
                new GpuBindGroupEntry { Binding = 0, Resource = source },
                new GpuBindGroupEntry { Binding = 1, Resource = _linear }
            ]
        });

        var encoder = _main.Device.CreateCommandEncoder();
        var pass = encoder.BeginRenderPass(new GpuRenderPassDescriptor
        {
            ColorAttachments =
            [
                new GpuRenderPassColorAttachment
                {
                    View = target, LoadOp = GpuLoadOp.Clear, StoreOp = GpuStoreOp.Store
                }
            ]
        });
        pass.SetPipeline(pipeline);
        pass.SetBindGroup(0, group);
        pass.Draw(3);
        pass.End();
        _main.Device.Queue.Submit(encoder.Finish());
    }

    public void Dispose()
    {
        foreach (var pipeline in _pipelines.Values)
        {
            pipeline.Dispose();
        }

        _pipelines.Clear();
        _module?.Dispose();
        _linear?.Dispose();
    }

    private static GpuTextureView ViewOf(GpuTexture image, uint layer, uint level) =>
        image.CreateView(new GpuTextureViewDescriptor
        {
            Dimension = GpuTextureViewDimension.Dimension2D, BaseArrayLayer = layer, ArrayLayerCount = 1,
            BaseMipLevel = level, MipLevelCount = 1
        });

    private GpuRenderPipeline PipelineOf(GpuTextureFormat format)
    {
        if (_pipelines.TryGetValue(format, out var made))
        {
            return made;
        }

        _module ??= _main.Device.CreateShaderModule(new GpuShaderModuleDescriptor { Code = Code });
        made = _main.Device.CreateRenderPipeline(new GpuRenderPipelineDescriptor
        {
            Layout = GpuAutoLayoutMode.Auto,
            Vertex = new GpuVertexState { Module = _module },
            Fragment = new GpuFragmentState
            {
                Module = _module, Targets = [new GpuColorTargetState { Format = format }]
            }
        });
        _pipelines.Add(format, made);
        return made;
    }
}
