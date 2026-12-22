using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Mathematics;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>Sets the depth inside a rectangle by drawing it: WebGPU clears whole targets alone.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuDepthClear(GpuDevice device) : IDisposable
{
    private const string Code = """
        @vertex fn vertex(@builtin(vertex_index) index: u32) -> @builtin(position) vec4f {
            return vec4f(f32((index << 1u) & 2u) * 2 - 1, f32(index & 2u) * 2 - 1, 0, 1);
        }

        @fragment fn fragment() {
        }
        """;

    private readonly Dictionary<WebGpuTargetLayout, GpuRenderPipeline> _pipelines = [];
    private GpuShaderModule _module;

    public GpuShaderModule Module =>
        _module ??= device.CreateShaderModule(new GpuShaderModuleDescriptor { Code = Code });

    /// <summary>Sets the depth in <paramref name="area"/> of the pass's targets, nothing else.</summary>
    public void Draw(GpuRenderPassEncoder pass, WebGpuTargetLayout targets, Rectangle<int> area, float depth)
    {
        // Every depth drawn falls into the range of the viewport, one number here.
        pass.SetViewport(area.X, area.Y, area.Width, area.Height, depth, depth);
        pass.SetScissorRect((uint)area.X, (uint)area.Y, (uint)area.Width, (uint)area.Height);
        pass.SetPipeline(PipelineOf(targets));
        pass.Draw(3);
    }

    public void Dispose()
    {
        foreach (var pipeline in _pipelines.Values)
        {
            pipeline.Dispose();
        }

        _pipelines.Clear();
        _module?.Dispose();
    }

    private GpuRenderPipeline PipelineOf(WebGpuTargetLayout targets)
    {
        if (_pipelines.TryGetValue(targets, out var made))
        {
            return made;
        }

        var colors = new GpuColorTargetState[targets.Colors.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = new GpuColorTargetState { Format = targets.Colors[i], WriteMask = GpuColorWrite.None };
        }

        made = device.CreateRenderPipeline(new GpuRenderPipelineDescriptor
        {
            Layout = GpuAutoLayoutMode.Auto,
            Vertex = new GpuVertexState { Module = Module },
            Fragment = new GpuFragmentState { Module = Module, Targets = colors },
            Multisample = new GpuMultisampleState { Count = targets.Samples },
            DepthStencil = new GpuDepthStencilState
            {
                Format = targets.Depth.GetValueOrDefault(), DepthWriteEnabled = true,
                DepthCompare = GpuCompareFunction.Always, StencilWriteMask = 0
            }
        });
        _pipelines.Add(targets, made);
        return made;
    }
}
