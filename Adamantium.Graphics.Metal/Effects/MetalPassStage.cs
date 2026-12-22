using System;
using Adamantium.EffectsCompiler;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>One shader of a pass: its function in a library of its own, and what it is given.</summary>
internal sealed class MetalPassStage : IDisposable
{
    private readonly Library _library;

    public MetalPassStage(MetalMainGraphicsDevice main, EffectStage stage, EffectData.Pass pass,
        EffectData.Shader shader, string name)
    {
        using var pool = AutoreleasePool.Create();
        Stage = stage;
        _library = main.CompileLibrary(name, shader.Metal);
        Function = new LibraryFunctionDescriptor { Name = shader.EntryPoint, Library = _library };

        try
        {
            // Reflection gives a shader with nothing bound no list at all.
            var declared = _library.ReflectionForFunction(shader.EntryPoint)?.Bindings ?? [];
            Bindings = Array.ConvertAll(declared, binding => new MetalBinding(binding, pass, shader));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public EffectStage Stage { get; }

    public LibraryFunctionDescriptor Function { get; }

    public MetalBinding[] Bindings { get; }

    public void Dispose()
    {
        Function.Dispose();
        _library.Dispose();
    }
}
