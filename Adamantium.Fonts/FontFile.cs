using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Fonts.Common;
using Adamantium.Fonts.Exceptions;

namespace Adamantium.Fonts;

/// <summary>A font file: its bytes, read once, and the typefaces parsed from them - one for the faces of a collection
/// that draw with the same glyphs, when one of them is asked for, or one with every font of the file.</summary>
internal sealed class FontFile
{
    private const byte SampleResolution = 3;
    private const int AllFonts = -1;

    private readonly string _path;
    private readonly Lazy<byte[]> _bytes;
    private readonly Lazy<int[]> _glyphOwners;
    private readonly Dictionary<int, Lazy<Typeface>> _typefaces = new();
    private readonly HashSet<int> _loading = new();

    public FontFile(string path)
    {
        _path = path;
        _bytes = new Lazy<byte[]>(ReadBytes);
        _glyphOwners = new Lazy<int[]>(ReadGlyphOwners);
    }

    /// <summary>The typeface with every font of the file. Waits while it is parsed.</summary>
    public Typeface GetTypeface() =>
        ParseOnce(Array.TrueForAll(_glyphOwners.Value, owner => owner == 0) ? 0 : AllFonts);

    /// <summary>The typeface of one face by its number in the file, with the faces that share its glyphs and no other.
    /// Waits while it is parsed.</summary>
    public Typeface GetTypeface(int collectionIndex) => ParseOnce(OwnerOf(collectionIndex));

    /// <summary>One face by its number in the file. Waits while it is parsed.</summary>
    public IFont GetFont(int collectionIndex) => PickFont(GetTypeface(collectionIndex), collectionIndex);

    /// <summary>One face when it is already parsed; never waits.</summary>
    public bool TryGetFont(int collectionIndex, out IFont font)
    {
        if (IsParsed(collectionIndex))
        {
            font = GetFont(collectionIndex);
            return true;
        }

        font = null;
        return false;
    }

    /// <summary>Parses one face on a worker, once however often it is asked, and raises
    /// <see cref="TypefaceStore.Loaded"/> when it is ready.</summary>
    public void LoadInBackground(int collectionIndex)
    {
        lock (_typefaces)
        {
            if (IsParsed(collectionIndex) || !_loading.Add(collectionIndex))
            {
                return;
            }
        }

        Task.Run(() => Load(collectionIndex));
    }

    private void Load(int collectionIndex)
    {
        try
        {
            GetTypeface(collectionIndex);
        }
        finally
        {
            lock (_typefaces)
            {
                _loading.Remove(collectionIndex);
            }
        }

        TypefaceStore.NotifyLoaded();
    }

    private bool IsParsed(int collectionIndex)
    {
        if (!_glyphOwners.IsValueCreated)
        {
            return false;
        }

        lock (_typefaces)
        {
            return _typefaces.TryGetValue(OwnerOf(collectionIndex), out var typeface) && typeface.IsValueCreated;
        }
    }

    private Typeface ParseOnce(int owner)
    {
        Lazy<Typeface> typeface;
        lock (_typefaces)
        {
            if (!_typefaces.TryGetValue(owner, out typeface))
            {
                typeface = new Lazy<Typeface>(() => Parse(owner));
                _typefaces[owner] = typeface;
            }
        }

        return typeface.Value;
    }

    private Typeface Parse(int owner)
    {
        var owners = _glyphOwners.Value;
        var fonts = Enumerable.Range(0, owners.Length).Where(index => owner == AllFonts || owners[index] == owner);
        return Typeface.LoadFont(new FontStreamReader(_bytes.Value, _path), SampleResolution, [.. fonts]);
    }

    // The typeface has the faces that share its glyphs in the order of the file.
    private IFont PickFont(Typeface typeface, int collectionIndex)
    {
        var owner = OwnerOf(collectionIndex);
        return typeface.GetFont((uint)_glyphOwners.Value.Take(collectionIndex).Count(other => other == owner));
    }

    private int OwnerOf(int collectionIndex) => collectionIndex < _glyphOwners.Value.Length
        ? _glyphOwners.Value[collectionIndex]
        : throw new ParserException($"There is no font {collectionIndex} in {_path}");

    private byte[] ReadBytes() => File.ReadAllBytes(_path);

    private int[] ReadGlyphOwners()
    {
        using var stream = new MemoryStream(_bytes.Value, false);
        return FontFaceReader.ReadGlyphOwners(stream);
    }
}
