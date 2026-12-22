using System;
using System.Collections.Generic;

namespace Adamantium.EffectsCompiler;

/// <summary>Marks the position a vertex shader gives as invariant: two shaders that work it out alike give it alike to the
/// last bit, so what one pass leaves in the depth another can be tested against. Slang takes HLSL's <c>precise</c> and
/// leaves no trace of it.</summary>
internal static class SpirvPosition
{
    private const int HeaderWords = 5;
    private const uint OpDecorate = 71;
    private const uint OpMemberDecorate = 72;
    private const uint DecorationBuiltIn = 11;
    private const uint DecorationInvariant = 18;
    private const uint BuiltInPosition = 0;

    /// <summary>The module with its positions marked; the same one when it is cut short.</summary>
    public static byte[] MarkInvariant(byte[] spirv)
    {
        var words = new uint[spirv.Length / sizeof(uint)];
        Buffer.BlockCopy(spirv, 0, words, 0, words.Length * sizeof(uint));
        var marked = new List<uint>(words.Length + 4);
        for (var i = 0; i < words.Length && i < HeaderWords; i++)
        {
            marked.Add(words[i]);
        }

        var length = 0;
        for (var at = HeaderWords; at < words.Length; at += length)
        {
            var operation = words[at] & 0xFFFF;
            length = (int)(words[at] >> 16);
            if (length == 0 || at + length > words.Length)
            {
                return spirv;
            }

            var last = at + length - 1;
            for (var i = at; i <= last; i++)
            {
                marked.Add(words[i]);
            }

            if (operation is not (OpDecorate or OpMemberDecorate) || length != (operation == OpDecorate ? 4 : 5)
                || words[last - 1] != DecorationBuiltIn || words[last] != BuiltInPosition)
            {
                continue;
            }

            marked.Add((uint)(length - 1) << 16 | operation);
            for (var i = at + 1; i < last - 1; i++)
            {
                marked.Add(words[i]);
            }

            marked.Add(DecorationInvariant);
        }

        var bytes = new byte[marked.Count * sizeof(uint)];
        Buffer.BlockCopy(marked.ToArray(), 0, bytes, 0, bytes.Length);
        return bytes;
    }
}
