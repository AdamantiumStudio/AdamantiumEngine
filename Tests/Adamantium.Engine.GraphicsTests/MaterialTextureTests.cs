using System;
using Adamantium.ECS.Components;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A material's texture slots: each reads and writes the property it stands for.</summary>
[TestFixture]
public class MaterialTextureTests
{
    private IGraphicsDevice _device;

    [SetUp]
    public void MakeDevice()
    {
        _device = GpuFixture.CreateRenderDevice();
    }

    [TearDown]
    public void ReleaseDevices()
    {
        GpuFixture.ReleaseRenderDevices();
    }

    // A texture put in a slot is the slot's property, read back by the slot, and where it came from is the slot's path.
    [Test]
    public void EachSlot_IsItsOwnProperty()
    {
        using var texture = TextureCube.OfColor(_device, Vector4F.One);
        var material = new Material
        {
            TexturePath = "albedo", MetallicRoughnessPath = "metal", NormalMapPath = "normal",
            OcclusionMapPath = "occlusion", EmissiveMapPath = "emission"
        };
        foreach (var slot in Enum.GetValues<MaterialTexture>())
        {
            material.SetTexture(slot, texture);
        }

        Assert.Multiple(() =>
        {
            Assert.That(material.Texture, Is.SameAs(texture));
            Assert.That(material.MetallicRoughnessTexture, Is.SameAs(texture));
            Assert.That(material.NormalTexture, Is.SameAs(texture));
            Assert.That(material.OcclusionTexture, Is.SameAs(texture));
            Assert.That(material.EmissiveTexture, Is.SameAs(texture));
            foreach (var slot in Enum.GetValues<MaterialTexture>())
            {
                Assert.That(material.GetTexture(slot), Is.SameAs(texture), slot.ToString());
            }

            Assert.That(material.GetTexturePath(MaterialTexture.Albedo), Is.EqualTo("albedo"));
            Assert.That(material.GetTexturePath(MaterialTexture.MetallicRoughness), Is.EqualTo("metal"));
            Assert.That(material.GetTexturePath(MaterialTexture.Normal), Is.EqualTo("normal"));
            Assert.That(material.GetTexturePath(MaterialTexture.Occlusion), Is.EqualTo("occlusion"));
            Assert.That(material.GetTexturePath(MaterialTexture.Emissive), Is.EqualTo("emission"));
        });
    }

    // Albedo and emission hold colors; the other slots hold data.
    [Test]
    public void AlbedoAndEmission_HoldColors()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MaterialTexture.Albedo.HoldsColors(), Is.True);
            Assert.That(MaterialTexture.Emissive.HoldsColors(), Is.True);
            Assert.That(MaterialTexture.MetallicRoughness.HoldsColors(), Is.False);
            Assert.That(MaterialTexture.Normal.HoldsColors(), Is.False);
            Assert.That(MaterialTexture.Occlusion.HoldsColors(), Is.False);
        });
    }
}
