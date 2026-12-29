using System;
using System.Runtime.CompilerServices;
using Adamantium.Graphics.Core;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>The copies of meshes on Metal, built anew among what the frame draws and computes.</summary>
internal sealed class MetalRayTracingSceneImplementation(MetalGraphicsDevice device) : IRayTracingSceneImplementation
{
    private const uint SeenByEveryRay = 0xFF;
    private const ulong Alignment = 64;

    private MetalRayStructure _structure;
    private MetalMemory _scratch;
    private bool _isDisposed;

    /// <summary>What shaders are given; before it is built, a scene of nothing.</summary>
    public ResourceID Id
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return _structure?.Id ?? device.MainDevice.StandIns.SceneId;
        }
    }

    public ulong DeviceMemoryBytes => (_structure?.Size ?? 0) + (_scratch?.Size ?? 0);

    public void Build(ReadOnlySpan<RayTracingInstance> instances)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        // Opened first: outside a frame it refuses, with nothing made yet.
        var commands = device.OpenTransfers();
        using var pool = AutoreleasePool.Create();
        using var descriptor = Describe((uint)instances.Length, Upload(instances));
        MakeRoom(device.MainDevice.Device.AccelerationStructureSizes(descriptor));
        commands.BuildAccelerationStructure(_structure.Handle, descriptor,
            new BufferRange { BufferAddress = _scratch.Address, Length = _scratch.Size });
    }

    public void Dispose()
    {
        _isDisposed = true;
        _structure?.Dispose();
        _structure = null;
        _scratch?.Dispose();
        _scratch = null;
    }

    /// <summary>A scene of <paramref name="count"/> copies described in <paramref name="copies"/>, which Metal wants
    /// even where there are none.</summary>
    public static InstanceAccelerationStructureDescriptor Describe(uint count, BufferRange copies) => new()
    {
        InstanceCount = count, InstanceDescriptorBuffer = copies,
        InstanceDescriptorType = AccelerationStructureInstanceDescriptorType.Indirect,
        InstanceDescriptorStride = (ulong)Unsafe.SizeOf<IndirectAccelerationStructureInstanceDescriptor>()
    };

    private static IndirectAccelerationStructureInstanceDescriptor Describe(in RayTracingInstance instance, uint id)
    {
        var world = instance.World;
        var described = new IndirectAccelerationStructureInstanceDescriptor
        {
            Options = instance.IsOpaque
                ? AccelerationStructureInstanceOptions.Opaque
                : AccelerationStructureInstanceOptions.NonOpaque,
            Mask = SeenByEveryRay, UserID = id, AccelerationStructureID = instance.Geometry.Metal.Structure.Id
        };
        // Metal's columns are the engine's rows: where each axis goes, and the place.
        ref var columns = ref described.TransformationMatrix.Columns;
        columns.item0 = new PackedFloat3 { X = world.M11, Y = world.M12, Z = world.M13 };
        columns.item1 = new PackedFloat3 { X = world.M21, Y = world.M22, Z = world.M23 };
        columns.item2 = new PackedFloat3 { X = world.M31, Y = world.M32, Z = world.M33 };
        columns.item3 = new PackedFloat3 { X = world.M41, Y = world.M42, Z = world.M43 };
        return described;
    }

    private unsafe BufferRange Upload(ReadOnlySpan<RayTracingInstance> instances)
    {
        var size = (ulong)(Math.Max(instances.Length, 1) *
                           Unsafe.SizeOf<IndirectAccelerationStructureInstanceDescriptor>());
        var (page, offset) = device.Pages.Allocate(size, Alignment);
        var memory = page.Metal.Memory;
        var described = new Span<IndirectAccelerationStructureInstanceDescriptor>(
            (void*)(memory.Contents + (nuint)offset), instances.Length);
        for (var i = 0; i < instances.Length; i++)
        {
            described[i] = Describe(instances[i], (uint)i);
        }

        return new BufferRange { BufferAddress = memory.Address + offset, Length = size };
    }

    /// <summary>Makes sure of the memory asked for, with half as much to spare: copies come one by one.</summary>
    private void MakeRoom(in AccelerationStructureSizes sizes)
    {
        // What it outgrows is retired, not disposed: the frame being recorded may trace the scene as it was.
        var main = device.MainDevice;
        if (_scratch == null || _scratch.Size < sizes.BuildScratchBufferSize)
        {
            var larger = main.AllocateMemory(sizes.BuildScratchBufferSize * 3 / 2);
            main.RetireResource(_scratch);
            _scratch = larger;
        }

        // Last, with nothing left to refuse: shaders are given it from here on, built or not.
        if (_structure == null || _structure.Size < sizes.AccelerationStructureSize)
        {
            var larger = new MetalRayStructure(main, sizes.AccelerationStructureSize * 3 / 2);
            main.RetireResource(_structure);
            _structure = larger;
        }
    }
}
