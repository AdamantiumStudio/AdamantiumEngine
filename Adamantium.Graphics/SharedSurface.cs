using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;

namespace Adamantium.Graphics;

/// <summary>A GPU surface shared across processes, APIs or within one logical device.</summary>
public sealed class SharedSurface : Texture
{
    private readonly object _shareLock = new();
    private int _takers;
    private bool _gone;
    private bool _freeWhenLetGo;
    private SharedSurface _producer;
    private ulong _takenFrame;
    private ITexture _copy;
    private SharedSurface[] _others = [];
    private ISharedSurfaceImplementation[] _ring;

    public ISharedSurfaceImplementation Sharing { get; }

    public SharedSurfaceDescriptor Descriptor { get; private set; }

    public ulong ProduceValue => Sharing.ProduceValue;

    public ulong ConsumeValue => Sharing.ConsumeValue;

    public int BufferCount => 1 + _others.Length;

    /// <summary>For the consumer: whether a frame newer than the one it took has been sent to the card.</summary>
    public bool AwaitsFrame => Descriptor != null && Descriptor.Submitted > _takenFrame;

    /// <summary>For the consumer: whether the card has done a frame newer than the one it took. Frames on the CPU are
    /// done once sent.</summary>
    public bool HasFrameDone
    {
        get
        {
            if (Sharing.TakesHostFrames)
            {
                return AwaitsFrame;
            }

            for (var i = 0; i < BufferCount; i++)
            {
                if (SurfaceAt(i).ProduceValue > _takenFrame)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public ITexture FrameCopy => !Sharing.TakesHostFrames ? _copy : _takenFrame > 0 ? this : null;

    /// <summary>One of the surfaces the producer rotates through, each with its own timelines; 0 is this one.</summary>
    public SharedSurface SurfaceAt(int index) => index == 0 ? this : _others[index - 1];

    /// <summary>For the consumer: the newest frame finished in the ring, handed out once; 0 when none is new.</summary>
    public ulong TakeNewFrame() => TakeNewFrame(out _);

    /// <summary>For the producer: waits until the consumer is done with <paramref name="value"/>; false on timeout.</summary>
    public bool WaitConsumed(ulong value, TimeSpan timeout) => Sharing.WaitConsumed(value, timeout);

    /// <summary>For a producer: waits until the card has done frame <paramref name="value"/>, sent into this surface;
    /// false on timeout.</summary>
    public bool WaitProduced(ulong value, TimeSpan timeout) => Sharing.WaitProduced(value, timeout);

    /// <summary>For the consumer: asks for the next frame with nothing copied, the one it awaits not being
    /// done.</summary>
    public void AskFrame() => Descriptor?.Demand.Raise();

    /// <summary>For the consumer: copies the newest frame into <see cref="FrameCopy"/>, gives the ring back.</summary>
    public void CopyNewestFrame(IGraphicsDevice device)
    {
        Descriptor?.Demand.Raise();
        if (Sharing.TakesHostFrames)
        {
            _takenFrame = Math.Max(_takenFrame, Sharing.CopyNewestHostFrame(device));
            return;
        }

        var frame = TakeNewFrame(out var source);
        if (frame == 0)
        {
            return;
        }

        _copy ??= New(device, BuildDescription(Width, Height, Description.Format, YCbCrConversion), "SharedSurface(copy)");
        if (_ring == null)
        {
            _ring = new ISharedSurfaceImplementation[BufferCount];
            for (var i = 0; i < _ring.Length; i++)
            {
                _ring[i] = SurfaceAt(i).Sharing;
            }
        }

        source.Sharing.CopyFrameAndRelease(device, frame, _copy, _ring);
    }

    /// <summary>For a producer with frames on the CPU: writes regions as <paramref name="frame"/>, done on return.</summary>
    public bool WriteRegions(IGraphicsDevice device, IReadOnlyList<TextureRegionUpdate> regions, ulong frame) =>
        Sharing.Write(device, regions, frame);

    /// <summary>Whether the device copies from another API's texture shared through this handle type.</summary>
    public static bool CanCopyFrom(IGraphicsDevice device, SharedHandleType handleType, SurfaceFormat format) =>
        device.SurfaceSharing.CanCopyFrom(handleType, format);

    /// <summary>Whether the device copies from a DMA-BUF of this format, modifier, planes and size.</summary>
    public static bool CanCopyFrom(IGraphicsDevice device, SurfaceFormat format, ulong modifier, int planeCount,
        uint width, uint height) =>
        device.SurfaceSharing.CanCopyFrom(format, modifier, planeCount, width, height);

    /// <summary>Copies regions of another API's texture behind <paramref name="handle"/> in, done on return.</summary>
    public bool CopyFrom(IGraphicsDevice device, IntPtr handle, SharedHandleType handleType, uint width, uint height,
        IReadOnlyList<Rectangle<int>> regions, ulong frame) =>
        Sharing.CopyFrom(device, handle, handleType, width, height, regions, frame);

    /// <summary>Copies regions of a texture shared as a DMA-BUF in, done on return.</summary>
    public bool CopyFrom(IGraphicsDevice device, ReadOnlySpan<DmaBufPlane> planes, ulong modifier, uint width, uint height,
        IReadOnlyList<Rectangle<int>> regions, ulong frame) =>
        Sharing.CopyFrom(device, planes, modifier, width, height, regions, frame);

    /// <summary>In the device's current frame: copies <paramref name="frame"/> in as <paramref name="value"/>.</summary>
    internal void CopyInFrame(IGraphicsDevice device, ITexture frame, ulong givenBack, ulong value) =>
        Sharing.CopyInFrame(device, frame, givenBack, value);

    /// <summary>An exportable surface, or a ring of them; its descriptor carries the OS handles.</summary>
    public static SharedSurface CreateExportable(IGraphicsDevice device, uint width, uint height, SurfaceFormat format,
        SharedHandleType? handleType = null, string name = "SharedSurface(export)", uint bufferCount = 1) =>
        CreateRing(bufferCount,
            () => CreateExportableSingle(device, width, height, format, NoConversion(format), handleType, name));

    /// <summary>An exportable surface of Y'CbCr, sampled as RGB through <paramref name="conversion"/>.</summary>
    public static SharedSurface CreateExportable(IGraphicsDevice device, uint width, uint height,
        YCbCrConversion conversion, SharedHandleType? handleType = null, string name = "SharedSurface(export)",
        uint bufferCount = 1)
    {
        ArgumentNullException.ThrowIfNull(conversion);
        return CreateRing(bufferCount,
            () => CreateExportableSingle(device, width, height, conversion.Format, conversion, handleType, name));
    }

    /// <summary>A surface shared with no handle with a consumer on the same logical device.</summary>
    public static SharedSurface CreateInDevice(IGraphicsDevice device, uint width, uint height, SurfaceFormat format,
        string name = "SharedSurface(device)", uint bufferCount = 1) =>
        CreateRing(bufferCount, () => CreateInDeviceSingle(device, width, height, format, NoConversion(format), name));

    /// <summary>A surface of Y'CbCr shared within the logical device, as decoders give video frames.</summary>
    public static SharedSurface CreateInDevice(IGraphicsDevice device, uint width, uint height,
        YCbCrConversion conversion, string name = "SharedSurface(device)", uint bufferCount = 1)
    {
        ArgumentNullException.ThrowIfNull(conversion);
        return CreateRing(bufferCount,
            () => CreateInDeviceSingle(device, width, height, conversion.Format, conversion, name));
    }

    /// <summary>Whether the device exports surfaces through handles of this type, the platform's by default.</summary>
    public static bool CanExport(IGraphicsDevice device, SharedHandleType? handleType = null) =>
        device.SurfaceSharing.CanExport(handleType);

    /// <summary>Whether the device imports surfaces shared through handles of this type, the platform's by default.</summary>
    public static bool CanImport(IGraphicsDevice device, SharedHandleType? handleType = null) =>
        device.SurfaceSharing.CanImport(handleType);

    /// <summary>Imports a producer's surface zero-copy; one of the same logical device is taken as it is.</summary>
    public static SharedSurface Import(IGraphicsDevice device, SharedSurfaceDescriptor descriptor,
        string name = "SharedSurface(import)")
    {
        if (descriptor.DeviceSurface != null)
        {
            return TakeFromDevice(device, descriptor);
        }

        var surface = ImportSingle(device, descriptor, name);
        if (descriptor.HandleType != SharedHandleType.HostMemory && descriptor.Others is { Length: > 0 } others)
        {
            surface._others = new SharedSurface[others.Length];
            try
            {
                for (var i = 0; i < others.Length; i++)
                {
                    surface._others[i] = ImportSingle(device, others[i], name);
                }
            }
            catch
            {
                surface.Dispose();
                throw;
            }
        }

        return surface;
    }

    private SharedSurface(IGraphicsDevice device, TextureDescription description, ISharedSurfaceImplementation sharing,
        string name)
        : base(device, description, sharing.CreateImage, name)
    {
        Sharing = sharing;
    }

    private SharedSurface(IGraphicsDevice device, SharedSurface producer, ISharedSurfaceImplementation sharing)
        : base(device,
            BuildDescription(producer.Width, producer.Height, producer.Description.Format, producer.YCbCrConversion),
            TextureUsage.Sampled, sharing.CreateImage, producer.Name)
    {
        Sharing = sharing;
        Descriptor = producer.Descriptor;
        _producer = producer;
    }

    private ulong TakeNewFrame(out SharedSurface source)
    {
        source = null;
        var newest = 0ul;
        for (var i = 0; i < BufferCount; i++)
        {
            var surface = SurfaceAt(i);
            var produced = surface.ProduceValue;
            if (produced > newest)
            {
                newest = produced;
                source = surface;
            }
        }

        if (newest <= _takenFrame)
        {
            source = null;
            return 0;
        }

        _takenFrame = newest;
        return newest;
    }

    private static SharedSurface Take(IGraphicsDevice device, SharedSurface producer)
    {
        lock (producer._shareLock)
        {
            if (producer._gone)
            {
                throw new NotSupportedException("The surface is disposed; it is not taken again.");
            }

            producer._takers++;
        }

        ISharedSurfaceImplementation sharing = null;
        try
        {
            sharing = producer.Sharing.Take(device);
            return new SharedSurface(device, producer, sharing);
        }
        catch
        {
            sharing?.Dispose();
            producer.LetGo();
            throw;
        }
    }

    private void LetGo()
    {
        bool free;
        lock (_shareLock)
        {
            _takers--;
            free = _takers == 0 && _freeWhenLetGo;
        }

        if (free)
        {
            Free(true);
        }
    }

    private static YCbCrConversion NoConversion(SurfaceFormat format) => format.PlaneCount > 1
        ? throw new ArgumentException(
            $"A surface of {format} is sampled through a Y'CbCr conversion; make it with one.", nameof(format))
        : null;

    private static SharedSurface CreateRing(uint bufferCount, Func<SharedSurface> createSingle)
    {
        var surface = createSingle();
        if (bufferCount <= 1) return surface;

        surface._others = new SharedSurface[bufferCount - 1];
        var others = new SharedSurfaceDescriptor[bufferCount - 1];
        try
        {
            for (var i = 0; i < others.Length; i++)
            {
                surface._others[i] = createSingle();
                others[i] = surface._others[i].Descriptor;
            }
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        surface.Descriptor.Others = others;
        surface.Descriptor.BufferCount = bufferCount;
        return surface;
    }

    private static SharedSurface CreateInDeviceSingle(IGraphicsDevice device, uint width, uint height,
        SurfaceFormat format, YCbCrConversion conversion, string name)
    {
        var surface = Open(device, BuildDescription(width, height, format, conversion),
            device.SurfaceSharing.CreateInDevice(), name, Describe(width, height, format, conversion));
        surface.Descriptor.DeviceSurface = surface;
        return surface;
    }

    private static SharedSurface CreateExportableSingle(IGraphicsDevice device, uint width, uint height,
        SurfaceFormat format, YCbCrConversion conversion, SharedHandleType? handleType, string name) =>
        Open(device, BuildDescription(width, height, format, conversion),
            device.SurfaceSharing.CreateExportable(handleType), name, Describe(width, height, format, conversion));

    private static SharedSurfaceDescriptor Describe(uint width, uint height, SurfaceFormat format,
        YCbCrConversion conversion)
    {
        var descriptor = new SharedSurfaceDescriptor
        {
            Width = width,
            Height = height,
            Format = format,
            BufferCount = 1
        };
        if (conversion != null)
        {
            descriptor.YCbCrMatrix = conversion.Matrix;
            descriptor.YCbCrRange = conversion.Range;
        }

        return descriptor;
    }

    private static SharedSurface Open(IGraphicsDevice device, TextureDescription description,
        ISharedSurfaceImplementation sharing, string name, SharedSurfaceDescriptor descriptor)
    {
        SharedSurface surface;
        try
        {
            surface = new SharedSurface(device, description, sharing, name);
        }
        catch
        {
            sharing.Dispose();
            throw;
        }

        try
        {
            sharing.Open(descriptor);
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        surface.Descriptor = descriptor;
        return surface;
    }

    private static SharedSurface TakeFromDevice(IGraphicsDevice device, SharedSurfaceDescriptor descriptor)
    {
        if (descriptor.DeviceSurface is not SharedSurface producer)
        {
            throw new NotSupportedException("The surface was made on another logical device; a surface shared across " +
                                            "devices goes through handles (CreateExportable).");
        }

        var surface = Take(device, producer);
        if (producer._others.Length > 0)
        {
            surface._others = new SharedSurface[producer._others.Length];
            try
            {
                for (var i = 0; i < producer._others.Length; i++)
                {
                    surface._others[i] = Take(device, producer._others[i]);
                }
            }
            catch
            {
                surface.Dispose();
                throw;
            }
        }

        return surface;
    }

    private static SharedSurface ImportSingle(IGraphicsDevice device, SharedSurfaceDescriptor descriptor, string name)
    {
        var hostMemory = descriptor.HandleType == SharedHandleType.HostMemory;
        if (hostMemory && descriptor.Format.PlaneCount > 1)
        {
            throw new NotSupportedException($"Frames of {descriptor.Format} are not shared through memory of the process.");
        }

        var conversion = hostMemory ? null : descriptor.YCbCrConversion;
        return Open(device, BuildDescription(descriptor.Width, descriptor.Height, descriptor.Format, conversion),
            device.SurfaceSharing.Import(descriptor), name, descriptor);
    }

    private static TextureDescription BuildDescription(uint width, uint height, SurfaceFormat format,
        YCbCrConversion conversion) => new()
    {
        YCbCrConversion = conversion,
        Dimension = TextureDimension.Texture2D,
        Width = width,
        Height = height,
        Depth = 1,
        ArrayLayers = 1,
        MipLevels = 1,
        Format = format,
        Samples = MSAALevel.None,
        Usage = TextureUsage.Sampled | TextureUsage.CopyDestination | TextureUsage.CopySource,
        SharingMode = TextureSharing.Exclusive,
        ImageTiling = TextureTiling.Optimal,
        InitialLayout = TextureLayout.Undefined,
        DesiredImageLayout = TextureLayout.ShaderRead,
        ImageAspect = TextureAspects.Color
    };

    protected override void Dispose(bool disposeManaged)
    {
        lock (_shareLock)
        {
            _gone = true;
            if (_takers > 0)
            {
                _freeWhenLetGo = true;
                return;
            }
        }

        Free(disposeManaged);
    }

    private void Free(bool disposeManaged)
    {
        foreach (var other in _others)
        {
            other?.Dispose();
        }

        _others = [];
        _copy?.Dispose();
        _copy = null;
        Sharing?.Dispose();
        base.Dispose(disposeManaged);
        var producer = _producer;
        _producer = null;
        producer?.LetGo();
    }
}
