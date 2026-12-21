using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The rendering set aside as another begins - its targets, depth, samples, level, target origin, viewports and scissors - given back as that one ends, and the targets of the one begun; reused frame after frame.</summary>
internal sealed class SetAsideRendering
{
    private readonly List<IRenderTarget[]> colorsByCount = [];

    public IRenderTarget[] Targets { get; set; }

    public IDepthStencilBuffer Depth { get; set; }

    public MSAALevel Samples { get; set; }

    public bool PassWasOpen { get; set; }

    public ITexture LevelTexture { get; set; }

    public uint Level { get; set; }

    public IRenderTarget[] Colors { get; private set; } = [];

    public NativePoint Origin { get; set; }

    public Viewport<float>[] Viewports { get; private set; } = [];

    public Rectangle<int>[] Scissors { get; private set; } = [];

    /// <summary>Copies the viewports and scissors set now into arrays of its own, made anew only as their count changes.</summary>
    public void SaveClip(ReadOnlySpan<Viewport<float>> viewports, ReadOnlySpan<Rectangle<int>> scissors)
    {
        if (Viewports.Length != viewports.Length)
        {
            Viewports = new Viewport<float>[viewports.Length];
        }

        if (Scissors.Length != scissors.Length)
        {
            Scissors = new Rectangle<int>[scissors.Length];
        }

        viewports.CopyTo(Viewports);
        scissors.CopyTo(Scissors);
    }

    /// <summary>Holds <paramref name="colors"/> in an array of their count made once, the targets of the rendering begun.</summary>
    public IRenderTarget[] HoldColors(ReadOnlySpan<IRenderTarget> colors)
    {
        while (colorsByCount.Count <= colors.Length)
        {
            colorsByCount.Add(new IRenderTarget[colorsByCount.Count]);
        }

        Colors = colorsByCount[colors.Length];
        colors.CopyTo(Colors);
        return Colors;
    }

    /// <summary>Lets go of the targets and textures it held.</summary>
    public void LetGo()
    {
        Targets = null;
        Depth = null;
        LevelTexture = null;
        Array.Clear(Colors);
        Colors = [];
    }
}
