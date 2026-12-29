using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;

namespace Adamantium.Graphics;

/// <summary>The side of a surface whose frames come through memory of the process, the same on every back end: an image of
/// the device's own, each new frame copied into it. The counters in that memory stand for its timelines.</summary>
internal sealed class HostMemorySurfaceImplementation(IGraphicsDevice device, ImportedFrameRings rings)
    : ISharedSurfaceImplementation
{
    private ITexture _surface;
    private HostFrameImport _frames;

    public ulong ProduceValue => 0;

    public ulong ConsumeValue => 0;

    public bool TakesHostFrames => true;

    public ITextureImplementation CreateImage(ITexture surface)
    {
        _surface = surface;
        var image = device.CreateTextureImplementation(surface);
        try
        {
            image.Create();
        }
        catch
        {
            image.Dispose();
            throw;
        }

        return image;
    }

    public void Open(SharedSurfaceDescriptor descriptor) => _frames = new HostFrameImport(device, rings, descriptor);

    public ulong CopyNewestHostFrame(IGraphicsDevice copier) => _frames.CopyNewestInto(copier, _surface);

    public bool WaitConsumed(ulong value, TimeSpan timeout) => true;

    public bool WaitProduced(ulong value, TimeSpan timeout) => true;

    public ISharedSurfaceImplementation Take(IGraphicsDevice taker) => throw OnlyShown();

    public void CopyFrameAndRelease(IGraphicsDevice copier, ulong frame, ITexture copy,
        IReadOnlyList<ISharedSurfaceImplementation> ring) => throw OnlyShown();

    public void CopyInFrame(IGraphicsDevice copier, ITexture frame, ulong givenBack, ulong value) => throw OnlyShown();

    public bool Write(IGraphicsDevice writer, IReadOnlyList<TextureRegionUpdate> regions, ulong frame) =>
        throw OnlyShown();

    public bool CopyFrom(IGraphicsDevice copier, IntPtr handle, SharedHandleType handleType, uint width, uint height,
        IReadOnlyList<Rectangle<int>> regions, ulong frame) => throw OnlyShown();

    public bool CopyFrom(IGraphicsDevice copier, ReadOnlySpan<DmaBufPlane> planes, ulong modifier, uint width,
        uint height, IReadOnlyList<Rectangle<int>> regions, ulong frame) => throw OnlyShown();

    public void Dispose() => _frames?.Dispose();

    private static NotSupportedException OnlyShown() =>
        new("A surface whose frames come through memory of the process only shows them; its producer makes them.");
}
