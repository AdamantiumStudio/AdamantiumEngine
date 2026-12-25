using System;
using System.Collections.Generic;
using System.Threading;

namespace Adamantium.Fonts;

public static class TypefaceStore
{
    private static readonly Dictionary<string, FontFile> files = new();
    private static int loadedCount;

    /// <summary>Raised, on the worker that read it, when something read in the background is ready: a face asked for
    /// with <see cref="LoadInBackground"/>, or its character map (<see cref="FontFace.TryHasCharacter"/>). Text set
    /// without it is laid out again then.</summary>
    public static event Action Loaded;

    /// <summary>How many times <see cref="Loaded"/> has been raised, counted before each: read before asking for fonts,
    /// a different count afterwards means a font arrived meanwhile.</summary>
    public static int LoadedCount => Volatile.Read(ref loadedCount);

    /// <summary>The typeface of a file with every font in it, or of a system font by name with
    /// <paramref name="isSystem"/>; each is parsed once and shared, whichever thread asks. Waits while it is parsed;
    /// files parse in parallel.</summary>
    public static Typeface GetTypeface(string path, bool isSystem = false)
    {
        return isSystem ? Typeface.LoadSystemFont(path) : FileOf(path).GetTypeface();
    }

    /// <summary>The typeface of one face, with the faces of its file that share its glyphs and no other; parsed once
    /// and shared, whichever thread asks. Waits while it is parsed.</summary>
    public static Typeface GetTypeface(FontFace face)
    {
        return FileOf(face.Path).GetTypeface(face.CollectionIndex);
    }

    /// <summary>The font of one face, from its <see cref="GetTypeface(FontFace)"/>. Waits while it is parsed.</summary>
    public static IFont GetFont(FontFace face)
    {
        return FileOf(face.Path).GetFont(face.CollectionIndex);
    }

    /// <summary>The font of one face when it is already parsed; never waits.</summary>
    public static bool TryGetFont(FontFace face, out IFont font)
    {
        return FileOf(face.Path).TryGetFont(face.CollectionIndex, out font);
    }

    /// <summary>Parses the typeface of one face on a worker, once however often it is asked, and raises
    /// <see cref="Loaded"/> when it is ready.</summary>
    public static void LoadInBackground(FontFace face)
    {
        FileOf(face.Path).LoadInBackground(face.CollectionIndex);
    }

    internal static void NotifyLoaded()
    {
        Interlocked.Increment(ref loadedCount);
        Loaded?.Invoke();
    }

    private static FontFile FileOf(string path)
    {
        lock (files)
        {
            if (!files.TryGetValue(path, out var file))
            {
                file = new FontFile(path);
                files[path] = file;
            }

            return file;
        }
    }
}
