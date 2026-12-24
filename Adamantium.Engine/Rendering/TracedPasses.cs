using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS.Components;
using Adamantium.EffectsCompiler;
using Adamantium.FX;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.Rendering;

/// <summary>The lit passes with shadows and reflections, each in place of the usual one of its name, and the pass that
/// finds both by rays ahead of them. What they share with the usual effect that one alone is given, and hands on.
/// </summary>
internal sealed class TracedPasses : DisposableObject
{
    /// <summary>As many lights of a view as cast shadows in it at once, drawn by the lit passes.</summary>
    public const int MostShadows = 32;

    /// <summary>The number of a light whose shadows are seen in mirrors alone.</summary>
    public const uint ShadowsInMirrors = uint.MaxValue;

    /// <summary>From that roughness on a surface mirrors the environment map alone.</summary>
    public const float RoughestMirror = 0.2f;

    // How many see-through surfaces before the one that hides what is behind it have light of their own found: the near
    // and the far side of a thing of glass.
    private const uint SeeThroughLayers = 2;

    // As the shader's groups are, across and down.
    private const uint GroupPixels = 8;
    private const int SharesInUint = 4;

    private readonly IGraphicsDevice _device;
    private readonly ForwardPlusEffect _usual;
    private readonly TracedForwardPlusEffect _traced;
    private readonly Dictionary<IEffectPass, IEffectPass> _passes = [];
    // The values both effects have: the usual one's, then its own.
    private readonly List<(EffectParameter Usual, EffectParameter Traced)> _values = [];
    // Of each surface kept of every pixel, how far it is, how much of each light comes to it and what it mirrors.
    private IBuffer _found;

    /// <param name="device">The device it draws on.</param>
    /// <param name="usual">What the usual passes are of; it stays the caller's.</param>
    public TracedPasses(IGraphicsDevice device, ForwardPlusEffect usual)
    {
        _device = device;
        _usual = usual;
        _traced = ToDispose(new TracedForwardPlusEffect(device));
        foreach (var technique in _traced.Techniques)
        {
            foreach (var pass in technique.Passes)
            {
                if (pass != _traced.RaysFindLightPass)
                {
                    _passes.Add(usual.Techniques[technique.Name].Passes[pass.Name], pass);
                }
            }
        }
    }

    /// <summary>Takes the view the usual passes were given last and finds its shadows and what is mirrored in it.
    /// Outside rendering.</summary>
    /// <param name="camera">The camera the view is seen by.</param>
    /// <param name="scene">What its rays meet, built.</param>
    /// <param name="viewport">Where on the target the view is.</param>
    /// <param name="shadows">How many of its lights cast shadows, numbered from 1.</param>
    /// <param name="hasMirrors">Whether its smooth surfaces mirror what rays find.</param>
    /// <param name="hasSeeThrough">Whether there are see-through surfaces in it to find light for.</param>
    public void StartView(Camera camera, TracedScene scene, in Vector4F viewport, int shadows, bool hasMirrors,
        bool hasSeeThrough)
    {
        TakeUsual();
        _traced.WorldFromView.SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        _traced.ClipDepths.SetValue(camera.GetClipDepths());
        _traced.RayScene.SetResource(scene.Structure);
        _traced.RayCopies.SetValue(scene.CopiesAddress);
        _traced.RayMeshes.SetValue(scene.MeshesAddress);
        _traced.RoughestMirror.SetValue(hasMirrors ? RoughestMirror : 0f);
        // How far the surface is, the shares of its light, and what it mirrors.
        var stride = 1 + (uint)((shadows + SharesInUint - 1) / SharesInUint) + (hasMirrors ? 1u : 0u);
        FindLight((uint)MathF.Ceiling(viewport.Z), (uint)MathF.Ceiling(viewport.W), stride,
            hasSeeThrough ? SeeThroughLayers : 0);
    }

    /// <summary>Applies the pass with what the rays found in place of <paramref name="usual"/>, with the values that
    /// one has now. False for a pass that lights nothing: there is none in its place.</summary>
    public bool TryApply(IEffectPass usual)
    {
        if (!_passes.TryGetValue(usual, out var pass))
        {
            return false;
        }

        CopyValues();
        pass.Apply();
        return true;
    }

    /// <summary>Lets go of what the rays found once no frame in flight reads it: none are sent any more.</summary>
    public void LetGoOfLight()
    {
        if (_found is { IsDisposed: false })
        {
            _device.AddToDeferDisposeQueue(_found);
        }

        _found = null;
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            LetGoOfLight();
        }

        base.Dispose(disposeManagedResources);
    }

    // The resources of the usual effect, and which of its values to copy.
    private void TakeUsual()
    {
        // Found anew each time: an effect compiled again may have others.
        _values.Clear();
        foreach (var traced in _traced.Parameters)
        {
            if (_usual.Parameters[traced.Name] is not { } usual ||
                usual.ParameterType == EffectParameterType.UniformBuffer)
            {
                continue;
            }

            if (traced.IsValueType)
            {
                _values.Add((usual, traced));
            }
            else if (_usual.ResourceLinker.GetBoundValues(usual.ParameterDescription) is { } bound)
            {
                _traced.ResourceLinker.SetResource<object>(
                    (EffectData.ResourceParameter)traced.ParameterDescription, bound);
            }
        }
    }

    private void CopyValues()
    {
        foreach (var (from, to) in _values)
        {
            Utilities.CopyMemory(to.Buffer.BackingBuffer.DataPointer + to.Offset,
                from.Buffer.BackingBuffer.DataPointer + from.Offset, Math.Min(from.Size, to.Size));
        }
    }

    // stride: how many numbers are kept of a pixel's surface.
    private void FindLight(uint width, uint height, uint stride, uint seeThroughLayers)
    {
        EnsureFound((ulong)width * height * (1 + seeThroughLayers) * stride * sizeof(uint));
        _traced.Found.SetValue(_found.GetDeviceAddress());
        _traced.SeeThroughLayers.SetValue(seeThroughLayers);
        _traced.FoundSize.SetValue(new Vector2<uint>(width, height));
        _traced.FoundStride.SetValue(stride);

        // A frame in flight may still read it.
        _device.BufferBarrier(_found, PipelineStages.FragmentShader, MemoryAccess.ShaderRead,
            PipelineStages.ComputeShader, MemoryAccess.ShaderWrite);
        CopyValues();
        _traced.RaysFindLightPass.Apply();
        _device.Dispatch((width + GroupPixels - 1) / GroupPixels, (height + GroupPixels - 1) / GroupPixels);
        _device.BufferBarrier(_found, PipelineStages.ComputeShader, MemoryAccess.ShaderWrite,
            PipelineStages.FragmentShader, MemoryAccess.ShaderRead);
    }

    // Kept while it is big enough and not four times as big as it need be: glass that comes into the view and goes
    // makes no new one each time.
    private void EnsureFound(ulong size)
    {
        if (_found is { IsDisposed: false } && _found.TotalSize >= size && _found.TotalSize / 4 <= size)
        {
            return;
        }

        LetGoOfLight();
        _found = Buffer.New(_device, size, BufferUsageFlags.StorageBuffer, BufferMemoryUsage.GpuOnly);
    }
}
