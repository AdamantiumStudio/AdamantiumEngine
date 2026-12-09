using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

public class SoundAssetTests
{
    // A live sound has no end, so it is refused rather than read for ever.
    [Test]
    public void ALiveSound_IsNeverReadWhole() =>
        Assert.That(() => SoundAsset.ReadWhole(new TricklingStorage()), Throws.ArgumentException);
}
