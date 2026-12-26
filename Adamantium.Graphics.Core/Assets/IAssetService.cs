using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;

namespace Adamantium.Graphics.Core.Assets;

/// <summary>Loads assets by name, safe to call from several threads at once.</summary>
public interface IAssetService
{
   /// <summary>The process-wide services, for a reader that needs one to build its asset.</summary>
   IDependencyResolver ServiceProvider { get; }

   /// <summary>The one-of-a-kind objects of the service's owner - its graphics device service, say - for a reader that
   /// needs them.</summary>
   Satellites Satellites { get; }

   /// <summary>Whether the asset, named with its extension, is embedded or found by a resolver.</summary>
   bool Exists(string assetName);

   /// <summary>The full path of the file the asset, named with its extension and taken from the root directory, loads
   /// from - its asset file when it has one; null when no resolver finds it, an embedded asset included. Throws
   /// <see cref="InvalidOperationException"/> when there is no resolver.</summary>
   string Resolve(string assetName);

   /// <summary>The name the file at <paramref name="path"/> loads by: its path in the folder of the resolver that finds
   /// it there, with '/' between folders; the path itself when none does.</summary>
   string NameOf(string path);

   /// <summary>The assets of <paramref name="folder"/>, not of the folders in it, ordered by name: an asset file stands
   /// for the source beside it, which is not listed itself; hidden files are left out. Nothing is loaded. Throws
   /// <see cref="System.IO.DirectoryNotFoundException"/> for a folder that is not there.</summary>
   IReadOnlyList<AssetFileInfo> GetAssets(string folder);

   /// <summary>Makes <paramref name="data"/> loadable as the asset <paramref name="assetName"/>, as an asset carried
   /// inside another (an image inside a model) is: it then loads, is held and is loaded again for a new device like one
   /// read from a file. An asset already cached stays as it was when other bytes are embedded under its name, so a name
   /// should say what the bytes hold.</summary>
   void Embed(string assetName, byte[] data);

   /// <summary>Loads an asset by its name with its extension; <see cref="AssetLoadOptions"/> say whether it is cached.
   /// Throws <see cref="AssetNotFoundException"/> when it is neither embedded nor found, and
   /// <see cref="NotSupportedException"/> when no reader reads its type.</summary>
   T Load<T>(string assetName, object options = null);

   /// <summary><see cref="Load{T}"/>, asynchronously.</summary>
   Task<T> LoadAsync<T>(string assetName, object options = null);

   /// <summary><see cref="Load{T}"/> with the type given at run time.</summary>
   object Load(Type assetType, string assetName, object options = null);

   /// <summary>Forgets and disposes every asset cached; one still being read is disposed once it is.</summary>
   void Unload();

   /// <summary>Forgets and disposes a cached asset; false when it is not.</summary>
   bool Unload<T>(string assetName);

   /// <summary>Forgets and disposes a cached asset; false when it is not.</summary>
   bool Unload(Type assetType, string assetName);

   /// <summary>The file of an asset loaded with <see cref="AssetLoadOptions.WatchesFile"/> changed on disk: the service
   /// let go of its copy, and the next load reads the file again. Raised off any thread, once for a burst of writes.
   /// </summary>
   event EventHandler<AssetChangedEventArgs> AssetChanged;
}
