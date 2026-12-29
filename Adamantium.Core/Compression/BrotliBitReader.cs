using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Adamantium.Core.Compression;

/// <summary>The bits of a Brotli stream, lowest first, read ahead eight bytes at a time (RFC 7932 2).</summary>
/// <remarks>Past the end of the input it reads zeros, and refuses the stream once one of them is taken.</remarks>
internal ref struct BrotliBitReader
{
    private const int LongestCodeword = 15;

    private readonly ReadOnlySpan<byte> _input;
    private ulong _bits;
    private int _count;
    private int _position;

    public BrotliBitReader(ReadOnlySpan<byte> input)
    {
        _input = input;
    }

    /// <summary>The next <paramref name="count"/> bits, up to 24.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ReadBits(int count)
    {
        if (_count < count)
        {
            Fill();
        }

        var value = (int)(_bits & ((1UL << count) - 1));
        _bits >>= count;
        _count -= count;
        return value;
    }

    /// <summary>The next <paramref name="count"/> bits, up to 24, left to be read.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int PeekBits(int count)
    {
        if (_count < count)
        {
            Fill();
        }

        return (int)(_bits & ((1UL << count) - 1));
    }

    /// <summary>Passes over bits <see cref="PeekBits"/> has seen.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SkipBits(int count)
    {
        Debug.Assert(count <= _count);
        _bits >>= count;
        _count -= count;
    }

    /// <summary>The symbol of the codeword that comes next.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ReadSymbol(in PrefixCode code)
    {
        if (_count < LongestCodeword)
        {
            Fill();
        }

        var symbol = code.Decode(_bits, out var length);
        if (symbol < 0)
        {
            ThrowNoCodeword();
        }

        _bits >>= length;
        _count -= length;
        return symbol;
    }

    /// <summary>Passes to the next whole byte; its bits passed over are to be zero (RFC 7932 9.2).</summary>
    public void Align()
    {
        if (ReadBits(_count & 7) != 0)
        {
            throw BrotliDecoder.Invalid("fill bits that are not zero");
        }
    }

    /// <summary>Whole bytes after <see cref="Align"/>, as they are.</summary>
    public void ReadBytes(Span<byte> destination)
    {
        Rewind();
        if (destination.Length > _input.Length - _position)
        {
            ThrowEndsEarly();
        }

        _input.Slice(_position, destination.Length).CopyTo(destination);
        _position += destination.Length;
    }

    /// <summary>Passes over whole bytes after <see cref="Align"/>.</summary>
    public void SkipBytes(int count)
    {
        Rewind();
        if (count > _input.Length - _position)
        {
            ThrowEndsEarly();
        }

        _position += count;
    }

    /// <summary>Refuses the stream where it has taken bits past the end of its input.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void CheckEnd()
    {
        if ((long)(_position - _input.Length) * 8 > _count)
        {
            ThrowEndsEarly();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Fill()
    {
        if (_position <= _input.Length - sizeof(ulong))
        {
            var word = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref MemoryMarshal.GetReference(_input), _position));
            if (!BitConverter.IsLittleEndian)
            {
                word = BinaryPrimitives.ReverseEndianness(word);
            }

            _bits |= word << _count;
            _position += (63 - _count) >> 3;
            _count |= 56;
            return;
        }

        FillAtEnd();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void FillAtEnd()
    {
        CheckEnd();
        while (_count <= 56)
        {
            if ((uint)_position < (uint)_input.Length)
            {
                _bits |= (ulong)_input[_position] << _count;
            }

            _position++;
            _count += 8;
        }
    }

    private void Rewind()
    {
        Debug.Assert((_count & 7) == 0);
        _position -= _count >> 3;
        _bits = 0;
        _count = 0;
        if (_position > _input.Length)
        {
            ThrowEndsEarly();
        }
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowEndsEarly() => throw BrotliDecoder.Invalid("data that ends early");

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowNoCodeword() => throw BrotliDecoder.Invalid("bits that begin no codeword");
}
