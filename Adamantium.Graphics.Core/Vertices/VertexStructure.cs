using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Adamantium.Core.Exceptions;
using Adamantium.Imaging;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Core.Vertices;

/// <summary>The inputs a vertex structure stands for: one a field marked <see cref="VertexInputElementAttribute"/>, in order.</summary>
public sealed class VertexStructure
{
    private static readonly ConcurrentDictionary<Type, VertexStructure> Known = new();

    private static readonly Dictionary<Type, PixelFormat> FormatsOfTypes = new()
    {
        [typeof(Vector4<float>)] = PixelFormat.R32G32B32A32_SFLOAT,
        [typeof(Color4F)] = PixelFormat.R32G32B32A32_SFLOAT,
        [typeof(Rectangle<float>)] = PixelFormat.R32G32B32A32_SFLOAT,
        [typeof(Vector3<float>)] = PixelFormat.R32G32B32_SFLOAT,
        [typeof(Color3F)] = PixelFormat.R32G32B32_SFLOAT,
        [typeof(Vector2<float>)] = PixelFormat.R32G32_SFLOAT,
        [typeof(float)] = PixelFormat.R32_SFLOAT,
        [typeof(Color)] = PixelFormat.R8G8B8A8_UNORM,
        [typeof(ColorBGRA)] = PixelFormat.B8G8R8A8_UNORM,
        [typeof(Vector4<int>)] = PixelFormat.R32G32B32A32_SINT,
        [typeof(Vector3<int>)] = PixelFormat.R32G32B32_SINT,
        [typeof(int)] = PixelFormat.R32_SINT,
        [typeof(uint)] = PixelFormat.R32_UINT,
        [typeof(Bool4)] = PixelFormat.R32G32B32A32_UINT
    };

    private readonly Lazy<VertexInput[]> _inputs;

    private VertexStructure(Type type)
    {
        Stride = (uint)Marshal.SizeOf(type);
        IsPerInstance = type.IsDefined(typeof(PerInstanceDataAttribute), false);
        _inputs = new Lazy<VertexInput[]>(() => InputsOf(type));
    }

    public uint Stride { get; }

    public bool IsPerInstance { get; }

    public IReadOnlyList<VertexInput> Inputs => _inputs.Value;

    /// <summary>The inputs of <paramref name="type"/>, worked out once, from any thread.</summary>
    public static VertexStructure Of(Type type) => Known.GetOrAdd(type, static type => new VertexStructure(type));

    private static VertexInput[] InputsOf(Type type) => type
        .GetFields(BindingFlags.Instance | BindingFlags.Public)
        .Where(field => !field.IsInitOnly)
        .OrderBy(field => field.MetadataToken)
        .Select(field => new VertexInput(FormatOf(field), (uint)Marshal.OffsetOf(type, field.Name).ToInt32()))
        .ToArray();

    private static PixelFormat FormatOf(FieldInfo field)
    {
        var input = field.GetCustomAttribute<VertexInputElementAttribute>()
                    ?? throw new AttributeNotFoundException(
                        $"{field.DeclaringType?.Name}.{field.Name} has no {nameof(VertexInputElementAttribute)}");

        if (input.Format != PixelFormat.UNDEFINED)
        {
            return input.Format;
        }

        return FormatsOfTypes.TryGetValue(field.FieldType, out var format)
            ? format
            : throw new NotSupportedException(
                $"A vertex field of {field.FieldType.Name} needs its format given in its attribute");
    }
}
