using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;

namespace Adamantium.EngineTests;

/// <summary>A device factory for tests that never create a device.</summary>
internal sealed class DevicelessFactory : IGraphicsDeviceFactory
{
    public IGraphicsDevice Create(MainGraphicsDevice mainDevice, GraphicsDeviceType deviceType) =>
        throw new NotSupportedException();

    public IDescriptorManager CreateDescriptorManager(IGraphicsDevice device, DescriptorModel model) =>
        throw new NotSupportedException();

    public IDeviceMemoryAllocator CreateMemoryAllocator(IGraphicsDevice device) => throw new NotSupportedException();

    public IEffectPassShaderCache CreateEffectPassShaderCache(IGraphicsDevice device) =>
        throw new NotSupportedException();
}
