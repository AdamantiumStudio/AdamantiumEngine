using System.Linq;
using Adamantium.Core.Reflection;
using NUnit.Framework;

namespace Adamantium.CoreTests;

[TestFixture]
public class AssemblyReferencesTests
{
    [Test]
    public void TheReferences_AreThoseTheAssemblyWasBuiltWith()
    {
        var references = AssemblyReferences.Get(typeof(AssemblyReferencesTests).Assembly).Select(name => name.Name);

        Assert.That(references, Does.Contain(typeof(AssemblyReferences).Assembly.GetName().Name)
            .And.Not.Contain(typeof(AssemblyReferencesTests).Assembly.GetName().Name));
    }
}
