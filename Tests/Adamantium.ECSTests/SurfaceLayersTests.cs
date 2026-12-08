using System;
using Adamantium.ECS.Components;
using Adamantium.Graphics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary>A set of surface layers takes one to four tiles, each running some way, seen some way.</summary>
[TestFixture]
public class SurfaceLayersTests
{
    [Test]
    public void ASetOfNoTiles_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurfaceLayers([], 1, 1));
    }

    [Test]
    public void ASetOfFiveTiles_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurfaceLayers(new Texture[5], 1, 1));
    }

    [Test]
    public void ASetMissingATile_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => new SurfaceLayers(new Texture[2], 1, 1));
    }

    [TestCase(0f, 1f)]
    [TestCase(-1f, 1f)]
    [TestCase(float.NaN, 1f)]
    [TestCase(1f, 0f)]
    [TestCase(1f, float.PositiveInfinity)]
    public void ATileOrFadeOfNoLength_IsRefused(float tileSize, float fadeDistance)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurfaceLayers(new Texture[1], tileSize, fadeDistance));
    }
}
