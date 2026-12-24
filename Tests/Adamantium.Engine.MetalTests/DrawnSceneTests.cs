using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Managers;
using Adamantium.Engine.Templates;
using Adamantium.Engine.Templates.Lights;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;
using TextureDimension = Adamantium.Imaging.TextureDimension;

namespace Adamantium.Engine.MetalTests;

/// <summary>What the tests of a scene's look share: a scene of their own, drawn on Metal into a picture.</summary>
public abstract class DrawnSceneTests
{
    protected const uint Size = 384;
    // Enough for what is loaded aside to be there.
    private const int LeastFrames = 4;

    protected Universe _universe;
    protected OffscreenOutput _output;
    protected PassNotingProcessor _processor;
    private GraphicsDeviceService _deviceService;

    [SetUp]
    public void MakeUniverse()
    {
        // Ignored here where there is no Metal 4.
        Cards.OpenMetal().Dispose();
        _deviceService = new GraphicsDeviceService(GraphicsDeviceFactory.Create().WithMetalBackend().Build(), false,
            GraphicsSettings.CreateDefault());
        ((IGraphicsDeviceService)_deviceService).CreateMainDevice("Scene");
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        _universe = new Universe(UniverseMode.Slave, false, container, _deviceService);
        _universe.InitializeUniverse();
        _universe.FrameMode = FrameMode.Continuous;
        _universe.EntityWorld.CreateService<TransformService>(_universe.EntityWorld);
        _output = new OffscreenOutput(Size, Size);
        _universe.AddOutput(_output);
        RunFrame();
        _processor = new PassNotingProcessor();
        _universe.CreateRenderService<RenderingService>(_output).AttachProcessor(_processor);
    }

    [TearDown]
    public void ShutDown()
    {
        _universe?.ShutDown();
        _deviceService?.Dispose();
    }

    protected Texture MakeTexture(Func<int, int, Color> colorAt)
    {
        const int side = 8;
        var texels = new byte[side * side * 4];
        for (var texel = 0; texel < side * side; texel++)
        {
            var color = colorAt(texel % side, texel / side);
            texels[4 * texel] = color.R;
            texels[4 * texel + 1] = color.G;
            texels[4 * texel + 2] = color.B;
            texels[4 * texel + 3] = color.A;
        }

        return Texture.CreateFrom(_output.GraphicsDevice, new TextureDescription
        {
            Width = side, Height = side, Depth = 1, MipLevels = 1, ArrayLayers = 1, Samples = MSAALevel.None,
            Format = PixelFormat.R8G8B8A8_UNORM, InitialLayout = TextureLayout.Undefined,
            DesiredImageLayout = TextureLayout.ShaderRead, ImageAspect = TextureAspects.Color,
            ImageTiling = TextureTiling.Optimal, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination,
            Dimension = TextureDimension.Texture2D
        }, texels);
    }

    /// <summary>A cube with another color along each direction, laid out as cube files are: +Y up, +X right, +Z ahead.
    /// </summary>
    protected ITexture MakeCube()
    {
        const int side = 16;
        using var image = Image.NewCube(side, 1, PixelFormat.R32G32B32A32_SFLOAT);
        var pixels = new Vector4<float>[side * side];
        for (var face = 0; face < 6; face++)
        {
            for (var pixel = 0; pixel < pixels.Length; pixel++)
            {
                var across = 2f * (pixel % side + 0.5f) / side - 1f;
                var down = 2f * (pixel / side + 0.5f) / side - 1f;
                var direction = Vector3<float>.Normalize(face switch
                {
                    0 => new Vector3<float>(1f, -down, -across),
                    1 => new Vector3<float>(-1f, -down, across),
                    2 => new Vector3<float>(across, 1f, down),
                    3 => new Vector3<float>(across, -1f, -down),
                    4 => new Vector3<float>(across, -down, 1f),
                    _ => new Vector3<float>(-across, -down, -1f)
                });
                pixels[pixel] = new Vector4<float>(0.5f + 0.45f * direction.X, 0.5f + 0.45f * direction.Y,
                    0.5f + 0.45f * direction.Z, 1f);
            }

            image.GetPixelBuffer(face, 0).SetPixels(pixels);
        }

        using var file = new MemoryStream();
        image.Save(file, ImageFileType.Dds);
        file.Position = 0;
        return Texture.Load(_output.GraphicsDevice, file, new TextureLoadOptions());
    }

    protected Entity Add(ProceduralShape shape, Material material)
    {
        var entity = new ShapeTemplate(shape).Build(new Entity(null, shape.GetType().Name));
        entity.AddComponent(material);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        return entity;
    }

    protected Entity AddSun() => AddLight(LightType.Directional, WorldPosition.Zero);

    /// <summary>A light shining down and back toward -Z.</summary>
    protected Entity AddLight(LightType type, WorldPosition position)
    {
        var scene = _universe.EntityWorld.MainScene;
        if (!scene.Satellites.TryGet<LightManager>(out var lights))
        {
            lights = new LightManager(_universe, scene);
            scene.Satellites.Add(lights);
        }

        var light = new LightTemplate().BuildEntity(null, type.ToString(), type);
        var downward = float.DegreesToRadians(150);
        light.Transform.Position = position;
        light.Transform.Rotation =
            Quaternion.CreateFromAxisAngle<float>(new Vector3<float>(1, 0, 0), downward).As<double>();
        lights.AddLight(light);
        return light;
    }

    /// <summary>The picture after that many frames, B, G, R and A of each pixel, saved beside the tests too.</summary>
    protected byte[] Draw(WorldPosition eye, WorldPosition target, string savedAs = "scene.png",
        int frames = LeastFrames)
    {
        _output.Camera.Owner.Transform.Position = eye;
        _output.Camera.SetFreeLookAt(target);
        for (var frame = 0; frame < frames; frame++)
        {
            RunFrame();
        }

        return ReadPicture(savedAs);
    }

    // As the last frame left it.
    protected byte[] ReadPicture(string savedAs)
    {
        using var stream = new MemoryStream();
        _output.ReadFrame().Save(stream, ImageFileType.Png);
        File.WriteAllBytes(Path.Combine(TestContext.CurrentContext.WorkDirectory, savedAs), stream.ToArray());
        stream.Position = 0;
        return BitmapLoader.Load(stream).GetRawPixels(0);
    }

    protected void RunFrame()
    {
        _output.Camera?.Update(default);
        _universe.RunOnce(default(AppTime));
        _universe.Submit();
    }
}
