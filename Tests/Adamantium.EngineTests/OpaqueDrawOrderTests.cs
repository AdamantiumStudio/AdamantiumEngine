using System.Collections.Generic;
using System.Linq;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Rendering;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The opaque meshes are drawn nearest first, so the depth test turns away what they hide before it is shaded;
/// meshes as near are drawn in the order they were met, every frame alike - two in one place never trade places.</summary>
[TestFixture]
public class OpaqueDrawOrderTests
{
    [Test]
    public void TheNearest_IsDrawnFirst()
    {
        var groups = new List<MeshDrawGroup> { Group(400, 0), Group(1, 1), Group(25, 2) };

        ForwardPlusRenderingProcessor.SortNearestFirst(groups);

        Assert.That(groups.Select(group => group.Met), Is.EqualTo(new[] { 1, 2, 0 }));
    }

    [Test]
    public void MeshesAsNear_KeepTheOrderTheyWereMetIn()
    {
        var groups = Enumerable.Range(0, 40).Select(met => Group(met % 2 == 0 ? 9 : 4, met)).ToList();

        ForwardPlusRenderingProcessor.SortNearestFirst(groups);

        var expected = Enumerable.Range(0, 40).Where(met => met % 2 == 1).Concat(Enumerable.Range(0, 40).Where(met => met % 2 == 0));
        Assert.That(groups.Select(group => group.Met), Is.EqualTo(expected));
    }

    [Test]
    public void WhatDrawsWhateverTheDepth_OrLeavesItAsItIs_IsDrawnLast_InTheOrderMet()
    {
        var groups = new List<MeshDrawGroup>
        {
            Group(4, 0, depthTest: false), Group(400, 1), Group(1, 2, depthWrite: false), Group(25, 3)
        };

        ForwardPlusRenderingProcessor.SortNearestFirst(groups);

        Assert.That(groups.Select(group => group.Met), Is.EqualTo(new[] { 3, 1, 0, 2 }));
    }

    private static MeshDrawGroup Group(float nearestSquared, int met, bool depthTest = true, bool depthWrite = true) => new()
    {
        NearestSquared = nearestSquared,
        Met = met,
        Key = new MeshDrawKey(null, null, CullModeFlagBits.None, depthTest, depthWrite, false, null)
    };
}
