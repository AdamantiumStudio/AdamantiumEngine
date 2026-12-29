using System;
using Adamantium.Graphics.Effects;

namespace Adamantium.Graphics.Metal;

/// <summary>What one frame records into and uploads from; taken again once the card has drawn it.</summary>
internal sealed class MetalFrame(MetalCommands commands, DynamicBufferPool pages) : IDisposable
{
    public MetalCommands Commands { get; } = commands;

    public DynamicBufferPool Pages { get; } = pages;

    public void Dispose()
    {
        Commands.Dispose();
        Pages.Dispose();
    }
}
