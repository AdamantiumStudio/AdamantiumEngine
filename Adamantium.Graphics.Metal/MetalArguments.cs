using System;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>What the shaders of one stage are given, by number: each draw takes the table as it stands then.</summary>
internal sealed class MetalArguments : IDisposable
{
    /// <summary>The most Metal takes of each kind.</summary>
    public const uint BufferCount = 31;

    public const uint TextureCount = 128;

    public const uint SamplerCount = 16;

    private readonly ulong[] _buffers = new ulong[BufferCount];
    private readonly ulong[] _samplers = new ulong[SamplerCount];

    public MetalArguments(Device device)
    {
        using var descriptor = new ArgumentTableDescriptor
        {
            MaxBufferBindCount = BufferCount, MaxTextureBindCount = TextureCount, MaxSamplerStateBindCount = SamplerCount,
            InitializeBindings = true
        };
        Table = device.NewArgumentTable(descriptor);
    }

    public ArgumentTable Table { get; }

    public void SetBuffer(uint index, ulong address)
    {
        if (_buffers[index] != address)
        {
            Table.SetAddress(address, index);
            _buffers[index] = address;
        }
    }

    /// <summary>Always told to the table, which keeps what the texture was: Metal gives a new one the number of one that
    /// is gone.</summary>
    public void SetTexture(uint index, ResourceID texture) => Table.SetTexture(texture, index);

    public void SetSampler(uint index, ResourceID sampler)
    {
        if (_samplers[index] != sampler._impl)
        {
            Table.SetSamplerState(sampler, index);
            _samplers[index] = sampler._impl;
        }
    }

    public void Dispose() => Table.Dispose();
}
