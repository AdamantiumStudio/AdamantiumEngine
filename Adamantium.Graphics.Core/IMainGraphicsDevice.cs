using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core.EffectsFramework;

namespace Adamantium.Graphics.Core;

/// <summary>The device of one graphics card: owns the render devices made on it and what they share.</summary>
public interface IMainGraphicsDevice : IDisposable
{
    GraphicsSettings Settings { get; }

    DescriptorModel DescriptorModel { get; }

    GraphicsAdapter GraphicsAdapter { get; }

    IGraphicsDevice ResourceLoaderDevice { get; }

    ShaderHotReload ShaderHotReload { get; }

    IDescriptorManager DescriptorManager { get; }

    IEffectPassShaderCache EffectPassShaders { get; }

    IReadOnlyList<IGraphicsDevice> GraphicsDevices { get; }

    ulong MemoryBlockBytes { get; }

    long ImageBytes { get; }

    long StagingBytes { get; }

    bool IsTessellationEnabled { get; }

    bool IsDepthClampEnabled { get; }

    bool IsDepthBiasClampEnabled { get; }

    bool IsFillModeNonSolidEnabled { get; }

    bool IsMultiDrawIndirectEnabled { get; }

    uint MaxDrawIndirectCount { get; }

    bool IsMeshShaderEnabled { get; }

    bool IsTaskShaderEnabled { get; }

    /// <summary>Whether shaders may trace rays through a <see cref="RayTracingScene"/>.</summary>
    bool IsRayTracingEnabled { get; }

    bool IsLost { get; }

    /// <summary>Raised once, on whichever thread first finds the device lost.</summary>
    event Action Lost;

    /// <summary>Raised as disposing starts.</summary>
    event EventHandler Disposing;

    event Action FrameFinished;

    /// <summary>Hands a GPU resource over for disposal once no submitted work can still reference it.</summary>
    void RetireResource(IDisposable resource);

    /// <summary>Disposes what was retired and no frame can read any more.</summary>
    void ReleaseRetired();

    /// <summary>Disposes all that was retired without waiting for frames; the device is idle by then.</summary>
    void FlushRetiredAfterIdle();

    /// <summary>Adds the render devices made on this device to <paramref name="into"/>, as they are now.</summary>
    void CollectDevices(List<IGraphicsDevice> into);

    /// <summary>Makes a render device on this graphics card, for one window or offscreen view.</summary>
    IGraphicsDevice CreateRenderDevice();

    /// <summary>Takes <paramref name="device"/>, a render device made on this one, off it and disposes it; any other
    /// device, or null, is left as it is.</summary>
    void RemoveDevice(IGraphicsDevice device);

    /// <summary>Disposes the render device <paramref name="deviceId"/> names and makes a new one instead.</summary>
    IGraphicsDevice UpdateDevice(Guid deviceId);

    /// <summary>Waits until the device has finished all its work.</summary>
    void WaitIdle();

    /// <summary>Takes the device as lost, as when the GPU drops it: raises <see cref="Lost"/> once.</summary>
    void ReportLost();

    /// <summary>For tests: the next <paramref name="allocations"/> of GPU memory after <paramref name="after"/> are
    /// refused.</summary>
    void RefuseMemory(int allocations, int after = 0);

    void OnFrameFinished();
}
