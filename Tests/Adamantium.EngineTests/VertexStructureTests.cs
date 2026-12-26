using System.Linq;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Imaging;
using NUnit.Framework;

namespace Adamantium.EngineTests;

[TestFixture]
public class VertexStructureTests
{
    [Test]
    public void TheInputs_ComeInTheOrderTheyLieInMemory()
    {
        var structure = VertexStructure.Of(typeof(VertexWithFieldsOutOfOrder));

        Assert.That(structure.Inputs.Select(input => (input.Format, input.Offset)), Is.EqualTo(new[]
        {
            (PixelFormat.R32G32B32_SFLOAT, 0u),
            (PixelFormat.R32G32_SFLOAT, 12u),
            (PixelFormat.R32_UINT, 20u)
        }));
        Assert.That(structure.Stride, Is.EqualTo(24));
    }
}
