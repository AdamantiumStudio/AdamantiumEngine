using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Metal.Effects;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>What a pass is given where it has nothing: clear textures, a linear sampler, an empty buffer, an empty
/// scene for rays, a pixel shader that writes nothing.</summary>
internal sealed class MetalStandIns(MetalMainGraphicsDevice main) : IDisposable
{
    private const string EmptyPixelShader = "[[fragment]] void writeNothing() {}";
    private const uint BufferSize = 256;
    private const uint Samples = 4;

    // One that compares samples as any other where the shader does not compare.
    private static readonly SamplerDescription Comparison =
        SamplerStates.LinearClampToEdge.Description with { CompareEnabled = true };

    private readonly Lock _sync = new();
    private readonly Dictionary<(TextureType, MetalPixelFormat), MetalTexture> _textures = [];
    private MetalMemory _buffer;
    private MetalRayStructure _scene;
    private ITexture _clearTexture;
    private Library _pixelLibrary;
    private FunctionDescriptor _pixelFunction;

    /// <summary>For mesh shaders drawing depth alone: Metal ends the process over a mesh pipeline with no pixel
    /// shader.</summary>
    public FunctionDescriptor PixelFunction
    {
        get
        {
            lock (_sync)
            {
                _pixelLibrary ??= main.CompileLibrary("No pixel shader", EmptyPixelShader);
                return _pixelFunction ??=
                    new LibraryFunctionDescriptor { Name = "writeNothing", Library = _pixelLibrary };
            }
        }
    }

    public ulong BufferAddress
    {
        get
        {
            lock (_sync)
            {
                return (_buffer ??= main.AllocateMemory(BufferSize)).Address;
            }
        }
    }

    public ResourceID Sampler => main.Samplers.GetId(Comparison);

    /// <summary>A scene no ray meets anything in.</summary>
    public ResourceID SceneId
    {
        get
        {
            lock (_sync)
            {
                return (_scene ??= CreateScene()).Id;
            }
        }
    }

    /// <summary>What a shader reads by the number of a texture that is gone.</summary>
    public ITexture ClearTexture
    {
        get
        {
            lock (_sync)
            {
                return _clearTexture ??= main.ResourceLoaderDevice.CreateTexture(new TextureDescription
                {
                    Width = 1, Height = 1, Depth = 1, ArrayLayers = 1, MipLevels = 1, Samples = MSAALevel.None,
                    Format = PixelFormat.R8G8B8A8_UNORM, DesiredImageLayout = TextureLayout.ShaderRead,
                    ImageAspect = TextureAspects.Color, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination,
                    Dimension = Adamantium.Imaging.TextureDimension.Texture2D
                }, new byte[4]);
            }
        }
    }

    /// <summary>A clear texture of the kind <paramref name="declared"/> asks for.</summary>
    public ResourceID GetTexture(MetalBinding declared)
    {
        var kind = (declared.TextureType, GetFormat(declared));
        lock (_sync)
        {
            if (!_textures.TryGetValue(kind, out var texture))
            {
                texture = Create(kind.TextureType, kind.Item2);
                _textures.Add(kind, texture);
            }

            return texture.GpuResourceID;
        }
    }

    public void Dispose()
    {
        foreach (var texture in _textures.Values)
        {
            main.Residency.Remove(texture);
            texture.Dispose();
        }

        _textures.Clear();
        _buffer?.Dispose();
        _buffer = null;
        _scene?.Dispose();
        _scene = null;
        _pixelFunction?.Dispose();
        _pixelFunction = null;
        _pixelLibrary?.Dispose();
        _pixelLibrary = null;
    }

    private static MetalPixelFormat GetFormat(MetalBinding declared) => declared.DataType switch
    {
        DataType.UInt or DataType.UShort => MetalPixelFormat.RGBA8Uint,
        DataType.Int or DataType.Short => MetalPixelFormat.RGBA8Sint,
        _ => MetalPixelFormat.RGBA8Unorm
    };

    private MetalRayStructure CreateScene()
    {
        using var pool = AutoreleasePool.Create();
        using var descriptor = MetalRayTracingSceneImplementation.Describe(0,
            new BufferRange { BufferAddress = BufferAddress, Length = BufferSize });
        return MetalRayStructure.BuildAside(main, descriptor);
    }

    private MetalTexture Create(TextureType type, MetalPixelFormat format)
    {
        using var pool = AutoreleasePool.Create();
        using var descriptor = new TextureDescriptor
        {
            TextureType = type, PixelFormat = format, Width = 1, Height = 1, StorageMode = StorageMode.Private,
            SampleCount = type is TextureType._2DMultisample or TextureType._2DMultisampleArray ? Samples : 1,
            Usage = MetalTextureUsage.ShaderRead | MetalTextureUsage.RenderTarget
        };
        var texture = main.Device.NewTexture(descriptor);
        main.Residency.Add(texture);
        var faces = type is TextureType.Cube or TextureType.CubeArray ? MetalTextureImplementation.CubeFaces : 1;
        main.Asides.Run(commands =>
        {
            // Metal says nothing of what a new texture holds, so each face is cleared.
            for (var face = 0u; face < faces; face++)
            {
                using var pass = new RenderPassDescriptor();
                var target = pass.ColorAttachments[0];
                target.Texture = texture;
                target.Slice = face;
                target.LoadAction = MetalLoadAction.Clear;
                target.StoreAction = StoreAction.Store;
                commands.OpenRendering(pass);
            }
        });
        return texture;
    }
}
