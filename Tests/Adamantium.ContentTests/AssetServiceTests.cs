using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.Graphics.Core.Assets;
using NUnit.Framework;

namespace Adamantium.ContentTests;

/// <summary>What the asset service keeps, how often it reads, and what it throws.</summary>
[TestFixture]
public class AssetServiceTests
{
    private static readonly AssetLoadOptions Cached = new() { AllowDuplication = false, IgnoreRootDirectory = true };

    [Test]
    public void ACachedAsset_IsReadOnce_ThoughLoadedAtTheSameTimeFromManyThreads()
    {
        var reader = new CountingReader { Delay = TimeSpan.FromMilliseconds(50) };
        var assets = CreateService(reader);

        var loads = Enumerable.Range(0, 8).Select(_ => Task.Run(() => assets.Load<Asset>("a", Cached))).ToArray();
        Task.WaitAll(loads);

        Assert.Multiple(() =>
        {
            Assert.That(reader.Reads, Is.EqualTo(1));
            Assert.That(loads.Select(load => load.Result).Distinct().Count(), Is.EqualTo(1));
        });
    }

    [Test]
    public void AFile_IsNamedByItsPathInTheFolderThatHoldsIt()
    {
        var assets = CreateService(new CountingReader());
        var root = Path.Combine(Path.GetTempPath(), "Named content");
        var beside = Path.Combine(Path.GetTempPath(), "Named content 2", "Truck.aprefab");
        assets.Resolvers.Add(new FileSystemAssetResolver(root));

        Assert.Multiple(() =>
        {
            Assert.That(assets.NameOf(Path.Combine(root, "Trucks", "Truck.aprefab")), Is.EqualTo("Trucks/Truck.aprefab"));
            Assert.That(assets.NameOf("Trucks/Truck.aprefab"), Is.EqualTo("Trucks/Truck.aprefab"));
            Assert.That(assets.NameOf(beside), Is.EqualTo(beside));
        });
    }

    [Test]
    public void WithNoOptions_EachLoadReadsAnew()
    {
        var reader = new CountingReader();
        var assets = CreateService(reader);

        var first = assets.Load<Asset>("a");
        var second = assets.Load<Asset>("a");

        Assert.Multiple(() =>
        {
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(reader.Reads, Is.EqualTo(2));
        });
    }

    [Test]
    public void UnloadingByName_ForgetsAndDisposesTheCachedAsset()
    {
        var assets = CreateService(new CountingReader());
        var asset = assets.Load<Asset>("a", Cached);

        var unloaded = assets.Unload<Asset>("a");

        Assert.Multiple(() =>
        {
            Assert.That(unloaded, Is.True);
            Assert.That(asset.IsDisposed, Is.True);
            Assert.That(assets.Load<Asset>("a", Cached), Is.Not.SameAs(asset));
            Assert.That(assets.Unload<Asset>("b"), Is.False);
        });
    }

    // A picture taken as colors and the same one taken as data are two textures, each cached; unloading the name drops
    // both.
    [Test]
    public void LoadsOfOneNameInTwoVariants_AreCachedSeparately_AndUnloadedTogether()
    {
        var assets = CreateService(new CountingReader());
        var colors = new TextureLoadOptions
        {
            AllowDuplication = false, IgnoreRootDirectory = true, ColorSpace = TextureColorSpace.Srgb
        };
        var data = new TextureLoadOptions
        {
            AllowDuplication = false, IgnoreRootDirectory = true, ColorSpace = TextureColorSpace.Linear
        };

        var asColors = assets.Load<Asset>("a", colors);
        var asData = assets.Load<Asset>("a", data);

        Assert.Multiple(() =>
        {
            Assert.That(asData, Is.Not.SameAs(asColors), "two variants, two assets");
            Assert.That(assets.Load<Asset>("a", colors), Is.SameAs(asColors), "each cached");
            Assert.That(assets.Unload<Asset>("a"), Is.True);
            Assert.That(asColors.IsDisposed && asData.IsDisposed, Is.True, "both let go of");
        });
    }

    // A variant is compared by its values, not by the options object: new options of the same values give the same
    // asset, a load without mip levels another.
    [Test]
    public void AVariant_IsComparedByItsValues()
    {
        var assets = CreateService(new CountingReader());
        var first = assets.Load<Asset>("a", TextureLoadOptions.Colors);

        Assert.Multiple(() =>
        {
            Assert.That(assets.Load<Asset>("a", TextureLoadOptions.Colors), Is.SameAs(first), "the same values");
            Assert.That(assets.Load<Asset>("a", new TextureLoadOptions
            {
                AllowDuplication = false, ColorSpace = TextureColorSpace.Srgb, GenerateMipmaps = false
            }), Is.Not.SameAs(first), "without mip levels");
        });
    }

    [Test]
    public void ADisposedAsset_IsReadAgain()
    {
        var assets = CreateService(new CountingReader());
        var asset = assets.Load<Asset>("a", Cached);

        asset.Dispose();

        Assert.That(assets.Load<Asset>("a", Cached), Is.Not.SameAs(asset));
    }

    [Test]
    public void AFailedLoad_IsNotCached()
    {
        var reader = new CountingReader { FailFirst = true };
        var assets = CreateService(reader);

        Assert.Throws<InvalidOperationException>(() => assets.Load<Asset>("a", Cached));

        Assert.That(assets.Load<Asset>("a", Cached), Is.Not.Null);
    }

    [Test]
    public void AnAssetBeingRead_IsDisposedOnceRead_WhenUnloaded()
    {
        var reader = new CountingReader { Delay = TimeSpan.FromMilliseconds(100) };
        var assets = CreateService(reader);
        var load = assets.LoadAsync<Asset>("a", Cached);

        assets.Unload();
        var asset = load.Result;

        Assert.That(SpinWait.SpinUntil(() => asset.IsDisposed, TimeSpan.FromSeconds(5)), Is.True);
    }

    [Test]
    public void TheMissingAndTheUnreadable_ThrowWhatTheySay()
    {
        var assets = CreateService(new CountingReader());

        Assert.Multiple(() =>
        {
            Assert.Throws<AssetNotFoundException>(() => assets.Load<Asset>("nowhere/missing.bin", Cached));
            Assert.Throws<NotSupportedException>(() => assets.Load<string>("a", Cached));
        });
    }

    // A reader working before it returns - as the model and texture readers do - must not hold up the caller.
    [TestCase(false)]
    [TestCase(true)]
    public void LoadAsync_ReadsOffTheCallersThread(bool cached)
    {
        var reader = new CountingReader { Blocking = TimeSpan.FromMilliseconds(300) };
        var assets = CreateService(reader);

        var load = assets.LoadAsync<Asset>("a", cached ? Cached : null);

        Assert.Multiple(() =>
        {
            Assert.That(load.IsCompleted, Is.False);
            Assert.That(load.Result, Is.Not.Null);
        });
    }

    [Test]
    public void TheReader_IsGivenTheLoadsOptions()
    {
        var reader = new CountingReader();
        var assets = CreateService(reader);

        assets.Load<Asset>("a", Cached);

        Assert.That(reader.LastOptions, Is.SameAs(Cached));
    }

    private static readonly AssetLoadOptions Watched = new()
    {
        AllowDuplication = false, IgnoreRootDirectory = true, WatchesFile = true
    };

    // A cached, watched asset's file written again - three writes in a burst, as a save may be: the service lets go of
    // its copy and says so once, and the next load reads the file again.
    [Test]
    public void AWatchedAssetsFileWrittenAgain_IsLetGoOfAndSaidOnce()
    {
        using var folder = new TemporaryAssetFolder();
        var file = folder.Write("ground.txt", "first");
        var reader = new CountingReader();
        using var assets = CreateService(reader);
        var said = new List<AssetChangedEventArgs>();
        using var heard = new ManualResetEventSlim();
        assets.AssetChanged += (_, e) =>
        {
            lock (said) said.Add(e);
            heard.Set();
        };

        var first = assets.Load<Asset>(file, Watched);
        File.WriteAllText(file, "second");
        File.WriteAllText(file, "third");
        File.WriteAllText(file, "fourth");
        var wasHeard = heard.Wait(TimeSpan.FromSeconds(10));
        Thread.Sleep(300);

        Assert.Multiple(() =>
        {
            Assert.That(wasHeard, Is.True, "the change was said");
            Assert.That(said, Has.Count.EqualTo(1), "once for the burst");
            Assert.That(said[0].AssetType, Is.EqualTo(typeof(Asset)));
            Assert.That(said[0].AssetName, Is.EqualTo(file));
            Assert.That(said[0].AssetPath, Is.EqualTo(Path.GetFullPath(file)).IgnoreCase);
            Assert.That(first.IsDisposed, Is.False, "the copy held is the holder's");
            Assert.That(assets.Load<Asset>(file, Watched), Is.Not.SameAs(first), "read again");
            Assert.That(reader.Reads, Is.EqualTo(2));
        });
    }

    // Cached first by a load that did not ask to watch, then asked by one that does: watched from then on, the copy is the
    // same until the file is written again.
    [Test]
    public void AnAssetCachedUnwatched_IsWatchedOnceALoadAsks()
    {
        using var folder = new TemporaryAssetFolder();
        var file = folder.Write("ground.txt", "first");
        using var assets = CreateService(new CountingReader());
        using var heard = new ManualResetEventSlim();
        assets.AssetChanged += (_, _) => heard.Set();

        var unwatched = assets.Load<Asset>(file, Cached);
        var watched = assets.Load<Asset>(file, Watched);
        File.WriteAllText(file, "second");

        Assert.Multiple(() =>
        {
            Assert.That(watched, Is.SameAs(unwatched), "the cached copy");
            Assert.That(heard.Wait(TimeSpan.FromSeconds(10)), Is.True, "the change was said");
        });
    }

    // Not asked to watch, or unloaded since: a file written again says nothing, and the cached copy stays.
    [Test]
    public void AnAssetNotWatched_OrUnloaded_SaysNothingWhenItsFileChanges()
    {
        using var folder = new TemporaryAssetFolder();
        var cached = folder.Write("cached.txt", "first");
        var unloaded = folder.Write("unloaded.txt", "first");
        using var assets = CreateService(new CountingReader());
        var said = 0;
        assets.AssetChanged += (_, _) => Interlocked.Increment(ref said);

        var cachedCopy = assets.Load<Asset>(cached, Cached);
        assets.Load<Asset>(unloaded, Watched);
        assets.Unload<Asset>(unloaded);
        File.WriteAllText(cached, "second");
        File.WriteAllText(unloaded, "second");
        Thread.Sleep(600);

        Assert.Multiple(() =>
        {
            Assert.That(Volatile.Read(ref said), Is.Zero);
            Assert.That(assets.Load<Asset>(cached, Cached), Is.SameAs(cachedCopy));
        });
    }

    // An embedded asset has no file: asked to watch it, the service loads it all the same.
    [Test]
    public void AnEmbeddedAssetAskedToBeWatched_LoadsAsEver()
    {
        using var assets = CreateService(new CountingReader());

        Assert.That(() => assets.Load<Asset>("a", Watched), Throws.Nothing);
    }

    private static AssetService CreateService(CountingReader reader)
    {
        var assets = new AssetService(new AdamantiumDependencyContainer(), new Satellites());
        assets.Resolvers.Add(new FileSystemAssetResolver());
        assets.Readers[typeof(Asset)] = reader;
        assets.Embed("a", [1]);
        return assets;
    }

    private sealed class Asset : DisposableObject;

    private sealed class CountingReader : IAssetReader
    {
        private int reads;

        public TimeSpan Delay { get; init; }

        public TimeSpan Blocking { get; init; }

        public bool FailFirst { get; init; }

        public int Reads => Volatile.Read(ref reads);

        public object LastOptions { get; private set; }

        public async Task<object> ReadAssetAsync(IAssetService assets, AssetReaderParameters parameters)
        {
            var count = Interlocked.Increment(ref reads);
            LastOptions = parameters.Options;
            if (Blocking > TimeSpan.Zero)
            {
                Thread.Sleep(Blocking);
            }

            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay);
            }

            if (FailFirst && count == 1)
            {
                throw new InvalidOperationException("the first read fails");
            }
            return new Asset();
        }
    }
}
