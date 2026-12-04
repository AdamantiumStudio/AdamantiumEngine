using System;
using System.IO;

namespace Adamantium.ContentTests;

/// <summary>A folder of its own under the temporary one, for a test's asset files; gone with it.</summary>
internal sealed class TemporaryAssetFolder : IDisposable
{
    public TemporaryAssetFolder()
    {
        Folder = Path.Combine(Path.GetTempPath(), "adamantium-assets-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
    }

    public string Folder { get; }

    /// <summary>Writes <paramref name="text"/> to the file <paramref name="name"/> in it and gives its path.</summary>
    public string Write(string name, string text)
    {
        var file = Path.Combine(Folder, name);
        File.WriteAllText(file, text);
        return file;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Folder, true);
        }
        catch (IOException)
        {
            // A watcher a moment late letting go: the temporary folder is cleaned up later.
        }
    }
}
