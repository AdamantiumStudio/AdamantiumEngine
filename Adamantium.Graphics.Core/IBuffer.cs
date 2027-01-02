using System;
using System.Threading.Tasks;
using Adamantium.Core;

namespace Adamantium.Graphics.Core;

public interface IBuffer: IDisposable
{
    IBufferImplementation Implementation { get; }
    BufferUsageFlags Usage { get; }
    MemoryPropertyFlags MemoryFlags { get; }
    uint ElementSize { get; }
    ulong ElementCount { get; }
    ulong TotalSize { get; }

    /// <summary>
    /// Gets the name of this component.
    /// </summary>
    /// <value>The name.</value>
    string Name { get; set; }

    /// <summary>
    /// Gets or sets the tag associated to this object.
    /// </summary>
    /// <value>The tag.</value>
    object Tag { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the name of this instance is immutable.
    /// </summary>
    /// <value><c>true</c> if this instance is name immutable; otherwise, <c>false</c>.</value>
    bool IsNameImmutable { get; set; }

    bool HasName { get; }

    /// <summary>
    /// Gets a value indicating whether this instance is disposed.
    /// </summary>
    /// <value>
    /// <c>true</c> if this instance is disposed; otherwise, <c>false</c>.
    /// </value>
    bool IsDisposed { get; }

    /// <summary>Whether it is disposed, or handed to its device to be freed once the frames in flight are done.</summary>
    bool IsRetired { get; }

    /// <summary>The device memory it holds: its own allocation, or its share of a pooled block.</summary>
    ulong DeviceMemoryBytes { get; }

    /// <summary>
    /// <see cref="GraphicsDevice"/>
    /// </summary>
    IGraphicsDevice GraphicsDevice { get; }

    void CopyFrom(DataBuffer buffer, ulong offset = 0);

    /// <summary>
    /// Gets the content of this buffer to an array of data.
    /// </summary>
    /// <typeparam name="TData">The type of the T data.</typeparam>
    /// <remarks>
    /// This method is only working when called from the main thread that is accessing the main <see cref="IGraphicsDevice"/>.
    /// This method creates internally a staging resource if this texture is not already a staging resource, copies to it and map it to memory. Use method with explicit staging resource
    /// for optimal performances.</remarks>
    TData[] GetData<TData>() where TData : struct;

    /// <summary>
    /// Copies the content of this buffer from GPU memory to an array of data on CPU memory using a specific staging resource.
    /// </summary>
    /// <typeparam name="TData">The type of the T data.</typeparam>
    /// <param name="toData">To data.</param>
    /// <exception cref="System.ArgumentException">When strides is different from optimal strides, and TData is not the same size as the pixel format, or Width * Height != toData.Length</exception>
    /// <remarks>
    /// This method is only working when called from the main thread that is accessing the main <see cref="IGraphicsDevice"/>.
    /// </remarks>
    void GetData<TData>(ref TData toData) where TData : struct;

    /// <summary>
    /// Copies the content of this buffer from GPU memory to an array of data on CPU memory using a specific staging resource.
    /// </summary>
    /// <typeparam name="TData">The type of the T data.</typeparam>
    /// <param name="toData">To data.</param>
    /// <exception cref="System.ArgumentException">When strides is different from optimal strides, and TData is not the same size as the pixel format, or Width * Height != toData.Length</exception>
    /// <remarks>
    /// This method is only working when called from the main thread that is accessing the main <see cref="IGraphicsDevice"/>.
    /// </remarks>
    void GetData<TData>(TData[] toData) where TData : struct;

    /// <summary>
    /// Copies the content of this buffer from GPU memory to a CPU memory using a specific staging resource.
    /// </summary>
    /// <param name="toData">To data pointer.</param>
    /// <exception cref="System.ArgumentException">When strides is different from optimal strides, and TData is not the same size as the pixel format, or Width * Height != toData.Length</exception>
    /// <remarks>
    /// This method is only working when called from the main thread that is accessing the main <see cref="IGraphicsDevice"/>.
    /// </remarks>
    void GetData(DataPointer toData);

    /// <summary>Fills <paramref name="toData"/> with the buffer's content from <paramref name="offsetInBytes"/> on.
    /// </summary>
    /// <exception cref="System.ArgumentException">It reaches past the buffer's end, or <typeparamref name="TData"/>
    /// does not lie in native memory as in managed memory.</exception>
    /// <exception cref="System.InvalidOperationException">The buffer is not host-visible.</exception>
    void GetData<TData>(Span<TData> toData, ulong offsetInBytes = 0) where TData : struct;

    /// <summary>As <see cref="GetData{TData}()"/>, without holding the thread: the only way in a browser.</summary>
    Task<TData[]> GetDataAsync<TData>() where TData : struct;

    nuint MapMemory();
    void UnmapMemory();

    /// <summary>
    /// Copies the content an array of data on CPU memory to this buffer into GPU memory.
    /// </summary>
    /// <typeparam name="TData">The type of the T data.</typeparam>
    /// <param name="fromData">The data to copy from.</param>
    /// <param name="offsetInBytes">The offset in bytes to write to.</param>
    /// <exception cref="System.ArgumentException"></exception>
    void SetData<TData>(ref TData fromData, uint offsetInBytes = 0) where TData : struct;

    /// <summary>
    /// Copies the content an array of data on CPU memory to this buffer into GPU memory.
    /// </summary>
    /// <typeparam name="TData">The type of the T data.</typeparam>
    /// <param name="fromData">The data to copy from.</param>
    /// <param name="startIndex">The starting index to begin setting data from.</param>
    /// <param name="elementCount">The number of elements to set.</param>
    /// <param name="offsetInBytes">The offset in bytes to write to.</param>
    /// <exception cref="System.ArgumentException"></exception>
    unsafe void SetData<TData>(TData[] fromData, uint startIndex = 0, uint elementCount = 0, uint offsetInBytes = 0) where TData : struct;

    /// <summary>Writes <paramref name="fromData"/> into this buffer, <paramref name="offsetInBytes"/> from its start.</summary>
    void SetData<TData>(ReadOnlySpan<TData> fromData, uint offsetInBytes = 0) where TData : struct;

    /// <summary>Fills this buffer without waiting for the card: what the device draws from then on reads the data.</summary>
    void SetDataAside<TData>(TData[] fromData) where TData : struct;

    /// <summary>
    /// Copies the content an array of data on CPU memory to this buffer into GPU memory.
    /// </summary>
    /// <param name="fromData">A data pointer.</param>
    /// <param name="offsetInBytes">The offset in bytes to write to.</param>
    /// <exception cref="System.ArgumentException"></exception>
    void SetData(DataPointer fromData, ulong offsetInBytes = 0);

    UInt64 GetDeviceAddress();

    /// <summary>
    /// Occurs when Dispose is called.
    /// </summary>
    event EventHandler<EventArgs> Disposing;
}