using System;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Core;

/// <summary>What one rendering draws into - color targets, or every layer of one level of a texture - how each target begins it (Load, the default, keeps what it holds) and the region of the surface it holds at <see cref="TargetOrigin"/>; made on the stack for each call, nothing kept.</summary>
public ref struct RenderingDescription
{
    public ReadOnlySpan<IRenderTarget> Colors { get; set; }

    public LoadAction ColorLoad { get; set; }

    public Color ClearColor { get; set; }

    public IDepthStencilBuffer Depth { get; set; }

    public LoadAction DepthLoad { get; set; }

    public float ClearDepth { get; set; }

    public uint ClearStencil { get; set; }

    public ITexture Texture { get; set; }

    public uint Level { get; set; }

    public NativePoint TargetOrigin { get; set; }
}
