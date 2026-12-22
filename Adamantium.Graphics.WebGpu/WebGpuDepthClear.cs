using System;
using System.Runtime.Versioning;
using Adamantium.FX;
using Adamantium.Graphics.WebGpu.Effects;
using Adamantium.Mathematics;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>Sets the depth inside a rectangle by drawing it: WebGPU clears whole targets alone.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuDepthClear(WebGpuMainGraphicsDevice main) : IDisposable
{
    private DepthClearEffect _effect;
    private WebGpuEffectPassShaders _shaders;

    public GpuShaderModule PixelModule => Shaders.PixelModule;

    private WebGpuEffectPassShaders Shaders
    {
        get
        {
            _effect ??= new DepthClearEffect(main.ResourceLoaderDevice);
            return _shaders ??= main.ShadersOf(_effect);
        }
    }

    /// <summary>Sets the depth in <paramref name="area"/> of the pass's targets, nothing else.</summary>
    public void Draw(GpuRenderPassEncoder pass, WebGpuTargetLayout targets, Rectangle<int> area, float depth)
    {
        // Every depth drawn falls into the range of the viewport, one number here.
        pass.SetViewport(area.X, area.Y, area.Width, area.Height, depth, depth);
        pass.SetScissorRect((uint)area.X, (uint)area.Y, (uint)area.Width, (uint)area.Height);
        pass.SetPipeline(Shaders.PipelineOf(WebGpuPipelineState.Plain(targets) with { DepthWrite = true }));
        pass.Draw(3);
    }

    public void Dispose()
    {
        if (_shaders != null)
        {
            main.EffectPassShaders.Release(_shaders);
        }

        _effect?.Dispose();
    }
}
