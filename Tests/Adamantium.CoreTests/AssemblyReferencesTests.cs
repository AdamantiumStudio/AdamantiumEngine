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
        var references = AssemblyReferences.Get(typeof(AssemblyReferences).Assembly).Select(name => name.Name);

        Assert.That(references, Does.Contain("System.Runtime").And.Not.Contain("nunit.framework"));
    }
}
