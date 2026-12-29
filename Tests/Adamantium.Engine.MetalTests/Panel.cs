using Adamantium.Graphics.Core;

namespace Adamantium.Engine.MetalTests;

/// <summary>A consumer that keeps the surface it was given, for a test to take.</summary>
internal sealed class Panel : ISharedSurfaceConsumer
{
    public SharedSurfaceDescriptor Bound { get; private set; }

    public void Bind(SharedSurfaceDescriptor descriptor) => Bound = descriptor;

    public void Unbind(SharedSurfaceDescriptor descriptor) => Bound = null;

    public void NoteFrameSubmitted()
    {
    }

    public void AskFrame()
    {
    }
}
