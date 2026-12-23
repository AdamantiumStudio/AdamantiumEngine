using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Vulkan;

/// <summary>What a shader samples for a texture nobody bound: red in Debug to show the miss, else clear.</summary>
internal sealed class FallbackTextures(IGraphicsDevice device) : IDisposable
{
    private const uint CubeFaces = 6;

    private readonly Lock _sync = new();
    private readonly Dictionary<(TextureDimension Dimension, bool IsArrayed), ITexture> _textures = [];

    /// <summary>The one a parameter of this type reads: Vulkan wants a view of the kind declared.</summary>
    public ITexture GetFor(EffectParameterType type, bool isArrayed) => Get(type switch
    {
        EffectParameterType.SampledImage1D => TextureDimension.Texture1D,
        EffectParameterType.SampledImage3D => TextureDimension.Texture3D,
        EffectParameterType.SampledImageCube => TextureDimension.TextureCube,
        _ => TextureDimension.Texture2D
    }, isArrayed);

    /// <summary>The one read in place of <paramref name="texture"/>, which is gone.</summary>
    public ITexture GetFor(ITexture texture)
    {
        var (dimension, layers) = (texture.Description.Dimension, texture.Description.ArrayLayers);
        return Get(dimension, layers > (dimension == TextureDimension.TextureCube ? CubeFaces : 1));
    }

    public void Dispose()
    {
        lock (_sync)
        {
            foreach (var texture in _textures.Values)
            {
                texture.Dispose();
            }

            _textures.Clear();
        }
    }

    private ITexture Get(TextureDimension dimension, bool isArrayed)
    {
        lock (_sync)
        {
            if (!_textures.TryGetValue((dimension, isArrayed), out var texture))
            {
                texture = Create(dimension, isArrayed);
                _textures.Add((dimension, isArrayed), texture);
            }

            return texture;
        }
    }

    private ITexture Create(TextureDimension dimension, bool isArrayed)
    {
#if DEBUG
        const uint size = 4;
        byte[] texel = [255, 0, 0, 255];
#else
        const uint size = 1;
        byte[] texel = [0, 0, 0, 0];
#endif
        var height = dimension == TextureDimension.Texture1D ? 1 : size;

        // A texture's view is of an array when it has more layers than one of its kind: two of them, then.
        var layers = (isArrayed ? 2u : 1) * (dimension == TextureDimension.TextureCube ? CubeFaces : 1);
        var pixels = Enumerable.Repeat(texel, (int)(size * height)).SelectMany(one => one).ToArray();
        return device.CreateTextureArray(new TextureDescription
        {
            Width = size,
            Height = height,
            Depth = 1,
            ArrayLayers = layers,
            MipLevels = 1,
            Samples = MSAALevel.None,
            Format = PixelFormat.R8G8B8A8_UNORM,
            InitialLayout = TextureLayout.Undefined,
            DesiredImageLayout = TextureLayout.ShaderRead,
            ImageAspect = TextureAspects.Color,
            ImageTiling = TextureTiling.Optimal,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDestination,
            Dimension = dimension
        }, Enumerable.Repeat(pixels, (int)layers).ToArray());
    }
}
