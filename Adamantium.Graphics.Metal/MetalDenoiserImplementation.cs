using System;
using System.Threading;
using Adamantium.Graphics.Core;
using Adamantium.Metal;
using QuantumBinding.Utils;
using Serilog;

namespace Adamantium.Graphics.Metal;

/// <summary>MetalFX's denoising scaler, made aside from the frames.</summary>
internal sealed class MetalDenoiserImplementation : IDenoiserImplementation
{
    private readonly Lock _sync = new();
    private readonly MetalGraphicsDevice _device;
    // Null while it is being made, and where MetalFX has made none.
    private TemporalDenoisedScaler _scaler;
    private bool _isDisposed;

    public MetalDenoiserImplementation(MetalGraphicsDevice device, DenoiserDescription description)
    {
        _device = device;
        device.MainDevice.RunInBackground(() => Make(description));
    }

    public bool IsReady
    {
        get
        {
            lock (_sync)
            {
                return _scaler != null;
            }
        }
    }

    public void Denoise(in DenoiserInputs inputs, ITexture output)
    {
        if (!IsReady)
        {
            throw new InvalidOperationException("The denoiser is not made yet; IsReady says so.");
        }

        _scaler.ColorTexture = inputs.Light.Metal.Image;
        _scaler.ExposureTexture = inputs.Exposure.Metal.Image;
        _scaler.DepthTexture = inputs.Depth.Metal.Image;
        _scaler.MotionTexture = inputs.Motion.Metal.Image;
        _scaler.DiffuseAlbedoTexture = inputs.DiffuseAlbedo.Metal.Image;
        _scaler.SpecularAlbedoTexture = inputs.SpecularAlbedo.Metal.Image;
        _scaler.NormalTexture = inputs.Normal.Metal.Image;
        _scaler.RoughnessTexture = inputs.Roughness.Metal.Image;
        _scaler.OutputTexture = output.Metal.Image;
        _scaler.IsDepthReversed = true;
        _scaler.MotionVectorScaleX = 1;
        _scaler.MotionVectorScaleY = 1;
        // MetalFX counts from the ray to the pixel's middle.
        _scaler.JitterOffsetX = -inputs.Jitter.X;
        _scaler.JitterOffsetY = -inputs.Jitter.Y;
        _scaler.ShouldResetHistory = inputs.StartsAnew;
        _device.Denoise(_scaler);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _isDisposed = true;
            if (_scaler != null)
            {
                _device.MainDevice.Releases.Add(_scaler);
                _scaler = null;
            }
        }
    }

    // In the background: MetalFX compiles for seconds.
    private void Make(in DenoiserDescription description)
    {
        lock (_sync)
        {
            // Let go of before its turn came.
            if (_isDisposed)
            {
                return;
            }
        }

        using var pool = AutoreleasePool.Create();
        using var descriptor = new TemporalDenoisedScalerDescriptor
        {
            ColorTextureFormat = description.LightFormat.MetalFormat(),
            DepthTextureFormat = description.DepthFormat.MetalFormat(),
            MotionTextureFormat = description.MotionFormat.MetalFormat(),
            DiffuseAlbedoTextureFormat = description.DiffuseAlbedoFormat.MetalFormat(),
            SpecularAlbedoTextureFormat = description.SpecularAlbedoFormat.MetalFormat(),
            NormalTextureFormat = description.NormalFormat.MetalFormat(),
            RoughnessTextureFormat = description.RoughnessFormat.MetalFormat(),
            OutputTextureFormat = description.OutputFormat.MetalFormat(),
            InputWidth = description.InputWidth,
            InputHeight = description.InputHeight,
            OutputWidth = description.OutputWidth,
            OutputHeight = description.OutputHeight,
            RequiresSynchronousInitialization = true
        };
        var made = descriptor.NewTemporalDenoisedScaler(_device.MainDevice.Device, _device.MainDevice.Compiler);
        if (made == null)
        {
            Log.Logger.Warning(
                "MetalFX makes no denoiser from {InputWidth}x{InputHeight} to {OutputWidth}x{OutputHeight}",
                description.InputWidth, description.InputHeight, description.OutputWidth, description.OutputHeight);
            return;
        }

        lock (_sync)
        {
            if (!_isDisposed)
            {
                _scaler = made;
                return;
            }
        }

        made.Dispose();
    }
}
