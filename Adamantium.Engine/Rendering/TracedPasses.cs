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

/// <summary>The lit passes with shadows, each in place of the usual one of its name, and the pass that finds the
/// shadows by rays ahead of them. What they share with the usual effect that one alone is given, and hands on.
/// </summary>
internal sealed class TracedPasses : DisposableObject
{
    /// <summary>As many lights of a view as cast shadows in it at once, drawn by the lit passes.</summary>
    public const int MostShadows = 32;

    // As the shader's groups are, across and down.
    private const uint GroupPixels = 8;
    private const int SharesInUint = 4;

    private readonly IGraphicsDevice _device;
    private readonly ForwardPlusEffect _usual;
    private readonly TracedForwardPlusEffect _traced;
    private readonly Dictionary<IEffectPass, IEffectPass> _passes = [];
    // The values both effects have: the usual one's, then its own.
    private readonly List<(EffectParameter Usual, EffectParameter Traced)> _values = [];
    // Of every pixel of the view, how far the surface is and how much of each light comes to it.
    private IBuffer _shadows;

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
                if (pass != _traced.ShadowsFindPass)
                {
                    _passes.Add(usual.Techniques[technique.Name].Passes[pass.Name], pass);
                }
            }
        }
    }

    /// <summary>Takes the view the usual passes were given last and finds its shadows. Outside rendering.</summary>
    /// <param name="camera">The camera the view is seen by.</param>
    /// <param name="scene">What its rays meet, built.</param>
    /// <param name="viewport">Where on the target the view is.</param>
    /// <param name="shadows">How many of its lights cast shadows, numbered from 1.</param>
    public void StartView(Camera camera, TracedScene scene, in Vector4F viewport, int shadows)
    {
        TakeUsual();
        _traced.WorldFromView.SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        _traced.ClipDepths.SetValue(camera.GetClipDepths());
        _traced.RayScene.SetResource(scene.Structure);
        _traced.RayCopies.SetValue(scene.CopiesAddress);
        _traced.RayMeshes.SetValue(scene.MeshesAddress);
        FindShadows((uint)MathF.Ceiling(viewport.Z), (uint)MathF.Ceiling(viewport.W), shadows);
    }

    /// <summary>Applies the pass with shadows in place of <paramref name="usual"/>, with the values that one has now.
    /// False for a pass that lights nothing: there is none in its place.</summary>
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

    /// <summary>Lets go of the shadows found once no frame in flight reads them: none are cast any more.</summary>
    public void LetGoOfShadows()
    {
        if (_shadows is { IsDisposed: false })
        {
            _device.AddToDeferDisposeQueue(_shadows);
        }

        _shadows = null;
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            LetGoOfShadows();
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

    private void FindShadows(uint width, uint height, int shadows)
    {
        // How far the surface is, then the shares.
        var stride = 1 + (uint)((shadows + SharesInUint - 1) / SharesInUint);
        EnsureShadows((ulong)width * height * stride * sizeof(uint));
        _traced.Shadows.SetValue(_shadows.GetDeviceAddress());
        _traced.ShadowSize.SetValue(new Vector2<uint>(width, height));
        _traced.ShadowStride.SetValue(stride);

        // A frame in flight may still read them.
        _device.BufferBarrier(_shadows, PipelineStages.FragmentShader, MemoryAccess.ShaderRead,
            PipelineStages.ComputeShader, MemoryAccess.ShaderWrite);
        CopyValues();
        _traced.ShadowsFindPass.Apply();
        _device.Dispatch((width + GroupPixels - 1) / GroupPixels, (height + GroupPixels - 1) / GroupPixels);
        _device.BufferBarrier(_shadows, PipelineStages.ComputeShader, MemoryAccess.ShaderWrite,
            PipelineStages.FragmentShader, MemoryAccess.ShaderRead);
    }

    // Kept while it is big enough and not twice as big as it need be.
    private void EnsureShadows(ulong size)
    {
        if (_shadows is { IsDisposed: false } && _shadows.TotalSize >= size && _shadows.TotalSize / 2 <= size)
        {
            return;
        }

        LetGoOfShadows();
        _shadows = Buffer.New(_device, size, BufferUsageFlags.StorageBuffer, BufferMemoryUsage.GpuOnly);
    }
}
