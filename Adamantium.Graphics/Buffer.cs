using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Extensions;
using Adamantium.Vulkan.Core;
using VulkanBuffer = Adamantium.Vulkan.Core.Buffer;

namespace Adamantium.Graphics
{
    /*
    Member VMA_ALLOCATION_CREATE_USER_DATA_COPY_STRING_BIT
    Preserved for backward compatibility. Consider using vmaSetAllocationName() instead.
    Member VMA_MEMORY_USAGE_CPU_COPY
    Obsolete, preserved for backward compatibility. Prefers not VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT.
    Member VMA_MEMORY_USAGE_CPU_ONLY
    Obsolete, preserved for backward compatibility. Guarantees VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT and VK_MEMORY_PROPERTY_HOST_COHERENT_BIT.
    Member VMA_MEMORY_USAGE_CPU_TO_GPU
    Obsolete, preserved for backward compatibility. Guarantees VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT, prefers VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT.
    Member VMA_MEMORY_USAGE_GPU_ONLY
    Obsolete, preserved for backward compatibility. Prefers VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT.
    Member VMA_MEMORY_USAGE_GPU_TO_CPU
    Obsolete, preserved for backward compatibility. Guarantees VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT, prefers VK_MEMORY_PROPERTY_HOST_CACHED_BIT.
    */
    
    public partial class Buffer : GraphicsResource, IBuffer
    {
        private VulkanBuffer VulkanBuffer;
        private DeviceMemoryAllocator.MemoryAllocation _allocation;

        private DeviceMemoryAllocator Allocator => ((VulkanGraphicsDevice)GraphicsDevice).MemoryAllocator;

        public override ulong DeviceMemoryBytes => _allocation?.Block == null ? 0 : _allocation.Size;

        public BufferUsageFlags Usage { get; private set; }

        public SharingMode SharingMode { get; private set; }

        public MemoryPropertyFlags MemoryFlags { get; private set; }

        public uint ElementSize { get; private set; }

        public ulong ElementCount { get; private set; }

        public ulong TotalSize => (ElementSize * ElementCount);

        /// <summary>
        /// Initializes a new instance of the <see cref="Adamantium.Graphics.Buffer" /> class.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="memoryFlags">Memory flags.</param>
        /// <param name="bufferFlags">Type of the buffer.</param>
        /// <param name="sharingMode">Sharing mode.</param>
        /// <param name="dataPointer">The data pointer.</param>
        protected Buffer(IGraphicsDevice device, 
            BufferUsageFlags bufferFlags, 
            DataPointer dataPointer,
            MemoryPropertyFlags memoryFlags, 
            SharingMode sharingMode) : base(device)
        {
            Usage = bufferFlags;
            MemoryFlags = memoryFlags;
            SharingMode = sharingMode;
            ElementSize = (uint)(dataPointer.Size / dataPointer.Count);
            ElementCount = dataPointer.Count;

            Build(() => Initialize(dataPointer));
        }

        protected Buffer(IGraphicsDevice device, 
            BufferCreateInfo description, 
            ulong count, 
            MemoryPropertyFlags memoryFlags) : 
            this(device, (BufferUsageFlags)description.Usage, description.Size, count, memoryFlags, description.SharingMode)
        {
        }

        protected Buffer(IGraphicsDevice device,
            BufferUsageFlags bufferFlags,
            ulong size,
            ulong count,
            MemoryPropertyFlags memoryFlags,
            SharingMode sharingMode) : base(device)
        {
            Usage = bufferFlags;
            MemoryFlags = memoryFlags;
            SharingMode = sharingMode;
            ElementSize = (uint)(size / count);
            ElementCount = count;

            Build(() =>
            {
                CreateBuffer(size,
                    BufferUsageFlags.TransferDst | Usage,
                    MemoryFlags,
                    out VulkanBuffer,
                    out _allocation);
                _deviceAddress = 0;
            });
        }

        private bool IsHostVisible => MemoryFlags.HasFlag(MemoryPropertyFlags.HostVisible);

        // A buffer that fails to be made gives back what it took and leaves the device's list of resources.
        private void Build(Action build)
        {
            try
            {
                build();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void UploadViaStaging(DataPointer dataPointer, ulong dstOffset)
        {
            CreateBuffer(dataPointer.Size, BufferUsageFlags.TransferSrc,
                MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent,
                out var stagingBuffer, out var stagingAllocation);
            try
            {
                UpdateBufferContent(stagingAllocation, dataPointer);
                CopyBuffer(stagingBuffer, VulkanBuffer, dataPointer.Size, dstOffset);
            }
            finally
            {
                GraphicsDevice.Destroy(stagingBuffer);
                Allocator.Free(stagingAllocation);
            }
        }

        private void Initialize(DataPointer dataPointer)
        {
            CreateBuffer(TotalSize, BufferUsageFlags.TransferDst | Usage, MemoryFlags, out VulkanBuffer, out _allocation);
            _deviceAddress = 0;
            if (IsHostVisible)
            {
                UpdateBufferContent(_allocation, dataPointer);
            }
            else
            {
                UploadViaStaging(dataPointer, 0);
            }
        }

        private unsafe void UpdateBufferContent(DeviceMemoryAllocator.MemoryAllocation allocation, DataPointer dataPointer, ulong offset = 0)
        {
            System.Buffer.MemoryCopy(dataPointer.Pointer.ToPointer(), (void*)(allocation.MappedBase + (nuint)offset),
                dataPointer.Size, dataPointer.Size);
        }

        private void CreateBuffer(ulong size, BufferUsageFlags usage, MemoryPropertyFlags memoryProperties, out VulkanBuffer buffer, out DeviceMemoryAllocator.MemoryAllocation allocation)
        {
            if ((usage & (BufferUsageFlags.StorageBuffer | BufferUsageFlags.UniformBuffer)) != 0)
            {
                usage |= BufferUsageFlags.ShaderDeviceAddress;
            }

            var bufferInfo = new BufferCreateInfo();
            bufferInfo.Size = size;
            bufferInfo.Usage = (BufferUsageFlagBits)usage;
            bufferInfo.SharingMode = SharingMode.Exclusive;

            var created = GraphicsDevice.LogicalDevice.CreateBuffer(bufferInfo);
            DeviceMemoryAllocator.MemoryAllocation allocated = null;
            try
            {
                var memoryRequirements = GraphicsDevice.LogicalDevice.GetBufferMemoryRequirements(created);
                if (!GraphicsDevice.Adapter.TryFindMemoryIndex(memoryRequirements.MemoryTypeBits, memoryProperties,
                        out var memoryTypeIndex) && memoryProperties.HasFlag(MemoryPropertyFlags.HostVisible))
                {
                    // Written through its mapping: never a type the host cannot see.
                    throw new NotSupportedException(
                        $"None of the memory types the buffer may take (0x{memoryRequirements.MemoryTypeBits:X}) is {memoryProperties}.");
                }

                allocated = Allocator.Allocate(
                    memoryRequirements.Size,
                    memoryRequirements.Alignment,
                    memoryTypeIndex,
                    memoryRequirements.MemoryTypeBits,
                    usage.HasFlag(BufferUsageFlags.ShaderDeviceAddress));

                var result = GraphicsDevice.LogicalDevice.BindBufferMemory(created, allocated.Memory, allocated.Offset);
                if (result != Result.Success)
                {
                    throw new GraphicsEngineException("Failed to bind buffer memory to buffer");
                }
            }
            catch
            {
                // Out of memory leaves nothing behind: neither the buffer nor what was allocated for it.
                GraphicsDevice.Destroy(created);
                Allocator.Free(allocated);
                throw;
            }

            buffer = created;
            allocation = allocated;
        }

        private void CopyBuffer(VulkanBuffer srcBuffer, VulkanBuffer dstBuffer, ulong size, ulong dstOffset = 0)
        {
            var commandBuffer = GraphicsDevice.BeginSingleTimeCommand();

            var copyRegion = new BufferCopy();
            copyRegion.Size = size;
            copyRegion.DstOffset = dstOffset;
            commandBuffer.CopyBuffer(srcBuffer, dstBuffer, 1, copyRegion);

            GraphicsDevice.EndSingleTimeCommand(commandBuffer);
        }

        public void CopyFrom(DataBuffer buffer, ulong offset = 0)
        {
            var pointer = new DataPointer
            {
                Pointer = buffer.DataPointer,
                Size = buffer.Size
            };
            SetData(pointer, offset);
        }

        /// <summary>
        /// Gets the content of this buffer to an array of data.
        /// </summary>
        /// <typeparam name="TData">The type of the T data.</typeparam>
        /// <remarks>
        /// This method is only working when called from the main thread that is accessing the main <see cref="IGraphicsDevice"/>.
        /// This method creates internally a staging resource if this texture is not already a staging resource, copies to it and map it to memory. Use method with explicit staging resource
        /// for optimal performances.</remarks>
        public TData[] GetData<TData>() where TData : struct
        {
            var toData = new TData[TotalSize / (ulong)Utilities.SizeOf<TData>()];
            GetData(toData);
            return toData;
        }

        /// <summary>
        /// Copies the content of this buffer from GPU memory to a structure on CPU memory.
        /// </summary>
        /// <typeparam name="TData">The type of the T data.</typeparam>
        /// <param name="toData">To data.</param>
        /// <exception cref="System.ArgumentException"><typeparamref name="TData"/> is larger than the buffer, or does not lie
        /// in native memory as in managed memory (<see cref="Utilities.IsCopiedAsIs{T}"/>).</exception>
        /// <exception cref="System.InvalidOperationException">The buffer is not host-visible.</exception>
        /// <remarks>
        /// This method is only working when called from the main thread that is accessing the main <see cref="IGraphicsDevice"/>.
        /// </remarks>
        public unsafe void GetData<TData>(ref TData toData) where TData : struct
        {
            RequireCopiedAsIs<TData>();
            // Pinned where it is: a GCHandle of the struct would pin a boxed copy, and the caller's would stay as it was.
            fixed (byte* pointer = &Unsafe.As<TData, byte>(ref toData))
            {
                GetData(new DataPointer((IntPtr)pointer, (ulong)Utilities.SizeOf<TData>()));
            }
        }

        /// <summary>
        /// Copies the content of this buffer from GPU memory to an array of data on CPU memory.
        /// </summary>
        /// <typeparam name="TData">The type of the T data.</typeparam>
        /// <param name="toData">To data.</param>
        /// <exception cref="System.ArgumentException"><paramref name="toData"/> is larger than the buffer, or
        /// <typeparamref name="TData"/> does not lie in native memory as in managed memory
        /// (<see cref="Utilities.IsCopiedAsIs{T}"/>).</exception>
        /// <exception cref="System.InvalidOperationException">The buffer is not host-visible.</exception>
        /// <remarks>
        /// This method is only working when called from the main thread that is accessing the main <see cref="IGraphicsDevice"/>.
        /// </remarks>
        public unsafe void GetData<TData>(TData[] toData) where TData : struct
        {
            RequireCopiedAsIs<TData>();
            fixed (byte* pointer = &Unsafe.As<TData, byte>(ref MemoryMarshal.GetArrayDataReference(toData)))
            {
                GetData(new DataPointer((IntPtr)pointer, (ulong)toData.Length * (ulong)Utilities.SizeOf<TData>()));
            }
        }

        /// <summary>
        /// Copies the content of this buffer from GPU memory to a CPU memory.
        /// </summary>
        /// <param name="toData">To data pointer.</param>
        /// <exception cref="System.ArgumentException"><paramref name="toData"/> is larger than the buffer.</exception>
        /// <exception cref="System.InvalidOperationException">The buffer is not host-visible.</exception>
        /// <remarks>
        /// This method is only working when called from the main thread that is accessing the main <see cref="IGraphicsDevice"/>.
        /// </remarks>
        public unsafe void GetData(DataPointer toData)
        {
            if (toData.Size > TotalSize)
                throw new ArgumentException("Length of TData is larger than size of buffer");
            if (!IsHostVisible)
                throw new InvalidOperationException("GetData requires a host-visible buffer; this one is device-local (GPU-only).");

            System.Buffer.MemoryCopy((void*)_allocation.MappedBase, toData.Pointer.ToPointer(), toData.Size, toData.Size);
        }

        public nuint MapMemory()
        {
            if (!IsHostVisible)
                throw new InvalidOperationException("MapMemory requires a host-visible buffer; this one is device-local (GPU-only). Use SetData instead.");
            return _allocation.MappedBase;
        }

        public void UnmapMemory()
        {
        }

        /// <summary>
        /// Copies the content an array of data on CPU memory to this buffer into GPU memory.
        /// </summary>
        /// <typeparam name="TData">The type of the T data.</typeparam>
        /// <param name="fromData">The data to copy from.</param>
        /// <param name="offsetInBytes">The offset in bytes to write to.</param>
        /// <exception cref="System.ArgumentException">The data and the offset reach past the buffer's end, or
        /// <typeparamref name="TData"/> does not lie in native memory as in managed memory
        /// (<see cref="Utilities.IsCopiedAsIs{T}"/>).</exception>
        public unsafe void SetData<TData>(ref TData fromData, uint offsetInBytes = 0) where TData : struct
        {
            RequireCopiedAsIs<TData>();
            fixed (byte* pointer = &Unsafe.As<TData, byte>(ref fromData))
            {
                SetData(new DataPointer((IntPtr)pointer, (ulong)Utilities.SizeOf<TData>()), offsetInBytes);
            }
        }

        /// <summary>
        /// Copies the content an array of data on CPU memory to this buffer into GPU memory.
        /// </summary>
        /// <typeparam name="TData">The type of the T data.</typeparam>
        /// <param name="fromData">The data to copy from.</param>
        /// <param name="startIndex">The starting index to begin setting data from.</param>
        /// <param name="elementCount">The number of elements to set; 0 for those from <paramref name="startIndex"/> to the
        /// end.</param>
        /// <param name="offsetInBytes">The offset in bytes to write to.</param>
        /// <exception cref="System.ArgumentException">The data and the offset reach past the buffer's end, or
        /// <typeparamref name="TData"/> does not lie in native memory as in managed memory
        /// (<see cref="Utilities.IsCopiedAsIs{T}"/>).</exception>
        /// <exception cref="System.ArgumentOutOfRangeException">The elements reach past the array's end.</exception>
        public unsafe void SetData<TData>(TData[] fromData, uint startIndex = 0, uint elementCount = 0, uint offsetInBytes = 0) where TData : struct
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(startIndex, (uint)fromData.Length);
            var count = elementCount == 0 ? (uint)fromData.Length - startIndex : elementCount;
            ArgumentOutOfRangeException.ThrowIfGreaterThan((ulong)startIndex + count, (ulong)fromData.Length, nameof(elementCount));
            RequireCopiedAsIs<TData>();
            if (count == 0)
            {
                return;
            }

            var sizeOfT = (ulong)Utilities.SizeOf<TData>();
            fixed (byte* pointer = &Unsafe.As<TData, byte>(ref MemoryMarshal.GetArrayDataReference(fromData)))
            {
                SetData(new DataPointer((IntPtr)(pointer + startIndex * sizeOfT), count * sizeOfT), offsetInBytes);
            }
        }

        // Its bytes are copied as they lie: a type with references, or a bool or char to marshal, has other bytes natively.
        private static void RequireCopiedAsIs<TData>() where TData : struct
        {
            if (!Utilities.IsCopiedAsIs<TData>())
            {
                throw new ArgumentException(
                    $"{typeof(TData).Name} does not lie in native memory as in managed memory: it holds references, or a bool or char that is marshaled.");
            }
        }

        /// <summary>As <see cref="SetData{TData}(TData[],uint,uint,uint)"/>, without waiting for the card: the copy goes ahead of
        /// the frame being recorded, so what this device draws from now on reads the data. On the thread that records for
        /// the device; a buffer disposed of early goes by <see cref="IGraphicsDevice.AddToDeferDisposeQueue"/>.</summary>
        public void SetDataAside<TData>(TData[] fromData) where TData : struct
        {
            if (IsHostVisible || fromData.Length == 0)
            {
                SetData(fromData);
                return;
            }

            var size = (ulong)fromData.Length * (ulong)Utilities.SizeOf<TData>();
            if (size > TotalSize)
                throw new ArgumentException("Size of data to upload is larger than size of buffer");

            var staging = New(GraphicsDevice, fromData, BufferUsageFlags.TransferSrc,
                MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent);
            try
            {
                var submitted = GraphicsDevice.SubmitAside(commands => RecordCopy(commands, staging, size), [], []);
                if (submitted != Result.Success)
                    throw new GraphicsEngineException($"The copy into a buffer could not be submitted: {submitted}");
            }
            finally
            {
                GraphicsDevice.AddToDeferDisposeQueue(staging);
            }
        }

        private void RecordCopy(CommandBuffer commands, Buffer source, ulong size)
        {
            commands.CopyBuffer(source.VulkanBuffer, VulkanBuffer, 1, new BufferCopy { Size = size });
            commands.PipelineBarrier2(new DependencyInfo
            {
                MemoryBarrierCount = 1,
                PMemoryBarriers = new[]
                {
                    new MemoryBarrier2
                    {
                        SrcStageMask = PipelineStageFlagBits2.AllTransferBit,
                        SrcAccessMask = AccessFlagBits2.TransferWriteBit,
                        DstStageMask = PipelineStageFlagBits2.AllCommandsBit,
                        DstAccessMask = AccessFlagBits2.MemoryReadBit | AccessFlagBits2.MemoryWriteBit
                    }
                }
            });
        }

        /// <summary>
        /// Copies a span of data from CPU memory to this buffer into GPU memory. Pins the span in place (no
        /// intermediate array/copy), so callers can upload an exact sub-range (<c>array.AsSpan(0, count)</c>),
        /// a slice, or a <c>stackalloc</c> block without allocating. Empty spans are a no-op.
        /// </summary>
        /// <typeparam name="TData">The element type.</typeparam>
        /// <param name="fromData">The data to copy from.</param>
        /// <param name="offsetInBytes">The offset in bytes to write to.</param>
        public unsafe void SetData<TData>(ReadOnlySpan<TData> fromData, uint offsetInBytes = 0) where TData : struct
        {
            if (fromData.IsEmpty) return;
            var bytes = MemoryMarshal.AsBytes(fromData);
            fixed (byte* ptr = bytes)
            {
                SetData(new DataPointer((IntPtr)ptr, (ulong)bytes.Length), offsetInBytes);
            }
        }

        /// <summary>
        /// Copies the content an array of data on CPU memory to this buffer into GPU memory.
        /// </summary>
        /// <param name="fromData">A data pointer.</param>
        /// <param name="offsetInBytes">The offset in bytes to write to.</param>
        /// <exception cref="System.ArgumentException">The data and the offset reach past the buffer's end.</exception>
        public void SetData(DataPointer fromData, ulong offsetInBytes = 0)
        {
            if ((fromData.Size + offsetInBytes) > TotalSize)
                throw new ArgumentException("Size of data to upload + offset is larger than size of buffer");

            if (IsHostVisible)
                UpdateBufferContent(_allocation, fromData, offsetInBytes);
            else
                UploadViaStaging(fromData, offsetInBytes);
        }
        
        private UInt64 _deviceAddress;

        /// <summary>The buffer's GPU address. It does not change while the buffer lives, and it was being asked of the
        /// driver on EVERY draw that reads through it - a marshaled call each time, on the frame's hot path.</summary>
        public UInt64 GetDeviceAddress()
        {
            if (_deviceAddress != 0) return _deviceAddress;

            var bufferDeviceAddressInfo = new BufferDeviceAddressInfo();
            bufferDeviceAddressInfo.Buffer = VulkanBuffer;
            return _deviceAddress = GraphicsDevice.LogicalDevice.GetBufferDeviceAddress(bufferDeviceAddressInfo);
        }

        public VulkanBuffer GetBuffer()
        {
            return VulkanBuffer;
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="description">The description of the buffer.</param>
        /// <param name="count">How many elements the buffer holds.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer New(IGraphicsDevice device, BufferCreateInfo description, uint count, MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal)
        {
            return new Buffer(device, description, count, memoryFlags);
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="bufferSize">Size of the buffer in bytes.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer New(IGraphicsDevice device, ulong bufferSize, BufferUsageFlags bufferFlags, MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal)
        {
            // One element, the whole buffer: its size taken as an int would wrap for a buffer of 2 GB or more.
            return new Buffer(device, bufferFlags, bufferSize, 1, memoryFlags, SharingMode.Exclusive);
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="elementCount">Number of T elements in this buffer.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <param name="sharingMode">Sharing mode</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer<T> New<T>(
            IGraphicsDevice device, 
            ulong elementCount, 
            BufferUsageFlags bufferFlags, 
            MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal, 
            SharingMode sharingMode = SharingMode.Exclusive) where T : struct
        {
            var elementSize = Utilities.SizeOf<T>();
            var bufferSize = (ulong)elementSize * elementCount;
            var info = new BufferCreateInfo();
            info.SharingMode = sharingMode;
            info.Size = (ulong)bufferSize;
            info.Usage = (BufferUsageFlagBits)bufferFlags;

            return new Buffer<T>(device, info, elementCount, memoryFlags);
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="bufferSize">Size of the buffer in bytes.</param>
        /// <param name="elementSize">Size of an element in the buffer.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <param name="sharingMode">Sharing mode</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer New(IGraphicsDevice device, ulong bufferSize, int elementSize, BufferUsageFlags bufferFlags, MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal, SharingMode sharingMode = SharingMode.Exclusive)
        {
            uint count = (uint)(bufferSize / (ulong)elementSize);

            return new Buffer(device, bufferFlags, bufferSize, count, memoryFlags, sharingMode);
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="bufferSize">Size of the buffer in bytes.</param>
        /// <param name="elementSize">Size of an element in the buffer.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer New(IGraphicsDevice device, ulong bufferSize, int elementSize, BufferUsageFlags bufferFlags, MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal)
        {
            return New(device, bufferSize, elementSize, bufferFlags, memoryFlags, SharingMode.Exclusive);
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <typeparam name="T">Type of the buffer, to get the sizeof from.</typeparam>
        /// <param name="value">The initial value of this buffer.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer<T> New<T>(IGraphicsDevice device, ref T value, BufferUsageFlags bufferFlags, MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal) where T : struct
        {
            GCHandle handle = GCHandle.Alloc(value, GCHandleType.Pinned);
            try
            {
                ulong bufferSize = (ulong)Utilities.SizeOf<T>();
                int elementSize = Utilities.SizeOf<T>();
                var data = new DataPointer(handle.AddrOfPinnedObject(), bufferSize, (uint)(bufferSize / (ulong)elementSize));

                return new Buffer<T>(device, bufferFlags, data, memoryFlags);
            }
            finally
            {
                handle.Free();
            }
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <typeparam name="T">Type of the buffer, to get the sizeof from.</typeparam>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="initialValue">The initial value of this buffer.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer<T> New<T>(IGraphicsDevice device, T[] initialValue, BufferUsageFlags bufferFlags, MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal) where T : struct
        {
            return New(device, initialValue, bufferFlags, memoryFlags, SharingMode.Exclusive);
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <typeparam name="T">Type of the buffer, to get the sizeof from.</typeparam>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="initialValue">The initial value of this buffer.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <param name="sharingMode">Sharing mode</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer<T> New<T>(IGraphicsDevice device, T[] initialValue, BufferUsageFlags bufferFlags, MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal, SharingMode sharingMode = SharingMode.Exclusive) where T : struct
        {
            GCHandle handle = GCHandle.Alloc(initialValue, GCHandleType.Pinned);
            try
            {
                int elementSize = Utilities.SizeOf<T>();
                ulong bufferSize = (ulong)(elementSize * initialValue.Length);
                var data = new DataPointer(handle.AddrOfPinnedObject(), bufferSize, (uint)initialValue.Length);

                return new Buffer<T>(device, bufferFlags, data, memoryFlags, sharingMode);
            }
            finally
            {
                handle.Free();
            }
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance from a byte array.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="initialValue">The initial value of this buffer.</param>
        /// <param name="elementSize">Size of an element. Must be equal to 2 or 4 for an index buffer, or to the size of a struct for a structured/typed buffer. Can be set to 0 for other buffers.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer New(IGraphicsDevice device, byte[] initialValue, int elementSize, BufferUsageFlags bufferFlags, MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal)
        {
            GCHandle handle = GCHandle.Alloc(initialValue, GCHandleType.Pinned);
            try
            {
                ulong bufferSize = (ulong)initialValue.Length;
                var data = new DataPointer(handle.AddrOfPinnedObject(), bufferSize, (uint)initialValue.Length);

                return new Buffer(device, bufferFlags, data, memoryFlags, SharingMode.Exclusive);
            }
            finally
            {
                handle.Free();
            }
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="dataPointer">The data pointer.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer New(IGraphicsDevice device, DataPointer dataPointer, BufferUsageFlags bufferFlags, MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal)
        {
            return New(device, dataPointer, bufferFlags, memoryFlags, SharingMode.Exclusive);
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="dataPointer">The data pointer.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <param name="sharingMode">Sharing mode</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer New(IGraphicsDevice device, DataPointer dataPointer, BufferUsageFlags bufferFlags, MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal, SharingMode sharingMode = SharingMode.Exclusive)
        {
            return new Buffer(device, bufferFlags, dataPointer, memoryFlags, sharingMode);
        }

        public static implicit operator VulkanBuffer(Buffer buffer)
        {
            return buffer.VulkanBuffer;
        }
        
        public static implicit operator DeviceMemory(Buffer buffer)
        {
            return buffer._allocation.Memory;
        }

        protected override void Dispose(bool disposeManagedResources)
        {
            GraphicsDevice.Destroy(VulkanBuffer);
            Allocator.Free(_allocation);
        }
    }
}
