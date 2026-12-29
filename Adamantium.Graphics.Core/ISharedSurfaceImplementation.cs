using System;
using System.Collections.Generic;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Core;

/// <summary>A back end's side of one shared surface: its image, the timelines its frames pass on.</summary>
public interface ISharedSurfaceImplementation : IDisposable
{
    ulong ProduceValue { get; }

    ulong ConsumeValue { get; }

    bool TakesHostFrames { get; }

    /// <summary>Makes the image of <paramref name="surface"/>, as the texture's constructor asks.</summary>
    ITextureImplementation CreateImage(ITexture surface);

    /// <summary>Readies the surface once its image is made; its exported handles go into the descriptor.</summary>
    void Open(SharedSurfaceDescriptor descriptor);

    /// <summary>The side of a consumer on <paramref name="device"/>, of the same logical device.</summary>
    ISharedSurfaceImplementation Take(IGraphicsDevice device);

    /// <summary>Waits until the consumer has finished with frame <paramref name="value"/>; false on timeout.</summary>
    bool WaitConsumed(ulong value, TimeSpan timeout);

    /// <summary>Waits until frame <paramref name="value"/> is in the surface, the card done with it; false on timeout.
    /// </summary>
    bool WaitProduced(ulong value, TimeSpan timeout);

    /// <summary>Copies the newest frame in memory of the process in; gives that frame, 0 when none is new.</summary>
    ulong CopyNewestHostFrame(IGraphicsDevice device);

    /// <summary>Copies frame <paramref name="frame"/> into <paramref name="copy"/>, then gives the ring back.</summary>
    void CopyFrameAndRelease(IGraphicsDevice device, ulong frame, ITexture copy,
        IReadOnlyList<ISharedSurfaceImplementation> ring);

    /// <summary>In the current frame: copies <paramref name="frame"/> in as <paramref name="value"/>.</summary>
    void CopyInFrame(IGraphicsDevice device, ITexture frame, ulong givenBack, ulong value);

    /// <summary>Writes <paramref name="regions"/> as frame <paramref name="frame"/>; false when none.</summary>
    bool Write(IGraphicsDevice device, IReadOnlyList<TextureRegionUpdate> regions, ulong frame);

    /// <summary>Copies regions of another API's texture behind <paramref name="handle"/> in.</summary>
    bool CopyFrom(IGraphicsDevice device, IntPtr handle, SharedHandleType handleType, uint width, uint height,
        IReadOnlyList<Rectangle<int>> regions, ulong frame);

    /// <summary>Copies regions of a texture shared as a DMA-BUF in.</summary>
    bool CopyFrom(IGraphicsDevice device, ReadOnlySpan<DmaBufPlane> planes, ulong modifier, uint width, uint height,
        IReadOnlyList<Rectangle<int>> regions, ulong frame);
}
