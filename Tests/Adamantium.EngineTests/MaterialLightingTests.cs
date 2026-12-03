using System.Collections.Generic;
using Adamantium.ECS.Components;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>Whether a material's metalness and roughness count follows its lighting model, and a view hears of it.</summary>
[TestFixture]
public class MaterialLightingTests
{
    [Test]
    public void APhysicallyLitMaterial_SaysSo_AndAViewHearsOfIt()
    {
        var material = new Material();
        var heard = new List<string>();
        material.PropertyChanged += (_, change) => heard.Add(change.PropertyName);
        var before = material.IsPhysicallyBased;

        material.Lighting = LightingModel.PBR;

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False, "a new material is lit by Blinn-Phong");
            Assert.That(material.IsPhysicallyBased, Is.True);
            Assert.That(heard, Does.Contain(nameof(Material.IsPhysicallyBased)));
        });
    }
}
