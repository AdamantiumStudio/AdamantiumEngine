using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Effects;
using Adamantium.Mathematics;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>Copies a picture scaled by drawing it: Metal has no copy that scales.</summary>
internal sealed class MetalBlit(MetalMainGraphicsDevice main) : IDisposable
{
    private const ulong PartSize = 16;

    private const string Code = """
        #include <metal_stdlib>
        using namespace metal;

        struct Part {
            float2 corner;
            float2 size;
        };

        struct Corner {
            float4 position [[position]];
            float2 place;
        };

        [[vertex]] Corner blitVertex(uint index [[vertex_id]], constant Part& part [[buffer(0)]]) {
            float2 place = float2((index << 1) & 2, index & 2);
            return { float4(place.x * 2 - 1, 1 - place.y * 2, 0, 1), part.corner + place * part.size };
        }

        [[fragment]] float4 blitFragment(Corner corner [[stage_in]], texture2d<float> picture [[texture(0)]],
            sampler filtering [[sampler(0)]]) {
            return picture.sample(filtering, corner.place, level(0));
        }

        [[fragment]] float4 blitOpaqueFragment(Corner corner [[stage_in]], texture2d<float> picture [[texture(0)]],
            sampler filtering [[sampler(0)]]) {
            return float4(picture.sample(filtering, corner.place, level(0)).rgb, 1);
        }
        """;

    private readonly Lock _sync = new();
    private readonly Dictionary<(MetalPixelFormat Format, bool IsOpaque), RenderPipelineState> _pipelines = [];
    private readonly SamplerDescription _linear = Describe(TextureFilter.Linear);
    private readonly SamplerDescription _nearest = Describe(TextureFilter.Nearest);
    private Library _library;

    /// <summary>Draws a part of one texture over a part of another's first level.</summary>
    public void Draw(MetalCommands commands, MetalPass pass, MetalArguments arguments, DynamicBufferPool pages,
        ITexture source, Rectangle<int> from, ITexture target, Rectangle<int> into, TextureFilter filter)
    {
        using var pool = AutoreleasePool.Create();
        arguments.SetBuffer(0, pages.Upload<float>(
        [
            from.X / (float)source.Width, from.Y / (float)source.Height, from.Width / (float)source.Width,
            from.Height / (float)source.Height
        ]));
        arguments.SetTexture(0, source.Metal.GetId(TextureType._2D));
        arguments.SetSampler(0, main.Samplers.GetId(filter == TextureFilter.Linear ? _linear : _nearest));

        pass.SetColor(0, target.Metal.Image, MetalLoadAction.Load, default);
        var rendering = pass.Open(commands, target.Width, target.Height);
        rendering.SetViewport(new Adamantium.Metal.Viewport
        {
            OriginX = into.X, OriginY = into.Y, Width = into.Width, Height = into.Height, Zfar = 1
        });
        if (into != new Rectangle<int>(0, 0, (int)target.Width, (int)target.Height))
        {
            rendering.SetScissorRect(new ScissorRect
            {
                X = (ulong)into.X, Y = (ulong)into.Y, Width = (ulong)into.Width, Height = (ulong)into.Height
            });
        }

        rendering.SetRenderPipelineState(GetPipeline(target.Metal.Image.PixelFormat, target.Metal.IsOpaque));
        rendering.SetArgumentTable(arguments.Table, RenderStages.Vertex | RenderStages.Fragment);
        rendering.DrawPrimitives(MetalPrimitiveType.Triangle, 0, 3);
        commands.CloseEncoder();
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

    private static SamplerDescription Describe(TextureFilter filter) => new()
    {
        MagFilter = filter, MinFilter = filter, AddressModeU = TextureAddressMode.ClampToEdge,
        AddressModeV = TextureAddressMode.ClampToEdge
    };

    private RenderPipelineState GetPipeline(MetalPixelFormat format, bool isOpaque)
    {
        lock (_sync)
        {
            if (_pipelines.TryGetValue((format, isOpaque), out var made))
            {
                return made;
            }

            _library ??= main.CompileLibrary("Blit", Code);
            using var vertex = new LibraryFunctionDescriptor { Name = "blitVertex", Library = _library };
            using var fragment = new LibraryFunctionDescriptor
            {
                Name = isOpaque ? "blitOpaqueFragment" : "blitFragment", Library = _library
            };
            using var descriptor = new RenderPipelineDescriptor
            {
                VertexFunctionDescriptor = vertex, FragmentFunctionDescriptor = fragment
            };
            descriptor.ColorAttachments[0].PixelFormat = format;
            made = main.Compiler.NewRenderPipelineState(descriptor, null);
            _pipelines.Add((format, isOpaque), made);
            return made;
        }
    }
}
