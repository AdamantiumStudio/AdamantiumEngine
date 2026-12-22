using System;
using System.Collections.Concurrent;

namespace Adamantium.Graphics.Metal;

/// <summary>A number in the texture table that no texture has any more: free again once no frame reads it.</summary>
internal sealed class RetiredTextureIndex(ConcurrentQueue<uint> free, uint index) : IDisposable
{
    public void Dispose() => free.Enqueue(index);
}
