using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>The textures shaders reach by number: a buffer of their handles, which every array of no length reads.</summary>
internal sealed unsafe class MetalTextureTable : IDescriptorManager
{
    private const ulong HandleSize = sizeof(ulong);

    private readonly Lock _sync = new();
    private readonly MetalMainGraphicsDevice _main;
    private readonly Dictionary<ITexture, uint> _indices = [];
    private readonly ConcurrentQueue<uint> _free = [];
    private MetalMemory _handles;
    private uint _capacity;
    private uint _next;

    public MetalTextureTable(MetalMainGraphicsDevice main)
    {
        _main = main;
        _capacity = Math.Max(main.Settings.TextureArrayCapacity, 1u);
        _handles = main.AllocateMemory(_capacity * HandleSize);
    }

    /// <summary>Where the handles are now; elsewhere once the table has grown.</summary>
    public ulong Address => Volatile.Read(ref _handles).Address;

    public uint FallbackTextureIndex => TextureIndex(_main.StandIns.ClearTexture);

    public uint TextureIndex(ITexture texture)
    {
        if (texture is GraphicsResource { IsRetired: true })
        {
            return FallbackTextureIndex;
        }

        lock (_sync)
        {
            if (_indices.TryGetValue(texture, out var known))
            {
                return known;
            }

            // A shader that reads by number has no sampler with a conversion in it.
            if (texture.Metal.Chroma != null)
            {
                throw new NotSupportedException($"{texture.Name} of {texture.SurfaceFormat} is read through a sampler of its " +
                                                "own in an effect, not by its number.");
            }

            var id = texture.Metal.GetId(TextureType._2D);
            if (!_free.TryDequeue(out var index))
            {
                if (_next == _capacity)
                {
                    Grow();
                }

                index = _next++;
            }

            ((ResourceID*)_handles.Contents)[index] = id;
            _indices.Add(texture, index);
            if (texture is DisposableObject owned)
            {
                owned.Disposing += ReleaseDisposing;
            }

            return index;
        }
    }

    public void Dispose() => _handles.Dispose();

    private void Grow()
    {
        // Frames in flight read the old table; it holds the same textures at the same numbers.
        var grown = _main.AllocateMemory(_capacity * 2 * HandleSize);
        System.Buffer.MemoryCopy((void*)_handles.Contents, (void*)grown.Contents, grown.Size, _handles.Size);
        _main.RetireResource(_handles);
        Volatile.Write(ref _handles, grown);
        _capacity *= 2;
    }

    private void ReleaseDisposing(object sender, EventArgs e) => Release((ITexture)sender);

    private void Release(ITexture texture)
    {
        lock (_sync)
        {
            if (_indices.Remove(texture, out var index))
            {
                _main.RetireResource(new RetiredTextureIndex(_free, index));
            }
        }
    }
}
