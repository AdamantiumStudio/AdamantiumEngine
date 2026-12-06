using System;

namespace Adamantium.UI.Markup.Parsers;

/// <summary>How the body of a markup extension parts into arguments - the parser's rules and the language server's, so
/// what completes is what compiles. Arguments are parted by the commas outside braces and quotes. In the path of an
/// extension that takes one - written unnamed in its place, or as <c>Path=</c> - a comma inside brackets parts the keys
/// of an index, <c>{Binding Cells[1,2]}</c>; anywhere else a bracket is only text. The extension is known by the name it
/// is written with, so a type derived from one of these does not part its path so.</summary>
public static class MarkupArguments
{
    /// <summary>Which unnamed argument of the extension is a path that may index: the first of <c>Binding</c> and
    /// <c>Self</c>, the second of <c>Ancestor</c> (<c>{Ancestor TitleBar, Foreground}</c>); -1 for any other extension,
    /// <c>TemplateBinding</c> included, which names a property and nothing more. With or without a prefix and the
    /// <c>Extension</c> suffix.</summary>
    public static int PathArgument(string extensionName)
    {
        if (string.IsNullOrEmpty(extensionName))
        {
            return -1;
        }

        var name = extensionName.Substring(extensionName.IndexOf(':') + 1);
        if (name.EndsWith("Extension", StringComparison.Ordinal))
        {
            name = name.Substring(0, name.Length - "Extension".Length);
        }

        return name switch
        {
            "Binding" or "Self" => 0,
            "Ancestor" => 1,
            _ => -1
        };
    }

    /// <summary>Where the argument that starts at <paramref name="start"/> ends: the comma after it, or the end of the
    /// body. <paramref name="unnamedBefore"/> is how many unnamed arguments came before it, which tells whether, written
    /// unnamed, it is the extension's path.</summary>
    public static int FindArgumentEnd(string body, int start, int unnamedBefore, int pathArgument)
    {
        var depth = 0;
        var brackets = 0;
        var isPath = pathArgument >= 0 && unnamedBefore == pathArgument;
        var named = false;
        var quote = '\0';
        for (var i = start; i < body.Length; i++)
        {
            var c = body[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                continue;
            }

            // Inside an index a quote is a letter of the key: Names[O'Brien].
            if (c is '\'' or '"' && brackets == 0)
            {
                quote = c;
                continue;
            }

            if (c == '=' && !named && depth == 0 && brackets == 0)
            {
                named = true;
                isPath = pathArgument >= 0
                         && string.Equals(body.Substring(start, i - start).Trim(), "Path", StringComparison.Ordinal);
            }

            if (c == '{') depth++;
            if (c == '}') depth--;
            if (isPath && depth == 0 && c == '[') brackets++;
            if (isPath && depth == 0 && c == ']' && brackets > 0) brackets--;
            if (c == ',' && depth == 0 && brackets == 0)
            {
                return i;
            }
        }

        return body.Length;
    }

    /// <summary>Where the name of the argument between <paramref name="start"/> and <paramref name="end"/> ends: its first
    /// '=' outside quotes, nested braces and an index's brackets - <c>Settings[a=b]</c> is a path, <c>{Inner Text=x}</c>
    /// and <c>'a=b'</c> are values; -1 for an argument with no name.</summary>
    public static int FindNameEnd(string argument, int start, int end)
    {
        var depth = 0;
        var brackets = 0;
        var quote = '\0';
        for (var i = start; i < end; i++)
        {
            var c = argument[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                continue;
            }

            switch (c)
            {
                case '\'' or '"' when brackets == 0:
                    quote = c;
                    break;
                case '{':
                    depth++;
                    break;
                case '}':
                    depth--;
                    break;
                case '[' when depth == 0:
                    brackets++;
                    break;
                case ']' when depth == 0 && brackets > 0:
                    brackets--;
                    break;
                case '=' when depth == 0 && brackets == 0:
                    return i;
            }
        }

        return -1;
    }
}
