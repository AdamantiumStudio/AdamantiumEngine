using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Adamantium.Core.Reflection;
using Serilog;

namespace Adamantium.Engine.EntityServices;

/// <summary>Names a <see cref="RenderingProcessor"/> a library brings to the scenes of a game that uses it: put on the
/// library's assembly, it has the game's universe attach one of that processor to the rendering of its output once the
/// game's code - or code it refers to - is given. The processor is made by its public constructor taking nothing.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class SceneRenderingProcessorAttribute : Attribute
{
    public SceneRenderingProcessorAttribute(Type processorType)
    {
        ProcessorType = processorType;
    }

    /// <summary>The processor the library brings.</summary>
    public Type ProcessorType { get; }

    /// <summary>The processors named by <paramref name="code"/> and by the assemblies it refers to, through any depth,
    /// each once, in the order found; those that are no <see cref="RenderingProcessor"/> or cannot be made by a
    /// constructor taking nothing are left out and logged. An assembly referred to that cannot be loaded is passed over.
    /// </summary>
    public static IReadOnlyList<Type> FindProcessors(IReadOnlyList<Assembly> code)
    {
        ArgumentNullException.ThrowIfNull(code);

        var found = new List<Type>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var waiting = new Queue<Assembly>();
        foreach (var assembly in code)
        {
            if (seen.Add(assembly.FullName ?? assembly.GetName().Name ?? string.Empty))
                waiting.Enqueue(assembly);
        }

        while (waiting.Count > 0)
        {
            var assembly = waiting.Dequeue();
            foreach (var named in NamedBy(assembly))
            {
                if (IsMadeProcessor(named.ProcessorType, assembly) && !found.Contains(named.ProcessorType))
                    found.Add(named.ProcessorType);
            }

            foreach (var reference in AssemblyReferences.Get(assembly))
            {
                if (IsOfThePlatform(reference) || !seen.Add(reference.FullName))
                    continue;

                if (Load(reference, assembly) is { } referred)
                    waiting.Enqueue(referred);
            }
        }

        return found;
    }

    // Reading an assembly's attributes resolves the types they name: one in an assembly not shipped leaves it out, logged.
    private static IEnumerable<SceneRenderingProcessorAttribute> NamedBy(Assembly assembly)
    {
        try
        {
            return assembly.GetCustomAttributes<SceneRenderingProcessorAttribute>();
        }
        catch (Exception exception) when (exception is FileNotFoundException or FileLoadException or TypeLoadException)
        {
            Log.Logger.Error(exception, "The scene's rendering processors {Assembly} names could not be read",
                assembly.GetName().Name);
            return [];
        }
    }

    private static bool IsMadeProcessor(Type type, Assembly by)
    {
        if (type != null && typeof(RenderingProcessor).IsAssignableFrom(type) && !type.IsAbstract
            && type.GetConstructor(Type.EmptyTypes) != null)
            return true;

        Log.Logger.Error("{Assembly} names {Processor} as a scene's rendering processor; it is none that can be made",
            by.GetName().Name, type?.FullName);
        return false;
    }

    // The runtime's own assemblies name no processor: not loaded only to be read.
    private static bool IsOfThePlatform(AssemblyName name) =>
        name.Name is { } simple && (simple is "mscorlib" or "netstandard" || simple.StartsWith("System", StringComparison.Ordinal)
                                    || simple.StartsWith("Microsoft.", StringComparison.Ordinal));

    // In the context of the assembly that refers to it, as its code would load it.
    private static Assembly Load(AssemblyName name, Assembly referrer)
    {
        try
        {
            var context = AssemblyLoadContext.GetLoadContext(referrer) ?? AssemblyLoadContext.Default;
            return context.LoadFromAssemblyName(name);
        }
        catch (Exception exception) when (exception is FileNotFoundException or FileLoadException or BadImageFormatException)
        {
            return null;
        }
    }
}
