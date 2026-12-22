using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Mathematics;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>Sets the depth inside a rectangle by drawing it: Metal clears whole targets alone.</summary>
internal sealed class MetalDepthClear(MetalMainGraphicsDevice main) : IDisposable
{
    private const string Code = """
        #include <metal_stdlib>
        using namespace metal;

        [[vertex]] float4 clearVertex(uint index [[vertex_id]]) {
            return float4(float((index << 1) & 2) * 2 - 1, float(index & 2) * 2 - 1, 0, 1);
        }
        """;

    private static readonly MetalDepthState Writing = MetalDepthState.None with { DepthWrite = true };

    private readonly Lock _sync = new();
    private readonly Dictionary<MetalTargetLayout, RenderPipelineState> _pipelines = [];
    private Library _library;

    /// <summary>Sets the depth in <paramref name="area"/> of the rendering's targets, nothing else.</summary>
    public void Draw(RenderCommandEncoder rendering, MetalTargetLayout targets, Rectangle<int> area, float depth)
    {
        // Every depth drawn falls into the range of the viewport, one number here.
        rendering.SetViewport(new Adamantium.Metal.Viewport
        {
            OriginX = area.X, OriginY = area.Y, Width = area.Width, Height = area.Height, Znear = depth, Zfar = depth
        });
        rendering.SetScissorRect(new ScissorRect
        {
            X = (ulong)area.X, Y = (ulong)area.Y, Width = (ulong)area.Width, Height = (ulong)area.Height
        });
        default(MetalRasterState).Set(rendering);
        rendering.SetDepthStencilState(main.KnownStates.GetDepth(Writing));
        rendering.SetRenderPipelineState(GetPipeline(targets));
        rendering.DrawPrimitives(MetalPrimitiveType.Triangle, 0, 3);
    }

    public void Dispose()
    {
        foreach (var pipeline in _pipelines.Values)
        {
            pipeline.Dispose();
        }

        _pipelines.Clear();
        _library?.Dispose();
        _library = null;
    }

    private RenderPipelineState GetPipeline(MetalTargetLayout targets)
    {
        lock (_sync)
        {
            if (_pipelines.TryGetValue(targets, out var made))
            {
                return made;
            }

            using var pool = AutoreleasePool.Create();
            _library ??= main.CompileLibrary("Depth clear", Code);
            using var vertex = new LibraryFunctionDescriptor { Name = "clearVertex", Library = _library };
            using var descriptor = new RenderPipelineDescriptor { VertexFunctionDescriptor = vertex };
            new MetalPipelineState(targets, null, PrimitiveTopologyClass.Triangle, false, default, null, default, false)
                .Describe(descriptor, 0);
            made = main.Compiler.NewRenderPipelineState(descriptor, null);
            _pipelines.Add(targets, made);
            return made;
        }
    }
}
