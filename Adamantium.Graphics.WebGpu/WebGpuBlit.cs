using System;
using System.Runtime.Versioning;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Effects;
using Adamantium.Graphics.WebGpu.Effects;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>Copies a picture scaled by drawing it: WebGPU has no copy that scales.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuBlit(WebGpuMainGraphicsDevice main) : IDisposable
{
    private const ulong ConstantsAlignment = 256;

    private readonly GpuRenderPassColorAttachment?[] _targets = new GpuRenderPassColorAttachment?[1];
    private readonly GpuRenderPassDescriptor _pass = new() { ColorAttachments = default };
    private BlitEffect _effect;
    private WebGpuEffectPassShaders _shaders;
    private object[] _bound;
    private ulong[] _sizes;
    private IBuffer _whole;
    private GpuSampler _linear;
    private GpuSampler _nearest;

    /// <summary>Makes <paramref name="level"/> of one layer from the level above it, half its size.</summary>
    public void Halve(GpuCommandEncoder encoder, GpuTexture image, SurfaceFormat format, uint layer, uint level)
    {
        Open();
        if (_whole == null)
        {
            SetPart(new Vector4<float>(0, 0, 1, 1));
            var constants = _effect.ConstantBuffers[0].BackingBuffer;
            _whole = Buffer.New(main.ResourceLoaderDevice, constants.Size, BufferUsageFlags.UniformBuffer,
                BufferMemoryUsage.UploadFromCpuToGpu);
            _whole.CopyFrom(constants, 0);
        }

        using var source = ViewOf(image, layer, level - 1);
        using var target = ViewOf(image, layer, level);
        Bind(source, _whole, TextureFilter.Linear);
        using var group = _shaders.Groups[0].Create(_bound, _sizes);
        Draw(encoder, group, _whole.WebGpu.Offset, target, format, GpuLoadOp.Clear, null);
    }

    /// <summary>Draws a part of one texture over a part of another's first level.</summary>
    public void Draw(GpuCommandEncoder encoder, DynamicBufferPool pages, ITexture source, Rectangle<int> from,
        ITexture target, Rectangle<int> into, TextureFilter filter)
    {
        Open();
        SetPart(new Vector4<float>(from.X / (float)source.Width, from.Y / (float)source.Height,
            from.Width / (float)source.Width, from.Height / (float)source.Height));
        var (page, offset) = pages.UploadRange(_effect.ConstantBuffers[0], ConstantsAlignment);
        Bind(source.WebGpu.LevelOf(0), page, filter);
        Draw(encoder, _shaders.Groups[0].Take(_bound, _sizes, main.Frames), page.WebGpu.Offset + offset,
            target.WebGpu.LevelOf(0), target.SurfaceFormat, GpuLoadOp.Load, into);
    }

    public void Dispose()
    {
        _whole?.Dispose();
        if (_shaders != null)
        {
            main.EffectPassShaders.Release(_shaders);
        }

        _effect?.Dispose();
    }

    private static GpuTextureView ViewOf(GpuTexture image, uint layer, uint level) =>
        image.CreateView(new GpuTextureViewDescriptor
        {
            Dimension = GpuTextureViewDimension.Dimension2D, BaseArrayLayer = layer, ArrayLayerCount = 1,
            BaseMipLevel = level, MipLevelCount = 1
        });

    private void Open()
    {
        if (_shaders != null)
        {
            return;
        }

        _effect ??= new BlitEffect(main.ResourceLoaderDevice);
        _shaders = main.ShadersOf(_effect);
        _bound = new object[_shaders.Groups[0].Bindings.Length];
        _sizes = new ulong[_bound.Length];
    }

    private void SetPart(Vector4<float> part)
    {
        _effect.Part.SetValue(part);

        // The upper left corner of the target, Y up, and from there down.
        _effect.Place.SetValue(new Vector4<float>(-1, 1, 2, -2));
    }

    private void Bind(GpuTextureView source, IBuffer constants, TextureFilter filter)
    {
        var sampler = filter == TextureFilter.Linear
            ? _linear ??= SamplerOf(TextureFilter.Linear)
            : _nearest ??= SamplerOf(filter);
        var declared = _shaders.Groups[0].Bindings;
        for (var i = 0; i < _bound.Length; i++)
        {
            var isUniform = declared[i].IsUniform;
            _sizes[i] = isUniform ? _effect.ConstantBuffers[0].BackingBuffer.Size : 0;
            _bound[i] = isUniform ? constants.WebGpu.Handle : declared[i].IsSampler ? sampler : source;
        }
    }

    private void Draw(GpuCommandEncoder encoder, GpuBindGroup group, ulong offset, GpuTextureView target,
        SurfaceFormat format, GpuLoadOp load, Rectangle<int>? into)
    {
        _targets[0] = new GpuRenderPassColorAttachment { View = target, LoadOp = load, StoreOp = GpuStoreOp.Store };
        _pass.ColorAttachments = _targets;
        var pass = encoder.BeginRenderPass(_pass);
        if (into is { } area)
        {
            pass.SetViewport(area.X, area.Y, area.Width, area.Height, 0, 1);
            pass.SetScissorRect((uint)area.X, (uint)area.Y, (uint)area.Width, (uint)area.Height);
        }

        ReadOnlySpan<uint> offsets = [(uint)offset];
        ReadOnlySpan<GpuTextureFormat> formats = [format.WebGpuFormat(main.GraphicsAdapter)];
        pass.SetPipeline(_shaders.PipelineOf(
            WebGpuPipelineState.Plain(main.KnownStates.TargetsOf(formats, null, 1))));
        pass.SetBindGroup(0, group, offsets);
        pass.Draw(3);
        pass.End();
    }

    private GpuSampler SamplerOf(TextureFilter filter) => main.Samplers.SamplerOf(new SamplerDescription
    {
        MagFilter = filter, MinFilter = filter, AddressModeU = TextureAddressMode.ClampToEdge,
        AddressModeV = TextureAddressMode.ClampToEdge
    });
}
