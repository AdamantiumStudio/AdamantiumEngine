using System;
using System.Collections.Generic;
using System.IO;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Core.Assets;

/// <summary>An asset in a folder, known without loading it: its name, its file and its kind by the file; its
/// <see cref="Source"/> is read on the first ask, once, from any thread.</summary>
public sealed class AssetFileInfo
{
    private static readonly Dictionary<string, ImageFileType> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = ImageFileType.Png, [".jpg"] = ImageFileType.Jpg, [".jpeg"] = ImageFileType.Jpg,
        [".gif"] = ImageFileType.Gif, [".bmp"] = ImageFileType.Bmp, [".tga"] = ImageFileType.Tga,
        [".tif"] = ImageFileType.Tiff, [".tiff"] = ImageFileType.Tiff, [".ico"] = ImageFileType.Ico,
        [".dds"] = ImageFileType.Dds, [".jp2"] = ImageFileType.Jpeg2000, [".j2k"] = ImageFileType.Jpeg2000
    };

    private static readonly HashSet<string> FontExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".ttf", ".otf", ".ttc", ".otc", ".woff", ".woff2" };

    private static readonly HashSet<string> SoundExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".wav", ".ogg", ".oga", ".opus", ".mp3", ".flac" };

    /// <summary>The extension of a scene file - the engine's <c>SceneFile.FileExtension</c>.</summary>
    public const string SceneExtension = ".ascene";

    /// <summary>The extension of a prefab's file - the engine's <c>Prefab.FileExtension</c>.</summary>
    public const string PrefabExtension = ".aprefab";

    /// <summary>The picture of the prefab in <paramref name="prefabFile"/>: its whole name with .png after it, beside it;
    /// listed as part of the prefab, not apart.</summary>
    public static string PrefabThumbnailOf(string prefabFile) => prefabFile + ".png";

    /// <summary>The picture of the scene in <paramref name="sceneFile"/>: a .png of its name beside it, which the editor
    /// writes as it saves the scene; listed as part of the scene, not apart.</summary>
    public static string SceneThumbnailOf(string sceneFile) => Path.ChangeExtension(sceneFile, ".png");

    private readonly Lazy<AssetSource> source;

    public AssetFileInfo(string filePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);

        FilePath = Path.GetFullPath(filePath);
        var fileName = Path.GetFileName(FilePath);
        IsAssetFile = string.Equals(Path.GetExtension(FilePath), AssetFile.FileExtension,
            OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        Name = IsAssetFile ? fileName[..^AssetFile.FileExtension.Length] : fileName;
        Kind = GetKind(Path.GetExtension(Name));
        source = new Lazy<AssetSource>(ReadSource);
    }

    /// <summary>The asset's name: its file's, an asset file's without its extension - that of the source it is made
    /// from.</summary>
    public string Name { get; }

    /// <summary>The full path of the asset's file.</summary>
    public string FilePath { get; }

    /// <summary>Whether it is an asset file (.aemf), imported, rather than a file as it is.</summary>
    public bool IsAssetFile { get; }

    /// <summary>What it is; an asset file is what the source it is made from is: a sound, or else a model.</summary>
    public AssetKind Kind { get; }

    /// <summary>Where an asset file was imported from; null for any other file, or one that does not say.</summary>
    public AssetSource Source => source.Value;

    /// <summary>The asset's picture, decoded anew on each call and kept by no one here: a model's from its asset file, an
    /// image's first frame, a scene's or a prefab's from the .png beside it. Given <paramref name="maxPixelSize"/>, it is decoded no larger than that on a side when its
    /// format can be shrunk - so nothing larger is held at all. Null for a kind with none, an asset file with none yet,
    /// or a file that cannot be read.</summary>
    public IRawBitmap ReadThumbnail(uint maxPixelSize = 0)
    {
        try
        {
            var bitmap = Kind switch
            {
                AssetKind.Model => AssetFile.Read(FilePath, AssetFileSection.Thumbnail).Thumbnail is { } png
                    ? BitmapLoader.Load(new MemoryStream(png, false))
                    : null,
                AssetKind.Image => BitmapLoader.Load(FilePath, ImageTypes[Path.GetExtension(FilePath)]),
                AssetKind.Scene when File.Exists(SceneThumbnailOf(FilePath)) =>
                    BitmapLoader.Load(SceneThumbnailOf(FilePath), ImageFileType.Png),
                AssetKind.Prefab when File.Exists(PrefabThumbnailOf(FilePath)) =>
                    BitmapLoader.Load(PrefabThumbnailOf(FilePath), ImageFileType.Png),
                _ => null
            };
            return bitmap == null ? null : CopyFirstFrame(bitmap, maxPixelSize);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private AssetKind GetKind(string extension)
    {
        if (IsAssetFile)
        {
            return SoundExtensions.Contains(extension) ? AssetKind.Sound : AssetKind.Model;
        }

        if (ImageTypes.ContainsKey(extension))
        {
            return AssetKind.Image;
        }

        if (FontExtensions.Contains(extension))
        {
            return AssetKind.Font;
        }

        if (string.Equals(extension, SceneExtension, StringComparison.OrdinalIgnoreCase))
        {
            return AssetKind.Scene;
        }

        if (string.Equals(extension, PrefabExtension, StringComparison.OrdinalIgnoreCase))
        {
            return AssetKind.Prefab;
        }

        return SoundExtensions.Contains(extension) ? AssetKind.Sound : AssetKind.Other;
    }

    private static IRawBitmap CopyFirstFrame(IRawBitmap bitmap, uint maxPixelSize)
    {
        var pixels = bitmap.GetRawPixels(0);
        if (maxPixelSize == 0 || (bitmap.Width <= maxPixelSize && bitmap.Height <= maxPixelSize)
            || !ImageDownscaler.Supports(bitmap.Format))
        {
            return new FrameBitmap(bitmap.Width, bitmap.Height, bitmap.Format, [pixels]);
        }

        var shrunk = ImageDownscaler.FitWithin(pixels, bitmap.Width, bitmap.Height, bitmap.Format, maxPixelSize,
            maxPixelSize, out var width, out var height);
        return new FrameBitmap(width, height, bitmap.Format, [shrunk]);
    }

    private AssetSource ReadSource()
    {
        if (!IsAssetFile)
        {
            return null;
        }

        try
        {
            return AssetFile.Read(FilePath, AssetFileSection.Source).Source;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                              or AssetFormatException)
        {
            return null;
        }
    }
}
