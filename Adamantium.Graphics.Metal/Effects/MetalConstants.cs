using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>How a Metal shader lays out constants the engine writes as SPIR-V does: after a vector of three and in
/// arrays of small vectors the places differ.</summary>
internal sealed unsafe class MetalConstants
{
    private readonly ConstantMove[] _moves;

    private MetalConstants(ulong size, ConstantMove[] moves, bool hasSameLayout)
    {
        Size = size;
        _moves = moves;
        HasSameLayout = hasSameLayout;
    }

    public ulong Size { get; }

    /// <summary>Whether the shader reads the engine's bytes as they are.</summary>
    public bool HasSameLayout { get; }

    /// <summary>The layout the shader declares, beside the one of <paramref name="written"/>.</summary>
    public static MetalConstants Read(BufferBinding declared, EffectData.ConstantBuffer written)
    {
        List<ConstantMove> moves = [];
        var isSame = declared.BufferDataSize <= Utilities.AlignSize((uint)written.Size, 16);
        foreach (var member in declared.BufferStructType.Members)
        {
            var name = MetalBinding.RemoveNumber(member.Name);
            var value = written.Parameters.Find(parameter => parameter.Name == name) ??
                        throw new NotSupportedException($"The constant {name} has no place in {written.Name}.");
            isSame &= AddMoves(member, value, moves);
        }

        return new MetalConstants(declared.BufferDataSize, [.. moves], isSame);
    }

    /// <summary>Writes the engine's constants as the shader reads them.</summary>
    public void Copy(EffectConstantBuffer from, EffectConstantBuffer into)
    {
        var source = (byte*)from.BackingBuffer.DataPointer;
        var target = (byte*)into.BackingBuffer.DataPointer;
        foreach (var move in _moves)
        {
            new ReadOnlySpan<byte>(source + move.From, (int)move.Size).CopyTo(
                new Span<byte>(target + move.To, (int)move.Size));
        }
    }

    private static bool AddMoves(StructMember member, EffectData.ValueTypeParameter value, List<ConstantMove> moves)
    {
        var offset = (uint)member.Offset;
        if (value.Count <= 1)
        {
            moves.Add(new ConstantMove(value.Offset, offset, SizeOf(member.DataType, (uint)value.Size, value.Name)));
            return value.Offset == offset;
        }

        var array = ArrayOf(member) ??
                    throw new NotSupportedException($"The constant {value.Name} is an array in SPIR-V alone.");
        var stride = (uint)value.Size / value.Count;
        var size = SizeOf(array.ElementType, stride, value.Name);
        if (array.ElementType == DataType.Struct && array.Stride != stride)
        {
            throw new NotSupportedException(
                $"The structures of {value.Name} take {array.Stride} bytes in Metal, {stride} in SPIR-V.");
        }

        for (var i = 0u; i < value.Count; i++)
        {
            moves.Add(new ConstantMove(value.Offset + i * stride, offset + i * (uint)array.Stride, size));
        }

        return value.Offset == offset && array.Stride == stride;
    }

    private static ArrayType ArrayOf(StructMember member)
    {
        if (member.DataType == DataType.Array)
        {
            return member.ArrayType();
        }

        // The array of Metal's library is a structure of one array.
        return member.DataType == DataType.Struct && member.StructType().Members is [{ DataType: DataType.Array } only]
            ? only.ArrayType()
            : null;
    }

    private static uint SizeOf(DataType type, uint written, string name)
    {
        switch (type)
        {
            case DataType.Bool:
                return 1;
            case DataType.Float3 or DataType.Int3 or DataType.UInt3:
                return 12;
            case DataType.Float2x3 or DataType.Float3x3 or DataType.Float4x3:
                // Columns of three take sixteen bytes in Metal.
                var columns = type == DataType.Float2x3 ? 2u : type == DataType.Float3x3 ? 3u : 4u;
                return written >= columns * 16 - 4
                    ? written
                    : throw new NotSupportedException($"The matrix {name} takes {written} bytes in SPIR-V, more in Metal.");
            default:
                return written;
        }
    }
}
