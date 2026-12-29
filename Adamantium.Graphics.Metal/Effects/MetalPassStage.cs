using System;
using Adamantium.EffectsCompiler;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>One shader of a pass: its function in a library of its own, and what it is given.</summary>
internal sealed class MetalPassStage : IDisposable
{
    private readonly Library _library;

    public MetalPassStage(MetalMainGraphicsDevice main, EffectStage stage, MetalShader shader, EffectData.Pass pass,
        MetalPassLayout layout, string name)
    {
        using var pool = AutoreleasePool.Create();
        Stage = stage;
        _library = main.CompileLibrary(name, shader.Code);
        // Metal ends the process over a constant left to be specialized; so, each has its default.
        using var function = new LibraryFunctionDescriptor { Name = shader.EntryPoint, Library = _library };
        Function = new SpecializedFunctionDescriptor { FunctionDescriptor = function };

        try
        {
            // Reflection gives a shader with nothing bound no list at all.
            var declared = _library.ReflectionForFunction(shader.EntryPoint)?.Bindings ?? [];
            // What a task shader hands to its mesh shaders is Metal's to bind.
            declared = Array.FindAll(declared, binding => binding.Type != BindingType.ObjectPayload);
            Bindings = Array.ConvertAll(declared, binding => new MetalBinding(binding, pass, layout));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public EffectStage Stage { get; }

    public FunctionDescriptor Function { get; }

    public MetalBinding[] Bindings { get; }

    public bool ReadsTextures => Array.Exists(Bindings,
        binding => binding.Kind == BindingType.Texture || binding.IsTextureTable);

    public void Dispose()
    {
        Function.Dispose();
        _library.Dispose();
    }
}
