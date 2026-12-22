using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>A texture of another API, imported to be copied from.</summary>
internal sealed class ImportedTexture(IGraphicsDevice device, TextureDescription description,
    Func<Texture, ITextureImplementation> implementationOf, string name)
    : Texture(device, description, implementationOf, name);
