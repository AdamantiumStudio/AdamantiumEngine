using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Metal.Effects;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>What a shader reads where nothing is bound: clear textures, a linear sampler, an empty buffer.</summary>
internal sealed class MetalStandIns(MetalMainGraphicsDevice main) : IDisposable
{
    private const uint BufferSize = 256;
    private const uint Samples = 4;

    // One that compares samples as any other where the shader does not compare.
    private static readonly SamplerDescription Comparison =
        SamplerStates.LinearClampToEdge.Description with { CompareEnabled = true };

    private readonly Lock _sync = new();
    private readonly Dictionary<(TextureType, MetalPixelFormat), MetalTexture> _textures = [];
    private MetalMemory _buffer;
    private ITexture _clearTexture;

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
    }

    private static MetalPixelFormat GetFormat(MetalBinding declared) => declared.DataType switch
    {
        _ when declared.IsDepth => MetalPixelFormat.Depth32Float,
        DataType.UInt or DataType.UShort => MetalPixelFormat.RGBA8Uint,
        DataType.Int or DataType.Short => MetalPixelFormat.RGBA8Sint,
        _ => MetalPixelFormat.RGBA8Unorm
    };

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
                RenderPassAttachmentDescriptor target = format == MetalPixelFormat.Depth32Float
                    ? pass.DepthAttachment
                    : pass.ColorAttachments[0];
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
