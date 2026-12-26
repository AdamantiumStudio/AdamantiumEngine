using System;
using Adamantium.Core;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.FX;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.Rendering;

/// <summary>The light rays find for a view ahead of its lit passes: how much of each light comes to the surfaces of
/// every pixel, and what they mirror. Laid out as <c>TracedLight.fxh</c> and <c>BlurredMirrors.fxh</c> say.</summary>
internal sealed class TracedLight : DisposableObject
{
    /// <summary>As many lights of a view as cast shadows in it at once, drawn by the lit passes.</summary>
    public const int MostShadows = 32;

    /// <summary>The number of a light whose shadows are seen in mirrors alone.</summary>
    public const uint ShadowsInMirrors = uint.MaxValue;

    /// <summary>What a surface rougher than that mirrors is blurred, little at first.</summary>
    public const float SharpMirror = 0.1f;

    // From that roughness on a surface mirrors the environment map alone: where what it mirrors is blurred, and where
    // it is as sharp as in a smooth one.
    private const float RoughestBlurredMirror = 0.6f;
    private const float RoughestSharpMirror = 0.2f;

    // How many see-through surfaces before the one that hides what is behind it have light of their own found: the near
    // and the far side of a thing of glass.
    private const uint SeeThroughLayers = 2;

    // As the shader's groups are, across and down.
    private const uint GroupPixels = 8;
    private const int SharesInUint = 4;

    // How many bytes each part of BlurredMirrors.fxh has for each four pixels of the view.
    private const uint MirroredPixelBytes = 16;
    private const uint MirrorSurfaceBytes = 8;
    private const uint BlurredLightBytes = 8;
    private const uint BlurredMirrorBytes = MirroredPixelBytes + MirrorSurfaceBytes + 4 * BlurredLightBytes;

    private readonly IGraphicsDevice _device;
    private readonly ForwardPlusEffect _effect;
    private IBuffer _buffer;

    /// <param name="device">The device it is found on.</param>
    /// <param name="effect">What finds it and is lit by it; it stays the caller's.</param>
    public TracedLight(IGraphicsDevice device, ForwardPlusEffect effect)
    {
        _device = device;
        _effect = effect;
    }

    /// <summary>The roughness from which on a surface mirrors the environment map alone, at that level.</summary>
    public static float GetRoughestMirror(ReflectionLevel level) => level switch
    {
        ReflectionLevel.SharpAndBlurred => RoughestBlurredMirror,
        ReflectionLevel.Sharp => RoughestSharpMirror,
        _ => 0f
    };

    /// <summary>Finds the light of the view the effect was given last. Outside rendering.</summary>
    /// <param name="camera">The camera the view is seen by.</param>
    /// <param name="scene">What its rays meet, built.</param>
    /// <param name="viewport">Where on the target the view is.</param>
    /// <param name="shadows">How many of its lights cast shadows, numbered from 1.</param>
    /// <param name="reflections">What its surfaces mirror of what rays find.</param>
    /// <param name="hasSeeThrough">Whether there are see-through surfaces in it to find light for.</param>
    public void Find(Camera camera, TracedScene scene, in Vector4F viewport, int shadows, ReflectionLevel reflections,
        bool hasSeeThrough)
    {
        var hasMirrors = reflections != ReflectionLevel.Off;
        var hasBlurredMirrors = reflections == ReflectionLevel.SharpAndBlurred;
        var width = (uint)MathF.Ceiling(viewport.Z);
        var height = (uint)MathF.Ceiling(viewport.W);
        var layers = hasSeeThrough ? SeeThroughLayers : 0;
        // How far the surface is, the shares of its light, and what it mirrors.
        var stride = 1 + (uint)((shadows + SharesInUint - 1) / SharesInUint) + (hasMirrors ? 1u : 0u);
        // A whole number of what is laid out after it.
        var foundBytes = Align((ulong)width * height * (1 + layers) * stride * sizeof(uint), MirroredPixelBytes);
        var mirrorsWidth = (width + 1) / 2;
        var mirrorsHeight = (height + 1) / 2;
        var mirrors = hasBlurredMirrors ? (ulong)mirrorsWidth * mirrorsHeight : 0;
        EnsureBuffer(foundBytes + mirrors * BlurredMirrorBytes);

        _effect.WorldFromView.SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        _effect.ClipDepths.SetValue(camera.GetClipDepths());
        _effect.RayScene.SetResource(scene.Structure);
        _effect.RayCopies.SetValue(scene.CopiesAddress);
        _effect.RayMeshes.SetValue(scene.MeshesAddress);
        _effect.RoughestMirror.SetValue(GetRoughestMirror(reflections));
        _effect.RoughestClearMirror.SetValue(RoughestSharpMirror);
        _effect.SharpMirror.SetValue(hasBlurredMirrors ? SharpMirror : 1f);
        _effect.SeeThroughLayers.SetValue(layers);
        _effect.FoundSize.SetValue(new Vector2<uint>(width, height));
        _effect.FoundStride.SetValue(stride);
        _effect.MirrorsSize.SetValue(new Vector2<uint>(mirrorsWidth, mirrorsHeight));
        PlaceMirrors(_buffer.GetDeviceAddress() + foundBytes, mirrors);
        GiveTo(isMetByRays: true);

        // A frame in flight may still read it.
        _device.BufferBarrier(_buffer, PipelineStages.FragmentShader, MemoryAccess.ShaderRead,
            PipelineStages.ComputeShader, MemoryAccess.ShaderWrite);
        Run(_effect.ForwardPlusFindLightPass, width, height);
        if (hasBlurredMirrors)
        {
            RunAfterLast(_effect.ForwardPlusSendMirroredRaysPass, mirrorsWidth, mirrorsHeight);
            RunAfterLast(_effect.ForwardPlusMeanNearPass, mirrorsWidth, mirrorsHeight);
            RunAfterLast(_effect.ForwardPlusMeanWidePass, mirrorsWidth, mirrorsHeight);
            RunAfterLast(_effect.ForwardPlusSpreadMirrorsPass, mirrorsWidth, mirrorsHeight);
            RunAfterLast(_effect.ForwardPlusEvenMirrorsPass, mirrorsWidth, mirrorsHeight);
            RunAfterLast(_effect.ForwardPlusSmoothMirrorsPass, mirrorsWidth, mirrorsHeight);
        }

        _device.BufferBarrier(_buffer, PipelineStages.ComputeShader, MemoryAccess.ShaderWrite,
            PipelineStages.FragmentShader, MemoryAccess.ShaderRead);
    }

    /// <summary>Gives what was found, if anything, to the surfaces drawn next. Those no ray meets have none: they would
    /// take the light of what is behind them.</summary>
    public void GiveTo(bool isMetByRays) =>
        _effect.Found.SetValue(isMetByRays && _buffer != null ? _buffer.GetDeviceAddress() : 0);

    /// <summary>Lets go of it once no frame in flight reads it: no rays are sent any more.</summary>
    public void LetGo()
    {
        if (_buffer is { IsDisposed: false })
        {
            _device.AddToDeferDisposeQueue(_buffer);
        }

        _buffer = null;
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            LetGo();
        }

        base.Dispose(disposeManagedResources);
    }

    private static ulong Align(ulong size, ulong unit) => (size + unit - 1) / unit * unit;

    // Tells the effect where each part of so many blurred mirrors is, one after another.
    private void PlaceMirrors(ulong address, ulong count)
    {
        _effect.MirroredPixels.SetValue(address);
        address += count * MirroredPixelBytes;
        _effect.MirrorSurfaces.SetValue(address);
        address += count * MirrorSurfaceBytes;
        _effect.SpreadMirrors.SetValue(address);
        address += count * BlurredLightBytes;
        _effect.EvenedMirrors.SetValue(address);
        address += count * BlurredLightBytes;
        _effect.NearMeans.SetValue(address);
        address += count * BlurredLightBytes;
        _effect.WideMeans.SetValue(address);
    }

    private void Run(IEffectPass pass, uint width, uint height)
    {
        pass.Apply();
        _device.Dispatch((width + GroupPixels - 1) / GroupPixels, (height + GroupPixels - 1) / GroupPixels);
    }

    // Runs it once what the last pass wrote is there to be read.
    private void RunAfterLast(IEffectPass pass, uint width, uint height)
    {
        _device.BufferBarrier(_buffer, PipelineStages.ComputeShader, MemoryAccess.ShaderWrite,
            PipelineStages.ComputeShader, MemoryAccess.ShaderRead | MemoryAccess.ShaderWrite);
        Run(pass, width, height);
    }

    // Reused while it is big enough and not four times as big as it need be: glass that comes into the view and goes
    // makes no new one each time.
    private void EnsureBuffer(ulong size)
    {
        if (_buffer is { IsDisposed: false } && _buffer.TotalSize >= size && _buffer.TotalSize / 4 <= size)
        {
            return;
        }

        LetGo();
        _buffer = Buffer.New(_device, size, BufferUsageFlags.StorageBuffer, BufferMemoryUsage.GpuOnly);
    }
}
