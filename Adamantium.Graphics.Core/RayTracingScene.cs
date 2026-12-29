using System;

namespace Adamantium.Graphics.Core;

/// <summary>Copies of meshes where they stand, for the rays of a shader: put into an effect's
/// <c>RaytracingAccelerationStructure</c> as any other resource.</summary>
public sealed class RayTracingScene : GraphicsResource
{
    private RayTracingScene(IGraphicsDevice device, IRayTracingSceneImplementation implementation, string name)
        : base(device, name)
    {
        Implementation = implementation;
    }

    public IRayTracingSceneImplementation Implementation { get; }

    public override ulong DeviceMemoryBytes => Implementation.DeviceMemoryBytes;

    /// <summary>A scene with nothing in it until it is built.</summary>
    /// <exception cref="NotSupportedException">The device traces no rays
    /// (<see cref="IMainGraphicsDevice.IsRayTracingEnabled"/>).</exception>
    public static RayTracingScene New(IGraphicsDevice device, string name = "") =>
        new(device, device.CreateRayTracingSceneImplementation(), name);

    /// <summary>Takes <paramref name="instances"/> in place of those before: within a frame, or a compute recorded
    /// aside, for the passes after it. A frame broken off takes this with it: the next one builds the scene again.
    /// </summary>
    public void Build(ReadOnlySpan<RayTracingInstance> instances) => Implementation.Build(instances);

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            Implementation.Dispose();
        }

        base.Dispose(disposeManagedResources);
    }
}
