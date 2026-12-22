using System;
using System.Collections.Generic;
using Adamantium.Vulkan.Slang;

namespace Adamantium.EffectsCompiler;

/// <summary>Engine-side adapter over <see cref="Adamantium.Vulkan.Slang.SlangCompiler"/>: engine configuration and type
/// mapping. One instance per effect compile; a session a target is reused across its stages.</summary>
internal sealed class SlangShaderCompiler : IDisposable
{
    // SLANG_METAL and SLANG_WGSL of slang.h's SlangCompileTarget.
    private const int SlangMetal = 24;
    private const int SlangWgsl = 28;

    // What Slang refuses for Metal: any index may differ between pixels there, and clip is a discard.
    private const string MissingInMetal = """
        #define NonUniformResourceIndex(index) (index)
        #define clip(value) adamantiumClip(value)
        void adamantiumClip(float value) { if (value < 0) discard; }
        void adamantiumClip(float2 value) { if (any(value < 0)) discard; }
        void adamantiumClip(float3 value) { if (any(value < 0)) discard; }
        void adamantiumClip(float4 value) { if (any(value < 0)) discard; }

        """;

    private SlangCompiler spirvCompiler;
    private SlangCompiler wgslCompiler;
    private SlangCompiler metalCompiler;

    /// <summary>Compiles an entry point to SPIR-V.</summary>
    /// <param name="source">The shader's Slang source.</param>
    /// <param name="entryPoint">The function compiled.</param>
    /// <param name="stage">The stage it is compiled for.</param>
    /// <param name="resolveInclude">Maps an <c>#include</c> path to file contents (null = not found).</param>
    public ShaderCompilationResult Compile(string source, string entryPoint, SlangcStage stage,
        Func<string, string> resolveInclude)
    {
        spirvCompiler ??= new SlangCompiler(
            EffectCompiler.SpirvProfile,
            options:
            [
                new SlangcCompilerOption
                {
                    Name = (int)SlangcCompilerOptionName.VulkanUseEntryPointName,
                    ValueKind = 0,
                    IntValue0 = 1
                }
            ]);
        return Compile(spirvCompiler, source, entryPoint, stage, resolveInclude);
    }

    /// <summary>Compiles an entry point to WGSL, as UTF-8 text, with <c>ADAMANTIUM_WGSL</c> defined.</summary>
    public ShaderCompilationResult CompileWgsl(string source, string entryPoint, SlangcStage stage,
        Func<string, string> resolveInclude)
    {
        wgslCompiler ??= CreateCompiler(SlangWgsl, "ADAMANTIUM_WGSL");
        return Compile(wgslCompiler, source, entryPoint, stage, resolveInclude);
    }

    /// <summary>Compiles an entry point to the Metal Shading Language, as UTF-8 text, with <c>ADAMANTIUM_METAL</c>
    /// defined.</summary>
    public ShaderCompilationResult CompileMetal(string source, string entryPoint, SlangcStage stage,
        Func<string, string> resolveInclude)
    {
        metalCompiler ??= CreateCompiler(SlangMetal, "ADAMANTIUM_METAL");
        return Compile(metalCompiler, MissingInMetal + source, entryPoint, stage, resolveInclude);
    }

    public void Dispose()
    {
        spirvCompiler?.Dispose();
        spirvCompiler = null;
        wgslCompiler?.Dispose();
        wgslCompiler = null;
        metalCompiler?.Dispose();
        metalCompiler = null;
    }

    private static SlangCompiler CreateCompiler(int target, string define) => new(
        null,
        options:
        [
            // Stands in for the shim's SPIR-V.
            new SlangcCompilerOption
            {
                Name = (int)SlangcCompilerOptionName.Target,
                ValueKind = 0,
                IntValue0 = target
            }
        ],
        defines: new Dictionary<string, string> { [define] = "1" });

    private static ShaderCompilationResult Compile(SlangCompiler compiler, string source, string entryPoint,
        SlangcStage stage, Func<string, string> resolveInclude)
    {
        compiler.IncludeResolver = resolveInclude;
        try
        {
            var result = compiler.Compile(source, entryPoint, stage);
            return new ShaderCompilationResult
            {
                Bytecode = result.Spirv,
                HasErrors = !result.Success,
                Errors = result.Diagnostics
            };
        }
        finally
        {
            compiler.IncludeResolver = null;
        }
    }
}
