using System.Reflection;
using Adamantium.Engine.GraphicsTests;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Particles;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Buffer = Adamantium.Graphics.Buffer;
using TextureDimension = Adamantium.Imaging.TextureDimension;

namespace Adamantium.Engine.WebGpuTests.Scene;

/// <summary>Pictures the engine draws the same way on any back end; each public method draws one.</summary>
public sealed class Pictures : IDisposable
{
    public const int Side = 64;

    private static readonly Color Background = new(20, 30, 40, 255);

    private readonly IGraphicsDevice _device;
    private readonly SceneEffect _effect;
    private readonly ITexture _checks;
    private readonly List<IDisposable> _made = [];

    public Pictures(IGraphicsDevice device)
    {
        _device = device;
        _effect = new SceneEffect(device);
        _checks = Texture.CreateFrom(device, new TextureDescription
        {
            Width = 4, Height = 4, Depth = 1, Dimension = TextureDimension.Texture2D, ArrayLayers = 1, MipLevels = 1,
            Format = SurfaceFormat.R8G8B8A8.UNorm, Samples = MSAALevel.None, ImageAspect = TextureAspects.Color
        }, Checks());
    }

    public static IEnumerable<string> Names => typeof(Pictures)
        .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(method => method.ReturnType == typeof(Task<byte[]>)).Select(method => method.Name);

    /// <summary>Draws the picture <paramref name="name"/> names: BGRA rows from the top.</summary>
    public static Task<byte[]> DrawAsync(IGraphicsDevice device, string name) => DrawAndDisposeAsync(device, name);

    public Task<byte[]> ATriangle_InTheUpperLeft_FacingTheViewer() => Draw(MSAALevel.None, () =>
    {
        _device.CullMode = CullMode.Back;
        _device.FrontFace = WindingOrder.Clockwise;
        Colored(new Vector4<float>(1, 0.5f, 0, 1),
            [new(-0.9f, -0.9f, 0.5f), new(0.4f, -0.8f, 0.5f), new(-0.8f, 0.2f, 0.5f)]);

        // Turned away from the viewer: not drawn.
        Colored(new Vector4<float>(1, 1, 1, 1), [new(0.9f, 0.9f, 0.5f), new(0.8f, -0.2f, 0.5f), new(-0.4f, 0.8f, 0.5f)],
            isFlipped: true);
    });

    public Task<byte[]> TwoDrawsOfOnePass_EachWithItsConstants() => Draw(MSAALevel.None, () =>
    {
        Colored(new Vector4<float>(1, 0, 0, 1), Rectangle(-0.9f, -0.5f, -0.1f, 0.7f, 0.5f));
        Colored(new Vector4<float>(0, 1, 0, 1), Rectangle(0.1f, -0.7f, 0.9f, 0.5f, 0.5f));
    });

    public Task<byte[]> APicture_SmoothAndInHardSquares() => Draw(MSAALevel.None, () =>
    {
        Textured(_checks, SamplerStates.LinearClampToEdge, Rectangle(-0.95f, -0.9f, -0.05f, 0.9f, 0.5f));
        Textured(_checks, SamplerStates.PixelatedClampToEdge, Rectangle(0.05f, -0.9f, 0.95f, 0.9f, 0.5f));
    });

    public Task<byte[]> SlantedEdges_OfFourSamples_NearerOverFarther_AndBlended() => Draw(MSAALevel.X4, () =>
    {
        Colored(new Vector4<float>(0, 0, 1, 1),
            [new(-0.8f, -0.7f, 0.8f), new(0.7f, -0.3f, 0.8f), new(-0.2f, 0.8f, 0.8f)]);

        // Farther, depth being reversed: only what stands out of the first is seen.
        Colored(new Vector4<float>(1, 1, 0, 1),
            [new(-0.9f, 0.1f, 0.3f), new(0.9f, -0.6f, 0.3f), new(0.8f, 0.7f, 0.3f)]);
        _device.ColorBlendEnabled = true;
        _device.ColorBlendEquation = ColorBlendEquations.AlphaBlend;
        Colored(new Vector4<float>(1, 0, 0, 0.5f), Rectangle(-0.6f, -0.1f, 0.6f, 0.3f, 0.9f));
    });

    public Task<byte[]> WhatWasMarkedInTheStencil_IsNotDrawnOver() => Draw(MSAALevel.None, () =>
    {
        _device.StencilTestEnabled = true;
        _device.StencilCompareOp = CompareFunction.Always;
        _device.StencilPassOp = StencilOperation.Replace;
        _device.StencilReference = 3;
        Colored(new Vector4<float>(0, 1, 1, 1), Rectangle(-0.5f, -0.5f, 0.2f, 0.6f, 0.5f));
        _device.StencilCompareOp = CompareFunction.NotEqual;
        _device.StencilPassOp = StencilOperation.Unchanged;
        Colored(new Vector4<float>(1, 0, 1, 1), Rectangle(-0.8f, -0.2f, 0.8f, 0.3f, 0.6f));
    });

    public Task<byte[]> Squares_ReadByTheirAddress_InTwoDraws() => Draw(MSAALevel.None, () =>
    {
        var squares = Made(Buffer.New(_device, new Square[]
        {
            new(new Vector4<float>(-0.9f, -0.9f, 0.4f, 0.6f), new Vector4<float>(1, 0, 0, 1)),
            new(new Vector4<float>(-0.3f, -0.5f, 0.5f, 0.5f), new Vector4<float>(0, 1, 0, 1)),
            new(new Vector4<float>(0.3f, 0.1f, 0.6f, 0.7f), new Vector4<float>(0, 0, 1, 1))
        }, BufferUsageFlags.StorageBuffer));
        SetWorld(new Vector4<float>(1, 1, 1, 1));
        _device.SetVertexTypes();
        _device.PrimitiveTopology = PrimitiveType.TriangleStrip;
        _effect.Squares.SetValue(squares.GetDeviceAddress());
        _effect.SceneByAddressPass.Apply();
        _device.Draw(4, 2);
        _device.Draw(4, 1, 0, 2);
    });

    public Task<byte[]> ATarget_DrawnIntoInTheMiddle_ThenShownAndCopiedSmaller() => Draw(MSAALevel.None, () =>
    {
        var layer = Made(RenderTarget.New(_device, 32, 32, MSAALevel.None, SurfaceFormat.R8G8B8A8.UNorm));
        var small = Made(Texture.New(_device, layer.Description with
        {
            Width = 12, Height = 16, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination,
            DesiredImageLayout = TextureLayout.ShaderRead
        }));
        Colored(new Vector4<float>(0.3f, 0.3f, 0.3f, 1), Rectangle(-1, -1, 1, 0, 0.1f));

        _device.BeginRendering(new RenderingDescription
        {
            Colors = new IRenderTarget[] { layer }, ColorLoad = LoadAction.Clear, ClearColor = new Color(0, 80, 0, 255),
            TargetOrigin = new NativePoint(100, 50)
        });
        _device.SetViewports(new Viewport<float>(100, 50, 32, 32, 0, 1));
        _device.SetScissors(new Rectangle<int>(104, 50, 200, 24));
        Colored(new Vector4<float>(1, 1, 0, 1), [new(-1, -1, 0.5f), new(1, -1, 0.5f), new(-1, 1, 0.5f)]);
        _device.CopyRegion(layer, new Rectangle<int>(0, 0, 32, 16), small, new Rectangle<int>(2, 1, 8, 6),
            TextureFilter.Linear);
        _device.CopyRegion(layer, new Rectangle<int>(0, 16, 32, -16), small, new Rectangle<int>(2, 9, 8, 6),
            TextureFilter.Linear);
        _device.EndRendering();

        Textured(layer, SamplerStates.PixelatedClampToEdge, Rectangle(-0.9f, -0.9f, 0.1f, 0.1f, 0.5f));
        Textured(small, SamplerStates.PixelatedClampToEdge, Rectangle(0.2f, 0.2f, 0.95f, 0.7f, 0.5f));
    });

    public Task<byte[]> TheDepth_SetBackInARectangle_LetsDrawThere() => Draw(MSAALevel.None, () =>
    {
        Colored(new Vector4<float>(0, 0.5f, 1, 1), Rectangle(-1, -1, 1, 1, 0.9f));
        _device.ClearDepthInRect(new Rectangle<int>(10, 20, 30, 15));
        Colored(new Vector4<float>(1, 0.5f, 0, 1), Rectangle(-1, -1, 1, 1, 0.2f));
    });

    public Task<byte[]> ATextureWithItsSampler_BesideOnesDeclaredAfterIt() => Draw(MSAALevel.None, () =>
    {
        SetWorld(new Vector4<float>(1, 1, 1, 1));
        _effect.Pair.SetResource(_checks);
        _effect.ScenePairedPass.Apply();
        DrawCorners(Rectangle(-0.95f, -0.9f, -0.05f, 0.9f, 0.5f));
        Textured(_checks, SamplerStates.PixelatedClampToEdge, Rectangle(0.05f, -0.9f, 0.95f, 0.9f, 0.5f));
    });

    public Task<byte[]> ASmallLayer_WithTheDepthOfALargerOne_ThenTheDepthSetBack() => Draw(MSAALevel.None, () =>
    {
        var layer = Made(RenderTarget.New(_device, 24, 16, MSAALevel.None, SurfaceFormat.R8G8B8A8.UNorm));
        var depth = Made(DepthStencilBuffer.New(_device, 48, 48, DepthFormat.Depth32Stencil8X24, MSAALevel.None));
        Colored(new Vector4<float>(0, 0, 1, 1), Rectangle(-1, -1, 1, 1, 0.9f));
        _device.BeginRendering(new RenderingDescription
        {
            Colors = new IRenderTarget[] { layer }, ColorLoad = LoadAction.Clear, ClearColor = new Color(90, 0, 0, 255),
            Depth = depth, DepthLoad = LoadAction.Clear
        });
        _device.SetViewports(new Viewport<float>(0, 0, 24, 16, 0, 1));
        _device.SetScissors(new Rectangle<int>(0, 0, 24, 16));
        Colored(new Vector4<float>(1, 1, 1, 1), [new(-1, -1, 0.7f), new(1, -1, 0.7f), new(-1, 1, 0.7f)]);
        Colored(new Vector4<float>(0, 1, 0, 1), Rectangle(-0.8f, -0.8f, 0.8f, 0.8f, 0.4f));
        _device.EndRendering();

        // The rendering set aside opens again for it: the rectangle is outside the layer, inside the picture.
        _device.ClearDepthInRect(new Rectangle<int>(30, 30, 30, 30));
        Colored(new Vector4<float>(1, 1, 0, 1), Rectangle(-1, -1, 1, 1, 0.2f));
        Textured(layer, SamplerStates.PixelatedClampToEdge, Rectangle(-0.9f, -0.9f, 0, -0.1f, 0.95f));
    });

    public Task<byte[]> APassWithoutAPixelShader_WritesTheDepthAlone() => Draw(MSAALevel.X4, () =>
    {
        SetWorld(new Vector4<float>(1, 1, 1, 1));
        _effect.SceneDepthAlonePass.Apply();
        DrawCorners(Rectangle(-0.5f, -0.5f, 0.5f, 0.5f, 0.8f));
        Colored(new Vector4<float>(1, 0, 0, 1), Rectangle(-0.9f, -0.2f, 0.9f, 0.9f, 0.4f));
    });

    public Task<byte[]> AStencilTest_WithoutAStencil_IsNone() => Draw(MSAALevel.None, () =>
    {
        _device.StencilTestEnabled = true;
        _device.StencilCompareOp = CompareFunction.NotEqual;
        _device.StencilReference = 0;
        Colored(new Vector4<float>(1, 0, 1, 1), Rectangle(-0.8f, -0.2f, 0.8f, 0.3f, 0.6f));
    }, DepthFormat.Depth32);

    public Task<byte[]> CornersAndTheirPlaces_FromTwoBuffers_AfterOne() => Draw(MSAALevel.None, () =>
    {
        var corners = Made(Buffer.Vertex.New(_device, Rectangle(-0.9f, -0.9f, 0, 0.9f, 0.5f)));
        var positions = Made(Buffer.Vertex.New(_device, new Place[]
        {
            new(0.1f, -0.5f, 0.5f), new(0.9f, -0.5f, 0.5f), new(0.5f, 0.8f, 0.5f)
        }));
        var places = Made(Buffer.Vertex.New(_device, new PictureSpot[] { new(0, 0), new(1, 0), new(0.5f, 1) }));
        SetWorld(new Vector4<float>(1, 1, 1, 1));
        _effect.Picture.SetResource(_checks);
        _effect.PictureSampler.SetResource(SamplerStates.PixelatedClampToEdge);
        _effect.SceneTexturedPass.Apply();
        _device.PrimitiveTopology = PrimitiveType.TriangleList;
        _device.VertexType = typeof(Corner);
        _device.SetVertexBuffers(corners);
        _device.Draw(6, 1);
        _device.SetVertexBuffers(positions, places);
        _device.SetVertexTypes(typeof(Place), typeof(PictureSpot));
        _device.Draw(3, 1);
    });

    public Task<byte[]> Particles_BornMovedAndGoneOnTheCard_OfEveryLook()
    {
        var systems = Fountains();
        return Draw(MSAALevel.None, () => DrawFountains(systems), before: () => RunFountains(systems));
    }

    public Task<byte[]> Particles_MemoryGrowingAfterTheirSteps_AreThere_AsIsWhatWasDrawnBefore()
    {
        var systems = Fountains();
        return Draw(MSAALevel.None, () =>
        {
            Colored(new Vector4<float>(0, 0, 0.6f, 1), Rectangle(-0.9f, -0.9f, 0.9f, -0.2f, 0));
            Made(Buffer.New(_device, 64u << 20, BufferUsageFlags.StorageBuffer));
            Colored(new Vector4<float>(0, 0.4f, 0, 1), Rectangle(-0.9f, 0.2f, 0.9f, 0.9f, 0));
            DrawFountains(systems);
        }, before: () => RunFountains(systems));
    }

    public void Dispose()
    {
        _device.DeviceWaitIdle();
        foreach (var made in _made)
        {
            made.Dispose();
        }

        _checks.Dispose();
        _effect.Dispose();
    }

    private IParticleSystem[] Fountains()
    {
        var looks = Enum.GetValues<ParticleLook>();
        return Array.ConvertAll(looks, look => Made(IParticleSystem.Create(_device, new ParticleTestSettings
        {
            Look = look, Capacity = 300, Rate = 200, Shape = ParticleShape.Circle, ShapeSize = new(0.1f, 0.1f, 0),
            Direction = new(0, -1, 0), Spread = 40, IsFlat = true, SpeedMin = 0.3f, SpeedMax = 0.7f, LifeMin = 0.3f,
            LifeMax = 0.9f, SpinMin = -90, SpinMax = 90, SizeSpread = 0.4f, Gravity = new(0, 0.6f, 0), Drag = 0.4f,
            Turbulence = 0.8f, TurbulenceScale = 3, ColorEnd = new(1, 0.2f, 0), OpacityStart = 0.4f,
            OpacityMiddle = 0.3f, OpacityEnd = 0, Softness = 0.6f
        })));
    }

    private void DrawFountains(IParticleSystem[] systems)
    {
        _device.ColorBlendEnabled = true;
        for (var i = 0; i < systems.Length; i++)
        {
            systems[i].Draw(Matrix4x4.CreateTranslation<float>(i % 2 - 0.5f, i / 2 - 0.4f, 0),
                Matrix4x4<float>.Identity, Matrix4x4<float>.Identity);
        }
    }

    private static void RunFountains(IParticleSystem[] systems)
    {
        const int steps = 40;
        foreach (var system in systems)
        {
            for (var step = 0; step < steps; step++) system.Step(1 / 30f, Matrix4x4<float>.Identity);
        }
    }

    private static async Task<byte[]> DrawAndDisposeAsync(IGraphicsDevice device, string name)
    {
        using var pictures = new Pictures(device);
        return await (Task<byte[]>)typeof(Pictures).GetMethod(name)!.Invoke(pictures, null)!;
    }

    private static Corner[] Rectangle(float left, float top, float right, float bottom, float depth) =>
    [
        new(left, top, depth, 0, 0), new(right, top, depth, 1, 0), new(right, bottom, depth, 1, 1),
        new(left, top, depth, 0, 0), new(right, bottom, depth, 1, 1), new(left, bottom, depth, 0, 1)
    ];

    private static byte[] Checks()
    {
        var pixels = new byte[4 * 4 * 4];
        for (var i = 0; i < 16; i++)
        {
            pixels[i * 4] = (byte)((i + i / 4) % 2 * 255);
            pixels[i * 4 + 1] = (byte)(i * 16);
            pixels[i * 4 + 2] = (byte)(255 - i * 16);
            pixels[i * 4 + 3] = 255;
        }

        return pixels;
    }

    private async Task<byte[]> Draw(MSAALevel samples, Action draw,
        DepthFormat depth = DepthFormat.Depth32Stencil8X24, Action before = null)
    {
        var parameters = new PresentationParameters(PresenterType.RenderTarget, Side, Side, IntPtr.Zero, samples,
            depthFormat: depth);
        var presenter = Made(_device.CreatePresenter(parameters, "picture"));
        _device.Presenter = presenter;
        _device.ClearColor = Background;
        _device.SetRenderTargets(presenter.RenderTarget);
        _device.SetDepthBuffer(presenter.DepthBuffer);
        _device.MSAALevel = samples;
        _device.CullMode = CullMode.None;
        _device.ColorBlendEnabled = false;
        if (!_device.BeginDraw(beforeRenderPass: before))
        {
            throw new InvalidOperationException($"No frame: {_device.LastFrameError}");
        }

        _device.SetViewports(new Viewport<float>(0, 0, Side, Side, 0, 1));
        _device.SetScissors(new Rectangle<int>(0, 0, Side, Side));
        draw();
        _device.EndDraw();
        _device.Submit();
        _device.FrameEnded();
        _device.DeviceWaitIdle();
        using var image = await presenter.RenderTarget.ResolveTexture.ToImageAsync();
        return BytesOf(image);
    }

    private static unsafe byte[] BytesOf(Image image) =>
        new ReadOnlySpan<byte>((void*)image.DataPointer, (int)image.TotalSizeInBytes).ToArray();

    private T Made<T>(T made) where T : IDisposable
    {
        _made.Add(made);
        return made;
    }

    private void SetWorld(Vector4<float> tint)
    {
        _effect.World.SetValue(_device.ToClipSpace(Matrix4x4<float>.Identity));
        _effect.Tint.SetValue(tint);
    }

    private void Colored(Vector4<float> tint, Corner[] corners, bool isFlipped = false)
    {
        SetWorld(tint);
        _effect.SceneColoredPass.Apply();
        DrawCorners(isFlipped ? [corners[0], corners[2], corners[1]] : corners);
    }

    private void Textured(ITexture picture, SamplerState sampler, Corner[] corners)
    {
        SetWorld(new Vector4<float>(1, 1, 1, 1));
        _effect.Picture.SetResource(picture);
        _effect.PictureSampler.SetResource(sampler);
        _effect.SceneTexturedPass.Apply();
        DrawCorners(corners);
    }

    private void DrawCorners(Corner[] corners)
    {
        _device.VertexType = typeof(Corner);
        _device.PrimitiveTopology = PrimitiveType.TriangleList;
        _device.Draw(Made(Buffer.Vertex.New(_device, corners)), (uint)corners.Length);
    }
}
