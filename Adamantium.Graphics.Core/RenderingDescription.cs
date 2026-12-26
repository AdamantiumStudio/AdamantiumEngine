using System;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Core;

/// <summary>What one rendering draws into - color targets, or every layer of one level of a texture - how each target begins it (Load, the default, keeps what it holds) and the region of the surface it holds at <see cref="TargetOrigin"/>; made on the stack for each call, nothing stored.</summary>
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

    /// <summary>Throws unless its targets can be drawn into together.</summary>
    public readonly void Check()
    {
        if (Texture == null && Colors.IsEmpty)
        {
            throw new ArgumentException("A rendering draws into color targets or into a level of a texture.");
        }

        if (Texture != null && (!Colors.IsEmpty || Depth != null))
        {
            throw new ArgumentException("A rendering into a level of a texture takes no color targets and no depth.");
        }

        if (Texture == null && Level != 0)
        {
            throw new ArgumentException("A level is drawn into only with the texture it is a level of.");
        }

        foreach (var color in Colors)
        {
            if (color == null)
            {
                throw new ArgumentException("A rendering's color targets are none of them null.");
            }

            if (color.Width < Colors[0].Width || color.Height < Colors[0].Height ||
                color.MSAALevel != Colors[0].MSAALevel)
            {
                throw new ArgumentException(
                    "A rendering's color targets have the first one's count of samples and are no smaller than it.");
            }
        }

        if (Depth != null && !Colors.IsEmpty && (Depth.Width < Colors[0].Width || Depth.Height < Colors[0].Height))
        {
            throw new ArgumentException("A rendering's depth buffer is no smaller than its first color target.");
        }

        if (Texture != null)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(Level, Math.Max(1u, Texture.Description.MipLevels));
        }
    }
}
