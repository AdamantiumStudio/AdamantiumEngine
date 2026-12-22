using System;

namespace Adamantium.EffectsCompiler;

/// <summary>Finds where brackets of a shader's text close.</summary>
internal static class Brackets
{
    /// <summary>The index after the bracket that closes the one at <paramref name="start"/>.</summary>
    public static int FindEnd(string text, int start, char open, char close)
    {
        var depth = 0;
        for (var i = start; i < text.Length; i++)
        {
            if (text[i] == open)
            {
                depth++;
            }
            else if (text[i] == close && --depth == 0)
            {
                return i + 1;
            }
        }

        throw new FormatException($"'{open}' is not closed");
    }
}
