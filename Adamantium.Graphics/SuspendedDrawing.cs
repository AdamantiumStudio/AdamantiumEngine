using System;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;

namespace Adamantium.Graphics;

/// <summary>What the device drew with as drawing into a texture began, given back as it ends, and the target drawn into; reused frame after frame.</summary>
internal sealed class SuspendedDrawing
{
    public IRenderTarget[] Targets { get; set; }

    public IDepthStencilBuffer Depth { get; set; }

    public Color Clear { get; set; }

    public MSAALevel Samples { get; set; }

    public NativePoint Origin { get; set; }

    public Viewport<float>[] Viewports { get; private set; } = [];

    public Rectangle<int>[] Scissors { get; private set; } = [];

    public bool PassWasOpen { get; set; }

    public ITexture LevelTexture { get; set; }

    public uint Level { get; set; }

    public IRenderTarget[] Own { get; } = new IRenderTarget[1];

    /// <summary>Copies the viewports and scissors set now into arrays of its own.</summary>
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

    /// <summary>Lets go of the targets and textures it held.</summary>
    public void LetGo()
    {
        Targets = null;
        Depth = null;
        LevelTexture = null;
        Own[0] = null;
    }
}
