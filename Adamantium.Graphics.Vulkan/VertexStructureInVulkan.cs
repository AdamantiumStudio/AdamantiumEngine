using System;
using System.Collections.Concurrent;
using System.Linq;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>What a <see cref="VertexStructure"/> is in Vulkan's terms, as dynamic vertex input state takes it: one binding
/// and its inputs, at locations in their order.</summary>
internal static class VertexStructureInVulkan
{
    private static readonly ConcurrentDictionary<Type, VertexInputBindingDescription2EXT> Bindings = new();
    private static readonly ConcurrentDictionary<Type, VertexInputAttributeDescription2EXT[]> Inputs = new();

    /// <summary>The binding: the structure's size apart, per instance when it is marked
    /// <see cref="PerInstanceDataAttribute"/>, per vertex otherwise.</summary>
    public static VertexInputBindingDescription2EXT GetBindingDescription2(this Type vertexType) =>
        Bindings.GetOrAdd(vertexType, type => new VertexInputBindingDescription2EXT
        {
            Binding = 0,
            Stride = VertexStructure.Of(type).Stride,
            InputRate = VertexStructure.Of(type).IsPerInstance ? VertexInputRate.Instance : VertexInputRate.Vertex,
            Divisor = 1
        });

    public static VertexInputBindingDescription2EXT GetBindingDescription2<T>() where T : struct =>
        typeof(T).GetBindingDescription2();

    /// <summary>The inputs, one a field; throws for a field not marked.</summary>
    public static VertexInputAttributeDescription2EXT[] GetVertexAttributeDescription2(this Type vertexType) =>
        Inputs.GetOrAdd(vertexType, type => VertexStructure.Of(type).Inputs
            .Select((input, location) => new VertexInputAttributeDescription2EXT
            {
                Binding = 0,
                Location = (uint)location,
                Format = (Format)input.Format,
                Offset = input.Offset
            })
            .ToArray());
}
