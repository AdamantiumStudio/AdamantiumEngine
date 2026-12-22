using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Vulkan.Core;
using Serilog;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The Vulkan device of one graphics card: its logical device, queues and what its render devices
/// share.</summary>
internal sealed class VulkanMainGraphicsDevice : DisposableBase, IMainGraphicsDevice
{
    private uint _availableComputeQueueIndex;

    private int[] _graphicsQueueHolders;

    private object[] _graphicsQueueLocks;

    private readonly object _queueLeaseLock = new();

    /// <summary>Held by each device made from this one around its frame's submit and its single-time scopes: they record
    /// and submit from different threads, on shared queues.</summary>
    public Lock SubmissionLock { get; } = new();

    private int _lost;

    private readonly List<IGraphicsDevice> graphicsDevices;

    private readonly Dictionary<Guid, VulkanGraphicsDevice> deviceMap;

    public uint BuffersCount { get; }

    private long _imageBytes;
    private long _stagingBytes;

    /// <summary>The bytes the images of textures made on this device hold now, counted where they are allocated and freed -
    /// whichever wrapper made them, and whether or not it still lists them.</summary>
    public long ImageBytes => Interlocked.Read(ref _imageBytes);

    /// <summary>The bytes the staging buffers textures keep for reading back hold now, counted like <see cref="ImageBytes"/>.</summary>
    public long StagingBytes => Interlocked.Read(ref _stagingBytes);

    /// <summary>Counts <paramref name="bytes"/> of image memory allocated, or freed when negative; for the texture code.</summary>
    public void CountImageBytes(long bytes) => Interlocked.Add(ref _imageBytes, bytes);

    /// <summary>Counts <paramref name="bytes"/> of staging memory allocated, or freed when negative; for the texture code.</summary>
    public void CountStagingBytes(long bytes) => Interlocked.Add(ref _stagingBytes, bytes);

    public bool EnableDynamicRendering { get; }

    /// <summary>True when VK_EXT_device_fault was enabled, so a device-lost can be queried for its real cause.</summary>
    public bool DeviceFaultSupported { get; private set; }

    /// <summary>True when the tessellationShader feature was enabled: passes may run hull and domain shaders, and every
    /// graphics pass binds those stages, empty when it has none.</summary>
    public bool IsTessellationEnabled { get; private set; }

    /// <summary>True when the depthClamp feature was enabled, so a draw may set
    /// <c>DepthClampEnable</c>: drawn past the far plane, held at the farthest depth.</summary>
    public bool IsDepthClampEnabled { get; private set; }

    /// <summary>True when the depthBiasClamp feature was enabled, so a draw's <c>DepthBiasClamp</c> caps its bias;
    /// otherwise the cap is ignored.</summary>
    public bool IsDepthBiasClampEnabled { get; private set; }

    /// <summary>True when the fillModeNonSolid feature was enabled, so a wireframe draws its polygons as lines; otherwise
    /// they are filled.</summary>
    public bool IsFillModeNonSolidEnabled { get; private set; }

    /// <summary>True when multiDrawIndirect and drawIndirectFirstInstance were enabled: one indirect draw may issue up to
    /// <see cref="MaxDrawIndirectCount"/> draws, each naming its own first instance.</summary>
    public bool IsMultiDrawIndirectEnabled { get; private set; }

    /// <summary>The most draws one indirect draw may issue: the device's limit when multi-draw is enabled, else one.</summary>
    public uint MaxDrawIndirectCount { get; private set; } = 1;

    /// <summary>True when VK_EXT_mesh_shader's meshShader feature was enabled: passes may run mesh shaders, and every
    /// graphics pass binds the mesh stage, empty when it has none.</summary>
    public bool IsMeshShaderEnabled { get; private set; }

    /// <summary>True when VK_EXT_mesh_shader's taskShader feature was enabled, as <see cref="IsMeshShaderEnabled"/> is for
    /// the task stage.</summary>
    public bool IsTaskShaderEnabled { get; private set; }

    public VulkanInstance VulkanInstance { get; private set; }

    public VulkanGraphicsAdapter GraphicsAdapter { get; private set; }

    GraphicsAdapter IMainGraphicsDevice.GraphicsAdapter => GraphicsAdapter;

    public VulkanGraphicsDevice ResourceLoaderDevice { get; private set; }

    IGraphicsDevice IMainGraphicsDevice.ResourceLoaderDevice => ResourceLoaderDevice;

    public ShaderHotReload ShaderHotReload { get; } = new();

    // Deferred disposal for every GPU resource of this logical device, held until every drawing wrapper has retired
    // the frames in flight at hand-over: the wrappers share one VkDevice and share resources.
    private readonly List<(IDisposable Resource, IGraphicsDevice[] Devices, ulong[] Due)> _retired = [];
    private readonly object _retireSync = new();
    private readonly HashSet<IGraphicsDevice> _idle = [];

    /// <summary>Hand a GPU resource over for disposal once no submitted work can still reference it.</summary>
    public void RetireResource(IDisposable resource)
    {
        if (resource == null)
        {
            return;
        }

        (resource as GraphicsResource)?.MarkRetired();
        lock (_retireSync)
        {
            var devices = graphicsDevices.ToArray();
            var due = new ulong[devices.Length];
            for (var i = 0; i < devices.Length; i++)
            {
                // Each begin waits on the fence of the frame MaxFramesInFlight back.
                due[i] = devices[i].FrameTicket + devices[i].MaxFramesInFlight + 1;
            }

            _retired.Add((resource, devices, due));
        }
    }

    /// <summary>Adds the drawing wrappers made on this device to <paramref name="into"/>, as they are at this moment -
    /// safe while another thread makes or disposes one.</summary>
    public void CollectDevices(List<IGraphicsDevice> into)
    {
        lock (_retireSync)
        {
            into.AddRange(graphicsDevices);
        }
    }

    /// <summary>Called by a drawing wrapper as it begins a frame, once its own fence wait has returned.</summary>
    public void OnFrameStarted() => ReleaseRetired();

    /// <summary>Disposes what was retired and no frame can read any more: every wrapper has begun the frames it owed, or
    /// has none in flight. Called as frames begin, and between them by whoever draws while nothing does - what was
    /// retired just before a scene went still is otherwise held until something draws again.</summary>
    public void ReleaseRetired()
    {
        List<IDisposable> due = null;
        lock (_retireSync)
        {
            if (_retired.Count == 0)
            {
                return;
            }

            _idle.Clear();
            foreach (var device in graphicsDevices)
            {
                if (device.HasNoFramesInFlight)
                {
                    _idle.Add(device);
                }
            }

            for (var i = _retired.Count - 1; i >= 0; i--)
            {
                if (!IsDue(_retired[i].Devices, _retired[i].Due))
                {
                    continue;
                }

                (due ??= []).Add(_retired[i].Resource);
                _retired.RemoveAt(i);
            }
        }

        if (due == null)
        {
            return;
        }

        // One that fails to go must not keep the rest: they are off the list already.
        foreach (var resource in due)
        {
            try
            {
                resource.Dispose();
            }
            catch (Exception e)
            {
                Log.Logger.Error(e, "A retired {Resource} failed to dispose", resource.GetType().Name);
            }
        }
    }

    /// <summary>Disposes everything retired without waiting for frames; the caller must have waited the device idle.
    /// For teardown: what is retired after the last frame is otherwise never freed.</summary>
    public void FlushRetiredAfterIdle()
    {
        List<IDisposable> due;
        lock (_retireSync)
        {
            if (_retired.Count == 0)
            {
                return;
            }

            due = _retired.Select(r => r.Resource).ToList();
            _retired.Clear();
        }

        foreach (var resource in due)
        {
            resource.Dispose();
        }
    }

    // A wrapper that is gone, or one with no frame in flight, cannot be executing anything, so its vote is dropped.
    private bool IsDue(IGraphicsDevice[] devices, ulong[] due)
    {
        for (var i = 0; i < devices.Length; i++)
        {
            if (graphicsDevices.Contains(devices[i]) && !_idle.Contains(devices[i]) && devices[i].FrameTicket < due[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The descriptor heap or the descriptor sets, as <see cref="DescriptorModel"/> chose: one per logical device,
    /// shared by every render-device wrapper.</summary>
    public VulkanDescriptorManager DescriptorManager { get; private set; }

    IDescriptorManager IMainGraphicsDevice.DescriptorManager => DescriptorManager;

    /// <summary>The shaders of effect passes, made once for a pass's data and shared by every effect of that data on
    /// the render devices.</summary>
    public IEffectPassShaderCache EffectPassShaders { get; private set; }

    /// <summary>The rings of frames in memory of the process the surfaces show, each opened once for every size its
    /// frames come in.</summary>
    public ImportedFrameRings ImportedFrameRings { get; } = new();

    // Shared like the heap, so no render device grabs its own BAR block. Created on first use.
    private IDeviceMemoryAllocator _memoryAllocator;
    public IDeviceMemoryAllocator MemoryAllocator =>
        _memoryAllocator ??= new DeviceMemoryAllocator(ResourceLoaderDevice);

    public ulong MemoryBlockBytes => MemoryAllocator.BytesInBlocks;

    public Device LogicalDevice { get; private set; }

    // How many allocations are still to be refused; see RefuseMemory.
    private int _allocationsToRefuse;

    /// <summary>Allocates GPU memory, the one way every buffer and image of the device takes it - refused with
    /// <see cref="Result.ErrorOutOfDeviceMemory"/> while <see cref="RefuseMemory"/> says so.</summary>
    public Result AllocateMemory(MemoryAllocateInfo info, out DeviceMemory memory)
    {
        if (TakeRefusal())
        {
            memory = default;
            return Result.ErrorOutOfDeviceMemory;
        }

        return LogicalDevice.AllocateMemory(info, null, out memory);
    }

    /// <summary>For tests: after <paramref name="after"/> allocations of GPU memory are given, the next
    /// <paramref name="allocations"/> - a buffer's place in a block as much as a block of its own, an image's memory -
    /// are refused as a GPU whose memory another application holds refuses them; 0 gives memory again. How a recovery
    /// from a full GPU - halfway through what a frame makes - is tested without filling the GPU.</summary>
    public void RefuseMemory(int allocations, int after = 0)
    {
        Volatile.Write(ref _allocationsToAllow, Math.Max(0, after));
        Volatile.Write(ref _allocationsToRefuse, Math.Max(0, allocations));
    }

    // How many allocations are still to be given before RefuseMemory's refusals begin.
    private int _allocationsToAllow;

    /// <summary>Whether this allocation is one <see cref="RefuseMemory"/> said to refuse - counted as refused. Asked by
    /// whatever hands out GPU memory, before it does.</summary>
    public bool TakeRefusal()
    {
        if (Volatile.Read(ref _allocationsToRefuse) == 0)
        {
            return false;
        }

        if (Interlocked.Decrement(ref _allocationsToAllow) >= 0)
        {
            return false;
        }

        Volatile.Write(ref _allocationsToAllow, 0);
        var left = Volatile.Read(ref _allocationsToRefuse);
        while (left > 0)
        {
            var seen = Interlocked.CompareExchange(ref _allocationsToRefuse, left - 1, left);
            if (seen == left)
            {
                return true;
            }

            left = seen;
        }

        return false;
    }

    public uint AvailableQueuesCount { get; private set; }

    public QueueFamilyContainer QueueFamilyContainer { get; private set; }

    public GraphicsSettings Settings { get; }

    /// <summary>How shaders reach their resources on this device: the heap, or descriptor sets where the device has no
    /// heap or the settings ask for sets.</summary>
    public DescriptorModel DescriptorModel { get; private set; }

    private static readonly Dictionary<string, string> OptionalExtensionInstancePrerequisites = new()
    {
        [Constants.VK_KHR_SWAPCHAIN_MAINTENANCE_1_EXTENSION_NAME] = Constants.VK_KHR_SURFACE_MAINTENANCE_1_EXTENSION_NAME,
        [Constants.VK_EXT_SWAPCHAIN_MAINTENANCE_1_EXTENSION_NAME] = Constants.VK_EXT_SURFACE_MAINTENANCE_1_EXTENSION_NAME,
    };

    /// <summary>Device extensions this device actually enabled: the required ones plus the supported optional ones.</summary>
    public IReadOnlySet<string> EnabledDeviceExtensions { get; private set; } = new HashSet<string>();

    public bool IsExtensionEnabled(string extension) => EnabledDeviceExtensions.Contains(extension);

    /// <summary>A present fence per present, present-mode changes without a rebuild, defined scaling on resize. The
    /// extension (KHR or EXT) and the feature both have to be there.</summary>
    public bool SupportsSwapchainMaintenance =>
        GraphicsAdapter.SupportsSwapchainMaintenance1
        && (IsExtensionEnabled(Constants.VK_KHR_SWAPCHAIN_MAINTENANCE_1_EXTENSION_NAME)
            || IsExtensionEnabled(Constants.VK_EXT_SWAPCHAIN_MAINTENANCE_1_EXTENSION_NAME));

    /// <summary>Whether a render pass can draw and execute recorded secondary command buffers in the same instance.</summary>
    public bool SupportsRecordedCommands =>
        GraphicsAdapter.SupportsMaintenance7 && IsExtensionEnabled(Constants.VK_KHR_MAINTENANCE_7_EXTENSION_NAME);

    internal Fence[] InFlightFences { get; private set; }

    public uint CurrentFrame { get; private set; }

    public IReadOnlyList<IGraphicsDevice> GraphicsDevices
    {
        get
        {
            lock (_retireSync)
            {
                return graphicsDevices.ToArray();
            }
        }
    }

    public bool IsInDebugMode
    {
        get => VulkanInstance.IsInDebugMode;
        set => VulkanInstance.IsInDebugMode = value;
    }

    private VulkanMainGraphicsDevice(GraphicsSettings settings, VulkanSettings vulkanSettings, string name,
        bool enableDebug)
    {
        graphicsDevices = new List<IGraphicsDevice>();
        deviceMap = new Dictionary<Guid, VulkanGraphicsDevice>();
        EnableDynamicRendering = true;
        Settings = settings;
        VulkanInstance = VulkanInstance.Create(name, enableDebug, vulkanSettings);
        GraphicsAdapter = VulkanInstance.MainGraphicsAdapter;
        QueueFamilyContainer = GraphicsAdapter.FindQueueFamilies();
        BuffersCount = settings.FramesInFlight;
        CreateLogicalDevice();
        unsafe
        {
            if (LogicalDevice != null)
            {
                Log.Logger.Debug(
                    $"Main device created. Vulkan Instance addr: {VulkanInstance.NativePointer} LogicalDevice addr: {new IntPtr(LogicalDevice.NativePointer)}");
            }
        }

        ResourceLoaderDevice = VulkanGraphicsDevice.Create(this, GraphicsDeviceType.ResourceLoader);
        DescriptorManager = DescriptorModel == DescriptorModel.Sets
            ? new DescriptorSetManager(ResourceLoaderDevice)
            : new DescriptorHeapManager(ResourceLoaderDevice);
        EffectPassShaders = new EffectPassShaderCache(ResourceLoaderDevice);
    }

    public void RemoveDevice(IGraphicsDevice device)
    {
        if (device == null)
        {
            return;
        }

        // Only a render device of this one: not the resource loader, nor one of another card or already let go of.
        lock (_retireSync)
        {
            if (!deviceMap.TryGetValue(device.DeviceId, out var own) || !ReferenceEquals(own, device))
            {
                return;
            }

            deviceMap.Remove(device.DeviceId);
            graphicsDevices.Remove(device);
        }

        device.Dispose();
    }

    public void RemoveDeviceById(Guid deviceId)
    {
        VulkanGraphicsDevice device;
        lock (_retireSync)
        {
            if (!deviceMap.TryGetValue(deviceId, out device)) return;

            deviceMap.Remove(deviceId);
            graphicsDevices.Remove(device);
        }

        device?.Dispose();
    }

    public IGraphicsDevice GetDeviceById(Guid deviceId)
    {
        lock (_retireSync)
        {
            return deviceMap.GetValueOrDefault(deviceId);
        }
    }

    /// <summary>This card's device <paramref name="device"/> is; throws for a device of another card.</summary>
    public VulkanGraphicsDevice DeviceOf(IGraphicsDevice device)
    {
        if (device != null && ReferenceEquals(device, ResourceLoaderDevice))
        {
            return ResourceLoaderDevice;
        }

        lock (_retireSync)
        {
            if (device != null && deviceMap.TryGetValue(device.DeviceId, out var own) && ReferenceEquals(own, device))
            {
                return own;
            }
        }

        throw new ArgumentException("The device is not one of this graphics card's.", nameof(device));
    }

    public IGraphicsDevice UpdateDevice(Guid deviceId)
    {
        VulkanGraphicsDevice device;
        lock (_retireSync)
        {
            if (!deviceMap.TryGetValue(deviceId, out device)) return null;

            deviceMap.Remove(deviceId);
            graphicsDevices.Remove(device);
        }

        device?.Dispose();
        return CreateRenderDevice();
    }

    private void CreateLogicalDevice()
    {
        var queueFamilies = GraphicsAdapter.Adapter.GetQueueFamilyProperties();

        for (int i = 0; i < queueFamilies.Length; ++i)
        {
            Serilog.Log.Logger.Debug("Queue family {Family}. QueueFlags: {Flags}. Queue count: {Count}", i,
                queueFamilies[i].QueueFlags, queueFamilies[i].QueueCount);
        }

        var graphicsQueues = queueFamilies.FirstOrDefault(x => x.QueueFlags.HasFlag(QueueFlagBits.GraphicsBit));
        AvailableQueuesCount = graphicsQueues?.QueueCount ?? 0;
        var computeQueues = queueFamilies.FirstOrDefault(x => x.QueueFlags.HasFlag(QueueFlagBits.ComputeBit));
        var computeQueuesCount = computeQueues?.QueueCount ?? 0;

        Serilog.Log.Logger.Debug("{Count} queues available for graphics", AvailableQueuesCount);
        Serilog.Log.Logger.Debug("{Count} queues available for compute", computeQueuesCount);
        var queuePriorities = new float[AvailableQueuesCount];
        _graphicsQueueHolders = new int[AvailableQueuesCount];
        _graphicsQueueLocks = new object[AvailableQueuesCount];
        for (var i = 0; i < queuePriorities.Length; i++)
        {
            queuePriorities[i] = 1.0f;
            _graphicsQueueLocks[i] = new object();
        }

        var graphicsFamily = QueueFamilyContainer.GetFamilyInfo(QueueFlagBits.GraphicsBit);

        var queueInfos = new List<DeviceQueueCreateInfo>();
        var queueCreateInfo = new DeviceQueueCreateInfo();
        queueCreateInfo.QueueFamilyIndex = graphicsFamily.FamilyIndex;
        queueCreateInfo.QueueCount = AvailableQueuesCount;
        queueCreateInfo.PQueuePriorities = queuePriorities;
        queueInfos.Add(queueCreateInfo);

        var apiVersion = GraphicsAdapter.AdapterProperties.ApiVersion;
        if (apiVersion < Constants.VK_MAKE_API_VERSION(0, 1, 4, 0))
        {
            throw new NotSupportedException(
                $"{GraphicsAdapter.Name} supports Vulkan {apiVersion >> 22}.{(apiVersion >> 12) & 0x3FF}; " +
                "the engine needs Vulkan 1.4. Choose another adapter or update drivers");
        }

        uint propCount = 0;
        GraphicsAdapter.Adapter.EnumerateDeviceExtensionProperties(null, ref propCount, null);
        var supportedDeviceExtensions = new ExtensionProperties[propCount];
        GraphicsAdapter.Adapter.EnumerateDeviceExtensionProperties(null, ref propCount, supportedDeviceExtensions);

        var availableDeviceExtensions = supportedDeviceExtensions.Select(x => x.ExtensionName).ToArray();
        var hasHeap = GraphicsAdapter.SupportsDescriptorHeap;
        DescriptorModel = Settings.DescriptorModel switch
        {
            DescriptorModel.Heap when !hasHeap => throw new ExtensionNotSupportedException(
                GraphicsAdapter.Name, [Constants.VK_EXT_DESCRIPTOR_HEAP_EXTENSION_NAME]),
            DescriptorModel.Auto => hasHeap ? DescriptorModel.Heap : DescriptorModel.Sets,
            var asked => asked
        };

        var finalDeviceExtensions = new List<string>();
        var requiredExtensions = VulkanInstance.Settings.DeviceExtensions;
        foreach (var extension in requiredExtensions.Distinct())
        {
            if (availableDeviceExtensions.Contains(extension))
            {
                finalDeviceExtensions.Add(extension);
            }
        }

        var missing = requiredExtensions.Except(finalDeviceExtensions).ToArray();
        if (missing.Length > 0)
        {
            throw new ExtensionNotSupportedException(GraphicsAdapter.Name, missing);
        }

        foreach (var extension in VulkanInstance.Settings.OptionalDeviceExtensions)
        {
            if (availableDeviceExtensions.Contains(extension) && !finalDeviceExtensions.Contains(extension)
                                                              && (!OptionalExtensionInstancePrerequisites.TryGetValue(extension, out var instanceExtension)
                                                                  || VulkanInstance.IsExtensionEnabled(instanceExtension)))
            {
                finalDeviceExtensions.Add(extension);
            }
        }

        if (GraphicsAdapter.SupportsMeshShaders && !finalDeviceExtensions.Contains(Constants.VK_EXT_MESH_SHADER_EXTENSION_NAME))
        {
            finalDeviceExtensions.Add(Constants.VK_EXT_MESH_SHADER_EXTENSION_NAME);
        }

        if (DescriptorModel == DescriptorModel.Sets)
        {
            finalDeviceExtensions.Remove(Constants.VK_EXT_DESCRIPTOR_HEAP_EXTENSION_NAME);
        }
        else if (!finalDeviceExtensions.Contains(Constants.VK_EXT_DESCRIPTOR_HEAP_EXTENSION_NAME))
        {
            finalDeviceExtensions.Add(Constants.VK_EXT_DESCRIPTOR_HEAP_EXTENSION_NAME);
        }

        EnabledDeviceExtensions = new HashSet<string>(finalDeviceExtensions, StringComparer.Ordinal);

        var vulkan11Features = new PhysicalDeviceVulkan11Features
        {
            ShaderDrawParameters = true,
            SamplerYcbcrConversion = GraphicsAdapter.SupportsYCbCrConversion,
        };

        var vulkan12Features = new PhysicalDeviceVulkan12Features
        {
            TimelineSemaphore = true,
            BufferDeviceAddress = true,
            SamplerMirrorClampToEdge = true,
            ScalarBlockLayout = true,
            StorageBuffer8BitAccess = true,
            ShaderInt8 = true,
            RuntimeDescriptorArray = true,
            ShaderSampledImageArrayNonUniformIndexing = true,
            // Every layer of a picture drawn at once, the vertex shader telling each instance its layer.
            ShaderOutputLayer = true,
        };
        if (DescriptorModel == DescriptorModel.Sets)
        {
            vulkan12Features.DescriptorBindingSampledImageUpdateAfterBind = true;
            vulkan12Features.DescriptorBindingUpdateUnusedWhilePending = true;
            vulkan12Features.DescriptorBindingPartiallyBound = true;
            vulkan12Features.DescriptorBindingVariableDescriptorCount = true;
        }

        var vulkan13Features = new PhysicalDeviceVulkan13Features
        {
            Synchronization2 = true,
            DynamicRendering = true,
            ShaderDemoteToHelperInvocation = true,
        };

        var features14 = new PhysicalDeviceVulkan14Features
        {
            HostImageCopy = GraphicsAdapter.SupportsHostImageCopy,
            PushDescriptor = DescriptorModel == DescriptorModel.Sets
        };

        var deviceFeatures2 = GraphicsAdapter.Adapter.GetPhysicalDeviceFeatures2();

        deviceFeatures2.PNext = vulkan11Features;
        vulkan11Features.PNext = vulkan12Features;
        vulkan12Features.PNext = vulkan13Features;
        vulkan13Features.PNext = features14;
        if (SupportsRecordedCommands)
        {
            vulkan13Features.PNext = new PhysicalDeviceMaintenance7FeaturesKHR { Maintenance7 = true, PNext = features14 };
        }

        List<object> tail = [];
        if (EnableDynamicRendering && finalDeviceExtensions.Contains(Constants.VK_EXT_SHADER_OBJECT_EXTENSION_NAME))
        {
            tail.Add(new PhysicalDeviceShaderObjectFeaturesEXT { ShaderObject = true });
        }

        if (DescriptorModel == DescriptorModel.Heap)
        {
            tail.Add(new PhysicalDeviceDescriptorHeapFeaturesEXT { DescriptorHeap = true });
        }

        IsMeshShaderEnabled = GraphicsAdapter.SupportsMeshShaders;
        IsTaskShaderEnabled = GraphicsAdapter.SupportsTaskShaders;
        if (IsMeshShaderEnabled)
        {
            tail.Add(new PhysicalDeviceMeshShaderFeaturesEXT { MeshShader = true, TaskShader = IsTaskShaderEnabled });
        }

        if (finalDeviceExtensions.Contains(Constants.VK_EXT_DEVICE_FAULT_EXTENSION_NAME))
        {
            tail.Add(new PhysicalDeviceFaultFeaturesEXT { DeviceFault = true });
            DeviceFaultSupported = true;
        }

        if (SupportsSwapchainMaintenance)
        {
            tail.Add(new PhysicalDeviceSwapchainMaintenance1FeaturesKHR { SwapchainMaintenance1 = true });
        }

        object previous = features14;
        foreach (var next in tail)
        {
            Chain(previous, next);
            previous = next;
        }

        deviceFeatures2.Features.SamplerAnisotropy = true;
        deviceFeatures2.Features.ImageCubeArray = GraphicsAdapter.SupportsImageCubeArray;
        IsTessellationEnabled = GraphicsAdapter.SupportsTessellationShaders;
        deviceFeatures2.Features.TessellationShader = IsTessellationEnabled;
        IsDepthClampEnabled = GraphicsAdapter.SupportsDepthClamp;
        deviceFeatures2.Features.DepthClamp = IsDepthClampEnabled;
        IsDepthBiasClampEnabled = GraphicsAdapter.SupportsDepthBiasClamp;
        deviceFeatures2.Features.DepthBiasClamp = IsDepthBiasClampEnabled;
        IsFillModeNonSolidEnabled = GraphicsAdapter.SupportsFillModeNonSolid;
        deviceFeatures2.Features.FillModeNonSolid = IsFillModeNonSolidEnabled;
        IsMultiDrawIndirectEnabled = GraphicsAdapter.SupportsMultiDrawIndirect;
        deviceFeatures2.Features.MultiDrawIndirect = IsMultiDrawIndirectEnabled;
        deviceFeatures2.Features.DrawIndirectFirstInstance = IsMultiDrawIndirectEnabled;
        MaxDrawIndirectCount = IsMultiDrawIndirectEnabled ? GraphicsAdapter.AdapterProperties.Limits.MaxDrawIndirectCount : 1u;
        // The stroke expander's compute shader dereferences BDA pointers (uint64_t).
        deviceFeatures2.Features.ShaderInt64 = true;

        var createInfo = new DeviceCreateInfo();
        createInfo.QueueCreateInfoCount = (uint)queueInfos.Count;
        createInfo.PQueueCreateInfos = queueInfos.ToArray();
        createInfo.EnabledExtensionCount = (uint)finalDeviceExtensions.Count;
        createInfo.PEnabledExtensionNames = finalDeviceExtensions.ToArray();
        createInfo.PNext = deviceFeatures2;

        LogicalDevice = GraphicsAdapter.Adapter.CreateDevice(createInfo);
        var fenceInfo = new FenceCreateInfo();
        fenceInfo.Flags = FenceCreateFlagBits.SignaledBit;
        InFlightFences ??= LogicalDevice.CreateFences(fenceInfo, BuffersCount);
    }

    private static void Chain(object feature, object next)
    {
        switch (feature)
        {
            case PhysicalDeviceVulkan14Features vulkan14:
                vulkan14.PNext = next;
                break;
            case PhysicalDeviceShaderObjectFeaturesEXT shaderObject:
                shaderObject.PNext = next;
                break;
            case PhysicalDeviceDescriptorHeapFeaturesEXT heap:
                heap.PNext = next;
                break;
            case PhysicalDeviceFaultFeaturesEXT fault:
                fault.PNext = next;
                break;
            case PhysicalDeviceMeshShaderFeaturesEXT meshShader:
                meshShader.PNext = next;
                break;
            default:
                throw new InvalidOperationException($"{feature.GetType().Name} is not chained before another feature.");
        }
    }

    /// <summary>True once the GPU has lost this device: nothing it is asked to do runs any more, and only a new device
    /// draws again.</summary>
    public bool IsLost => Volatile.Read(ref _lost) != 0;

    /// <summary>Raised once, on whichever thread first finds the device lost.</summary>
    public event Action Lost;

    /// <summary>Hands back <paramref name="result"/> of a call to this device, reporting the device lost the first time a
    /// call says so.</summary>
    public Result Observe(Result result)
    {
        if (result == Result.ErrorDeviceLost && Interlocked.Exchange(ref _lost, 1) == 0)
        {
            Log.Logger.Error($"The GPU lost the device; a new one has to be made.{DescribeFault()}");
            Lost?.Invoke();
        }

        return result;
    }

    /// <summary>What the driver says made the device lost (VK_EXT_device_fault): its description, the faulting
    /// addresses and the vendor's records; or why it cannot say. Never throws.</summary>
    public string DescribeFault()
    {
        try
        {
            if (!DeviceFaultSupported)
            {
                return "\nGPU device fault: VK_EXT_device_fault was NOT enabled on this device";
            }

            // Incomplete: the driver filled what was asked for and held back the vendor blob not asked for.
            var faultResult = LogicalDevice.GetDeviceFaultInfoEXT(out var fault);
            if (faultResult != Result.Success && faultResult != Result.Incomplete)
            {
                return $"\nGPU device fault: GetDeviceFaultInfoEXT returned {faultResult}";
            }

            if (fault == null)
            {
                return "\nGPU device fault: GetDeviceFaultInfoEXT succeeded but reported nothing";
            }

            var sb = new System.Text.StringBuilder($"\nGPU device fault (VK_EXT_device_fault): \"{fault.Description}\"");
            var addresses = fault.PAddressInfos.Span;
            for (var i = 0; i < addresses.Length; i++)
            {
                var a = addresses[i];
                sb.Append($"\n  - {a.AddressType}: address 0x{(ulong)a.ReportedAddress:X} (precision 0x{(ulong)a.AddressPrecision:X})");
            }

            var vendors = fault.PVendorInfos.Span;
            for (var i = 0; i < vendors.Length; i++)
            {
                var v = vendors[i];
                sb.Append($"\n  - vendor \"{v.Description}\": code=0x{v.VendorFaultCode:X} data=0x{v.VendorFaultData:X}");
            }

            return sb.ToString();
        }
        catch (Exception e)
        {
            return $"\nGPU device fault: querying it threw {e.GetType().Name}: {e.Message}";
        }
    }

    /// <summary>Waits until the device has finished all its work. Vulkan has every queue of the device externally
    /// synchronized meanwhile, so each queue's lock is held, taken in queue order.</summary>
    public Result DeviceWaitIdle()
    {
        return LogicalDevice == null ? Result.Success : Observe(WaitIdleHoldingQueuesFrom(0));
    }

    void IMainGraphicsDevice.WaitIdle() => DeviceWaitIdle();

    void IMainGraphicsDevice.ReportLost() => Observe(Result.ErrorDeviceLost);

    private Result WaitIdleHoldingQueuesFrom(int index)
    {
        if (index == _graphicsQueueLocks.Length)
        {
            return LogicalDevice.DeviceWaitIdle();
        }

        lock (_graphicsQueueLocks[index])
        {
            return WaitIdleHoldingQueuesFrom(index + 1);
        }
    }

    public VulkanGraphicsDevice CreateRenderDevice()
    {
        var renderDevice = VulkanGraphicsDevice.Create(this, GraphicsDeviceType.Rendering);
        lock (_retireSync)
        {
            deviceMap.Add(renderDevice.DeviceId, renderDevice);
            graphicsDevices.Add(renderDevice);
        }

        renderDevice.Disposing += (_, _) => Unregister(renderDevice);
        return renderDevice;
    }

    IGraphicsDevice IMainGraphicsDevice.CreateRenderDevice() => CreateRenderDevice();

    private void Unregister(IGraphicsDevice device)
    {
        lock (_retireSync)
        {
            deviceMap.Remove(device.DeviceId);
            graphicsDevices.Remove(device);
        }
    }

    public static VulkanMainGraphicsDevice Create(GraphicsSettings settings, VulkanSettings vulkanSettings, string name,
        bool enableDebug)
    {
        return new(settings, vulkanSettings, name, enableDebug);
    }

    /// <summary>Leases the graphics queue the fewest devices hold, so a queue is shared only once every one is taken.
    /// Vulkan leaves a queue's synchronization to its users: every submit and present on it goes under
    /// <paramref name="queueLock"/>. Give it back with <see cref="ReturnGraphicsQueue"/>.</summary>
    public Queue LeaseGraphicsQueue(out uint index, out object queueLock)
    {
        lock (_queueLeaseLock)
        {
            index = 0;
            for (var i = 1u; i < _graphicsQueueHolders.Length; i++)
            {
                if (_graphicsQueueHolders[i] < _graphicsQueueHolders[index])
                {
                    index = i;
                }
            }

            _graphicsQueueHolders[index]++;
        }

        queueLock = _graphicsQueueLocks[index];
        var graphicsFamily = QueueFamilyContainer.GetFamilyInfo(QueueFlagBits.GraphicsBit);
        return LogicalDevice.GetDeviceQueue(graphicsFamily.FamilyIndex, index);
    }

    /// <summary>Gives back a queue leased with <see cref="LeaseGraphicsQueue"/>.</summary>
    public void ReturnGraphicsQueue(uint index)
    {
        lock (_queueLeaseLock)
        {
            _graphicsQueueHolders[index]--;
        }
    }

    public Queue GetAvailableComputeQueue()
    {
        var computeFamily = QueueFamilyContainer.GetFamilyInfo(QueueFlagBits.ComputeBit);

        var queue = LogicalDevice.GetDeviceQueue(computeFamily.FamilyIndex, _availableComputeQueueIndex);
        _availableComputeQueueIndex++;
        if (_availableComputeQueueIndex >= computeFamily.Count)
        {
            _availableComputeQueueIndex = 0;
        }

        return queue;
    }

    public static implicit operator PhysicalDevice(VulkanMainGraphicsDevice device)
    {
        return device.GraphicsAdapter;
    }

    protected override void Dispose(bool disposeManaged)
    {
        // Never from the finalizer: the Vulkan objects it would destroy may be finalized already.
        if (!disposeManaged)
        {
            return;
        }

        Log.Logger.Debug("Start disposing main device");
        ShaderHotReload.Dispose();
        DeviceWaitIdle();
        ShaderHotReload.DisposeEffects();
        FlushRetiredAfterIdle();
        // A copy, taken under the lock: a device takes itself off this list as it is disposed.
        List<IGraphicsDevice> devices = [];
        CollectDevices(devices);
        foreach (var device in devices)
        {
            device?.Dispose();
        }

        // What the devices retired as they went.
        FlushRetiredAfterIdle();
        lock (_retireSync)
        {
            graphicsDevices.Clear();
            deviceMap.Clear();
        }

        EffectPassShaders?.Dispose();
        EffectPassShaders = null;

        // The heap's buffers were allocated through the resource-loader device, so they go first.
        DescriptorManager?.Dispose();
        DescriptorManager = null;

        ResourceLoaderDevice?.Dispose();
        ResourceLoaderDevice = null;

        // After every device returned its sub-ranges, before the logical device goes.
        _memoryAllocator?.Dispose();
        _memoryAllocator = null;

        if (InFlightFences != null)
        {
            foreach (var fence in InFlightFences) LogicalDevice?.DestroyFence(fence);
            InFlightFences = null;
        }

        LogicalDevice?.Dispose();
        LogicalDevice = null;
        VulkanInstance?.Dispose();
        VulkanInstance = null;
        _availableComputeQueueIndex = 0;
        Log.Logger.Debug("End disposing main device");
    }

    public void OnFrameFinished()
    {
        FrameFinished?.Invoke();
    }

    public event Action FrameFinished;
}