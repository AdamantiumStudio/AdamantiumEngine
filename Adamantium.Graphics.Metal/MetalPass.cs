using System;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>What a rendering is begun with: its targets and what becomes of them. Kept and filled anew for each, so that
/// a frame's renderings make no garbage.</summary>
internal sealed class MetalPass : IDisposable
{
    private const int MostColors = 8;

    private readonly RenderPassDescriptor _descriptor = new();
    private readonly RenderPassColorAttachmentDescriptor[] _colors = new RenderPassColorAttachmentDescriptor[MostColors];
    private readonly RenderPassDepthAttachmentDescriptor _depth;
    private readonly RenderPassStencilAttachmentDescriptor _stencil;

    public MetalPass()
    {
        using var pool = AutoreleasePool.Create();
        using var colors = _descriptor.ColorAttachments;
        for (var i = 0; i < _colors.Length; i++)
        {
            _colors[i] = colors[(ulong)i];
            _colors[i].Retain();
        }

        _depth = _descriptor.DepthAttachment;
        _depth.Retain();
        _stencil = _descriptor.StencilAttachment;
        _stencil.Retain();
    }

    /// <summary>Draws into <paramref name="level"/> of <paramref name="target"/> as the color of number
    /// <paramref name="index"/>.</summary>
    public void SetColor(int index, MetalTexture target, MetalLoadAction load, ClearColor clear, uint level = 0)
    {
        var color = _colors[index];
        color.Texture = target;
        color.Level = level;
        color.LoadAction = load;
        color.ClearColor = clear;
        color.StoreAction = StoreAction.Store;
    }

    /// <summary>Resolves the color of number <paramref name="index"/> into <paramref name="target"/> as the rendering
    /// ends; its samples stay.</summary>
    public void ResolveColor(int index, MetalTexture target)
    {
        _colors[index].ResolveTexture = target;
        _colors[index].StoreAction = StoreAction.StoreAndMultisampleResolve;
    }

    public void SetDepth(MetalTexture target, MetalLoadAction load, float clear)
    {
        _depth.Texture = target;
        _depth.LoadAction = load;
        _depth.ClearDepth = clear;
        _depth.StoreAction = StoreAction.Store;
    }

    /// <summary>Resolves the depth into <paramref name="target"/> as the rendering ends; its samples stay.</summary>
    public void ResolveDepth(MetalTexture target)
    {
        _depth.ResolveTexture = target;
        _depth.DepthResolveFilter = MultisampleDepthResolveFilter.Sample0;
        _depth.StoreAction = StoreAction.StoreAndMultisampleResolve;
    }

    public void SetStencil(MetalTexture target, MetalLoadAction load, uint clear)
    {
        _stencil.Texture = target;
        _stencil.LoadAction = load;
        _stencil.ClearStencil = clear;
        _stencil.StoreAction = StoreAction.Store;
    }

    /// <summary>Begins the rendering over <paramref name="width"/> by <paramref name="height"/> pixels of
    /// <paramref name="layers"/> layers, 0 for targets without them, and lets go of the targets.</summary>
    public RenderCommandEncoder Open(MetalCommands commands, uint width, uint height, uint layers = 0)
    {
        // Targets larger than the first are drawn into in its corner alone.
        _descriptor.RenderTargetWidth = width;
        _descriptor.RenderTargetHeight = height;
        _descriptor.RenderTargetArrayLength = layers;
        var rendering = commands.OpenRendering(_descriptor);
        LetGo();
        return rendering;
    }

    /// <summary>Forgets the targets taken, which would be the next rendering's too.</summary>
    public void LetGo()
    {
        foreach (var color in _colors)
        {
            color.Texture = null;
            color.ResolveTexture = null;
        }

        _depth.Texture = null;
        _depth.ResolveTexture = null;
        _stencil.Texture = null;
    }

    public void Dispose()
    {
        foreach (var color in _colors)
        {
            color.Dispose();
        }

        _depth.Dispose();
        _stencil.Dispose();
        _descriptor.Dispose();
    }
}
