using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Adamantium.Graphics.Core;
using Adamantium.WebGpu;
using Serilog;

namespace Adamantium.Graphics.WebGpu;

/// <summary>Makes main devices of the device the browser gave, and asks for another once that one is lost.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuDeviceFactory : IGraphicsDeviceFactory
{
    private static readonly GpuFeatureName[] Features =
    [
        GpuFeatureName.Depth32FloatStencil8, GpuFeatureName.TextureCompressionBc,
        GpuFeatureName.TextureCompressionBcSliced3D, GpuFeatureName.TextureCompressionEtc2,
        GpuFeatureName.TextureCompressionAstc, GpuFeatureName.TextureCompressionUnaligned,
        GpuFeatureName.TextureFormatsTier1, GpuFeatureName.Float32Filterable, GpuFeatureName.Float32Blendable,
        GpuFeatureName.Rg11B10UfloatRenderable, GpuFeatureName.IndirectFirstInstance
    ];

    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(30);

    private readonly List<WebGpuMainGraphicsDevice> _made = [];
    private Task _opening;
    private Gpu _gpu;
    private GpuDevice _device;

    /// <summary>Ends once the browser has given a device; fails where it has none.</summary>
    public Task OpenAsync()
    {
        // One that failed is tried again: a browser may refuse for a while.
        if (_opening is null or { IsFaulted: true } or { IsCanceled: true })
        {
            _opening = OpenFirstDeviceAsync();
        }

        return _opening;
    }

    public IMainGraphicsDevice CreateMainDevice(GraphicsSettings settings, string name, bool enableDebug)
    {
        var device = _device ?? throw new GraphicsEngineException(_gpu == null
            ? "A browser gives its graphics card later: wait for OpenAsync() first."
            : "The browser gave no device since it lost one.");
        var made = new WebGpuMainGraphicsDevice(_gpu, device, settings);
        _made.Add(made);
        made.Disposed += (_, _) =>
        {
            _made.Remove(made);
            DisposeUnused(device);
        };
        return made;
    }

    private static async Task<GpuDevice> RequestDeviceAsync(GpuAdapter adapter)
    {
        var limits = adapter.Limits;
        var device = await adapter.RequestDeviceAsync(new GpuDeviceDescriptor
        {
            RequiredFeatures = Features.Where(adapter.Features.Contains).ToArray(),
            RequiredLimits = new Dictionary<string, ulong>
            {
                ["maxBufferSize"] = limits.MaxBufferSize,
                ["maxStorageBufferBindingSize"] = limits.MaxStorageBufferBindingSize,
                ["maxTextureDimension2D"] = limits.MaxTextureDimension2D,
                ["maxTextureArrayLayers"] = limits.MaxTextureArrayLayers
            }
        });
        device.UncapturedError += error => Log.Logger.Error($"WebGPU: {error.Message}");
        return device;
    }

    private async Task OpenFirstDeviceAsync()
    {
        _gpu ??= await Gpu.OpenAsync() ?? throw new NotSupportedException("This browser has no WebGPU.");
        await OpenDeviceAsync();
    }

    private async Task OpenDeviceAsync()
    {
        using var adapter = await _gpu.RequestAdapterAsync() ??
                            throw new NotSupportedException("This browser has no graphics card for WebGPU.");
        _device = await RequestDeviceAsync(adapter);
        _ = ReplaceOnceLostAsync(_device);
    }

    private async Task ReplaceOnceLostAsync(GpuDevice device)
    {
        string reason;
        using (var lost = await device.Lost)
        {
            reason = $" {lost.Reason}: {lost.Message}";
        }

        _device = null;
        await OpenAnotherDeviceAsync();

        // Told only now: whoever hears it makes a new main device at once, and it is to be made of the new one.
        foreach (var made in _made.Where(made => ReferenceEquals(made.Device, device)).ToArray())
        {
            try
            {
                made.ReportLost(reason);
            }
            catch (Exception error)
            {
                Log.Logger.Error(error, "The loss of the device was not taken well");
            }
        }

        DisposeUnused(device);
    }

    private async Task OpenAnotherDeviceAsync()
    {
        // A browser whose GPU process has just ended may refuse for a while.
        var pause = TimeSpan.FromMilliseconds(100);
        while (true)
        {
            try
            {
                await OpenDeviceAsync();
                return;
            }
            catch (Exception error)
            {
                Log.Logger.Warning(error, "WebGPU gave no new device after the lost one; asked again in {Pause}", pause);
            }

            await Task.Delay(pause);
            pause = pause * 2 < LongestPause ? pause * 2 : LongestPause;
        }
    }

    private void DisposeUnused(GpuDevice device)
    {
        if (!ReferenceEquals(device, _device) && !_made.Exists(made => ReferenceEquals(made.Device, device)))
        {
            device.Dispose();
        }
    }
}
