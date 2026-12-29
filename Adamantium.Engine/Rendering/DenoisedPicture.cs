using System;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>The picture of a view drawn by rays while something in it moves: a ray for every four pixels, and a
/// denoiser that clears them by the previous frames.</summary>
/// <param name="device">The device it is drawn on.</param>
internal sealed class DenoisedPicture(IGraphicsDevice device) : DisposableObject
{
    private const uint PixelsPerRay = 2;
    // A denoiser takes seconds and much memory to make: none is made while a view is being resized.
    private const int SettledFrames = 8;
    // Places enough for every pixel to be gone through near its middle.
    private const int JitterPlaces = 32;

    private readonly MotionHistory _history = new();
    // Each frame reads the coverage from one and writes it into the other.
    private readonly IRenderTarget[] _coverages = new IRenderTarget[2];
    private readonly IRenderTarget[] _coveredTargets = new IRenderTarget[2];
    private Denoiser _denoiser;
    // What the rays leave, in the order the shader gives it.
    private IRenderTarget[] _traced = [];
    // One texel: how bright the denoiser takes the light.
    private IRenderTarget _seenExposure;
    private IRenderTarget _clean;
    private uint _width;
    private uint _height;
    private int _framesOfSize;
    private uint _frame;
    private float _exposure;
    private bool _isDrawn;

    /// <summary>Whether it was drawn to its end since it was last forgotten.</summary>
    public bool IsComplete { get; private set; }

    /// <summary>Makes ready for a view of that size, once for each of its frames. False until it can be drawn, which on
    /// some devices is never.</summary>
    public bool Prepare(uint width, uint height)
    {
        if (!device.MainDevice.GraphicsAdapter.SupportsDenoising)
        {
            return false;
        }

        if (width != _width || height != _height)
        {
            LetGo();
            (_width, _height) = (width, height);
        }

        if (_framesOfSize < SettledFrames)
        {
            _framesOfSize++;
            return false;
        }

        _denoiser ??= Denoiser.New(device, new DenoiserDescription
        {
            InputWidth = CountRays(width), InputHeight = CountRays(height), OutputWidth = width, OutputHeight = height
        }, "Denoiser of rays");
        return _denoiser.IsReady && TryMakeTargets();
    }

    /// <summary>Draws the copies and their depth.</summary>
    /// <param name="effect">What traces them, told of the view and the copies.</param>
    /// <param name="depth">Where the depth goes, of the view's size.</param>
    /// <param name="owners">The entity of each copy.</param>
    /// <param name="copies">The copies as the effect was told of them.</param>
    /// <param name="camera">What they are seen through.</param>
    /// <param name="exposure">How many times brighter than it is the light is shown.</param>
    public void Draw(RayTracingEffect effect, IRenderTarget depth, ReadOnlySpan<Entity> owners,
        ReadOnlySpan<MeshInstance> copies, Camera camera, float exposure)
    {
        _history.Take(owners, copies, camera);
        var startsAnew = !IsComplete || !_history.IsAnyKnown;
        var jitter = GetPlaceInPixel(_frame);
        _exposure = exposure;
        var (across, down) = (_traced[0].Width, _traced[0].Height);
        effect.RayCount.SetValue(new Vector2<uint>(across, down));
        effect.PixelsPerRay.SetValue(new Vector2F((float)_width / across, (float)_height / down));
        effect.Jitter.SetValue(jitter);
        effect.PreviousWorlds.SetValue(device.UploadFrameData(_history.PreviousWorlds));
        effect.PreviousViewProjection.SetValue(_history.PreviousViewProjection);
        effect.Exposure.SetValue(exposure);
        device.DrawInto(_traced, effect.RayTracingGuidedPass);
        Cover(effect, depth, startsAnew);
        device.DrawInto(new ReadOnlySpan<IRenderTarget>(in _seenExposure), effect.RayTracingExposedPass);
        _denoiser.Denoise(new DenoiserInputs
        {
            Light = _traced[0], Exposure = _seenExposure, Depth = _traced[1], Motion = _traced[2],
            DiffuseAlbedo = _traced[3], SpecularAlbedo = _traced[4], Normal = _traced[5], Roughness = _traced[6],
            Jitter = jitter, StartsAnew = startsAnew
        }, _clean);
        _isDrawn = true;
    }

    /// <summary>Tells <paramref name="effect"/> of it, for the pass that shows it: as the frame being drawn drew it, or
    /// else as it was stored.</summary>
    public void Show(RayTracingEffect effect)
    {
        var newest = _isDrawn ? _frame : _frame + 1;
        effect.Clean.SetValue(IndexOf(_clean));
        effect.Coverage.SetValue(IndexOf(_coverages[newest % 2]));
        effect.CleanExposure.SetValue(_exposure);
    }

    /// <summary>Keeps the picture drawn in the frame ended: only now, as one broken off drew nothing.</summary>
    public void EndFrame()
    {
        if (!_isDrawn)
        {
            return;
        }

        _isDrawn = false;
        IsComplete = true;
        _frame++;
        _history.Keep();
    }

    /// <summary>Forgets the picture, for the next to begin with nothing before it.</summary>
    public void Forget()
    {
        IsComplete = false;
        _isDrawn = false;
        _history.Forget();
    }

    /// <summary>Lets go of everything made for the view once no frame in flight reads it.</summary>
    public void LetGo()
    {
        Forget();
        _framesOfSize = 0;
        Retire(_denoiser);
        _denoiser = null;
        Retire(_clean);
        _clean = null;
        Retire(_seenExposure);
        _seenExposure = null;
        foreach (var target in _traced)
        {
            Retire(target);
        }

        _traced = [];
        foreach (var target in _coverages)
        {
            Retire(target);
        }

        _coverages.AsSpan().Clear();
        _coveredTargets.AsSpan().Clear();
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            LetGo();
        }

        base.Dispose(disposeManagedResources);
    }

    private static uint CountRays(uint pixels) => (pixels + PixelsPerRay - 1) / PixelsPerRay;

    // Places spread evenly over a pixel, however many of them are taken (Halton), from its middle.
    private static Vector2F GetPlaceInPixel(uint frame)
    {
        var number = frame % JitterPlaces + 1;
        return new Vector2F(MirrorDigits(number, 2) - 0.5f, MirrorDigits(number, 3) - 0.5f);
    }

    // The digits of a number after the point, in reverse.
    private static float MirrorDigits(uint number, uint digits)
    {
        var share = 1f;
        var mirrored = 0f;
        for (; number > 0; number /= digits)
        {
            share /= digits;
            mirrored += share * (number % digits);
        }

        return mirrored;
    }

    private void Cover(RayTracingEffect effect, IRenderTarget depth, bool startsAnew)
    {
        _coveredTargets[0] = _coverages[_frame % 2];
        _coveredTargets[1] = depth;
        effect.TracedLight.SetValue(IndexOf(_traced[0]));
        effect.TracedDepth.SetValue(IndexOf(_traced[1]));
        effect.TracedOwnMotion.SetValue(IndexOf(_traced[7]));
        effect.PreviousCoverage.SetValue(IndexOf(_coverages[(_frame + 1) % 2]));
        effect.HasPreviousCoverage.SetValue(startsAnew ? 0u : 1u);
        device.DrawInto(_coveredTargets, effect.RayTracingCoveredPass);
    }

    // False where the card has no memory for them: the view is drawn without this picture, and asks again.
    private bool TryMakeTargets()
    {
        if (_clean != null)
        {
            return true;
        }

        try
        {
            MakeTargets();
            return true;
        }
        catch (OutOfDeviceMemoryException)
        {
            return false;
        }
    }

    private void MakeTargets()
    {
        var made = _denoiser.Description;
        ReadOnlySpan<(SurfaceFormat Format, string Name)> targets =
        [
            (made.LightFormat, "Light of rays"), (made.DepthFormat, "Depth of rays"),
            (made.MotionFormat, "Motion of rays"), (made.DiffuseAlbedoFormat, "Diffuse albedo of rays"),
            (made.SpecularAlbedoFormat, "Specular albedo of rays"), (made.NormalFormat, "Normals of rays"),
            (made.RoughnessFormat, "Roughness of rays"), (made.MotionFormat, "Own motion of rays")
        ];
        // Some may be there from a frame the card had no memory for the rest in.
        Array.Resize(ref _traced, targets.Length);
        for (var index = 0; index < targets.Length; index++)
        {
            _traced[index] ??= NewTarget(made.InputWidth, made.InputHeight, targets[index].Format, targets[index].Name);
        }

        for (var index = 0; index < _coverages.Length; index++)
        {
            _coverages[index] ??= NewTarget(_width, _height, PixelFormat.R16_SFLOAT, "Coverage of rays");
        }

        _seenExposure ??= NewTarget(1, 1, PixelFormat.R16_SFLOAT, "Exposure of rays");
        // Last: with it all are made.
        _clean = NewTarget(_width, _height, made.OutputFormat, "Clean picture of rays", TextureUsage.Storage);
    }

    private IRenderTarget NewTarget(uint width, uint height, SurfaceFormat format, string name,
        TextureUsage usage = TextureUsage.None) => device.CreateRenderTarget(width, height, MSAALevel.None, format,
        TextureUsage.Sampled | usage, TextureLayout.ColorTarget, name);

    private void Retire(IDisposable resource)
    {
        if (resource != null)
        {
            device.AddToDeferDisposeQueue(resource);
        }
    }

    private uint IndexOf(IRenderTarget target) =>
        device.MainDevice.DescriptorManager.TextureIndex(target.ResolveTexture);
}
