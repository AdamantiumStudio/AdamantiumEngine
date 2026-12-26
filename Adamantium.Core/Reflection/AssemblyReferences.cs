using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Adamantium.Core.Reflection;

/// <summary>What an assembly refers to, in an application compiled ahead of time too.</summary>
public static class AssemblyReferences
{
    /// <summary>Gets the names of the assemblies <paramref name="assembly"/> refers to. Compiled ahead of time it does
    /// not know them: there they are all the others the application is made of.</summary>
    public static AssemblyName[] Get(Assembly assembly)
    {
        // Off in an application compiled ahead of time, and only there.
        if (RuntimeFeature.IsDynamicCodeSupported)
        {
            return assembly.GetReferencedAssemblies();
        }

        return
        [
            .. AppDomain.CurrentDomain.GetAssemblies()
                .Where(other => other != assembly)
                .Select(other => other.GetName())
        ];
    }
}
