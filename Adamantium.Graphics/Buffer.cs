using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics
{
    public partial class Buffer : GraphicsResource, IBuffer
    {
        public IBufferImplementation Implementation { get; }

        public override ulong DeviceMemoryBytes => Implementation?.DeviceMemoryBytes ?? 0;

        public BufferUsageFlags Usage { get; private set; }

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
        /// <param name="dataPointer">The data pointer.</param>
        protected Buffer(IGraphicsDevice device,
            BufferUsageFlags bufferFlags,
            DataPointer dataPointer,
            MemoryPropertyFlags memoryFlags) : base(device)
        {
            Usage = bufferFlags;
            MemoryFlags = memoryFlags;
            ElementSize = (uint)(dataPointer.Size / dataPointer.Count);
            ElementCount = dataPointer.Count;
            Implementation = GraphicsDevice.CreateBufferImplementation(this);

            Build(() =>
            {
                Implementation.Create(TotalSize, BufferUsageFlags.TransferDst | Usage, MemoryFlags);
                Implementation.Write(dataPointer, 0);
            });
        }

        protected Buffer(IGraphicsDevice device,
            BufferUsageFlags bufferFlags,
            ulong size,
            ulong count,
            MemoryPropertyFlags memoryFlags) : base(device)
        {
            Usage = bufferFlags;
            MemoryFlags = memoryFlags;
            ElementSize = (uint)(size / count);
            ElementCount = count;
            Implementation = GraphicsDevice.CreateBufferImplementation(this);

            Build(() => Implementation.Create(size, BufferUsageFlags.TransferDst | Usage, MemoryFlags));
        }

        private Buffer(IGraphicsDevice device, nuint address, ulong size, BufferUsageFlags usage) : base(device)
        {
            Usage = usage;
            MemoryFlags = MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent;
            ElementSize = (uint)size;
            ElementCount = 1;
            Implementation = GraphicsDevice.CreateBufferImplementation(this);

            Build(() => Implementation.ImportHostMemory(address, size, Usage));
        }

        private bool IsHostVisible => MemoryFlags.HasFlag(MemoryPropertyFlags.HostVisible);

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

            System.Buffer.MemoryCopy((void*)Implementation.MappedPointer, toData.Pointer.ToPointer(), toData.Size,
                toData.Size);
        }

        /// <inheritdoc/>
        public unsafe void GetData<TData>(Span<TData> toData, ulong offsetInBytes = 0) where TData : struct
        {
            RequireCopiedAsIs<TData>();
            var size = (ulong)toData.Length * (ulong)Utilities.SizeOf<TData>();
            if (offsetInBytes > TotalSize || size > TotalSize - offsetInBytes)
                throw new ArgumentException("The data and the offset reach past the buffer's end.");
            if (!IsHostVisible)
                throw new InvalidOperationException("GetData requires a host-visible buffer; this one is device-local (GPU-only).");

            new ReadOnlySpan<byte>((byte*)Implementation.MappedPointer + offsetInBytes, checked((int)size))
                .CopyTo(MemoryMarshal.AsBytes(toData));
        }

        public async Task<TData[]> GetDataAsync<TData>() where TData : struct
        {
            RequireCopiedAsIs<TData>();
            var data = new TData[TotalSize / (ulong)Utilities.SizeOf<TData>()];
            var bytes = await Implementation.ReadAsync((ulong)data.Length * (ulong)Utilities.SizeOf<TData>());
            bytes.CopyTo(MemoryMarshal.AsBytes(data.AsSpan()));
            return data;
        }

        public nuint MapMemory()
        {
            if (!IsHostVisible)
                throw new InvalidOperationException("MapMemory requires a host-visible buffer; this one is device-local (GPU-only). Use SetData instead.");
            return Implementation.MappedPointer;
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
                Implementation.CopyFromAside(staging, size);
            }
            finally
            {
                GraphicsDevice.AddToDeferDisposeQueue(staging);
            }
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

            Implementation.Write(fromData, offsetInBytes);
        }

        /// <summary>The buffer's GPU address; it does not change while the buffer lives.</summary>
        public UInt64 GetDeviceAddress()
        {
            return Implementation.GetDeviceAddress();
        }

        /// <summary>A buffer that is <paramref name="size"/> bytes of the process's memory at <paramref name="address"/>, not
        /// a copy, in multiples of <see cref="ISurfaceSharing.HostMemoryAlignment"/>. The memory outlives it.</summary>
        /// <exception cref="NotSupportedException">The device does not take that memory.</exception>
        public static Buffer ImportHostMemory(IGraphicsDevice device, nuint address, ulong size, BufferUsageFlags usage)
        {
            var alignment = device.SurfaceSharing.HostMemoryAlignment;
            if (alignment == 0 || size == 0 || address % alignment != 0 || size % alignment != 0)
            {
                throw new NotSupportedException(
                    $"The device takes no {size} bytes at 0x{address:X}: it takes multiples of {alignment} (0: none).");
            }

            return new Buffer(device, address, size, usage);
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
            return new Buffer(device, bufferFlags, bufferSize, 1, memoryFlags);
        }

        /// <summary>
        /// Creates a new <see cref="Adamantium.Graphics.Buffer" /> instance.
        /// </summary>
        /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
        /// <param name="elementCount">Number of T elements in this buffer.</param>
        /// <param name="bufferFlags">The buffer flags to specify the type of buffer.</param>
        /// <param name="memoryFlags">The memoryFlags.</param>
        /// <returns>An instance of a new <see cref="Adamantium.Graphics.Buffer" /></returns>
        public static Buffer<T> New<T>(
            IGraphicsDevice device,
            ulong elementCount,
            BufferUsageFlags bufferFlags,
            MemoryPropertyFlags memoryFlags = MemoryPropertyFlags.DeviceLocal) where T : struct
        {
            var bufferSize = (ulong)Utilities.SizeOf<T>() * elementCount;
            return new Buffer<T>(device, bufferFlags, bufferSize, elementCount, memoryFlags);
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
            uint count = (uint)(bufferSize / (ulong)elementSize);

            return new Buffer(device, bufferFlags, bufferSize, count, memoryFlags);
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
            GCHandle handle = GCHandle.Alloc(initialValue, GCHandleType.Pinned);
            try
            {
                int elementSize = Utilities.SizeOf<T>();
                ulong bufferSize = (ulong)(elementSize * initialValue.Length);
                var data = new DataPointer(handle.AddrOfPinnedObject(), bufferSize, (uint)initialValue.Length);

                return new Buffer<T>(device, bufferFlags, data, memoryFlags);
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

                return new Buffer(device, bufferFlags, data, memoryFlags);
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
            return new Buffer(device, bufferFlags, dataPointer, memoryFlags);
        }

        protected override void Dispose(bool disposeManagedResources)
        {
            Implementation?.Dispose();
        }
    }
}
