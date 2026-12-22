using System;
using System.Collections.Generic;
using Adamantium.Vulkan.Slang;

namespace Adamantium.EffectsCompiler;

/// <summary>Engine-side adapter over <see cref="Adamantium.Vulkan.Slang.SlangCompiler"/>: engine configuration and type
/// mapping. One instance per effect compile; a session a target is reused across its stages.</summary>
internal sealed class SlangShaderCompiler : IDisposable
{
    private const int SlangWgsl = 28;

    private static readonly Dictionary<string, string> WgslDefines = new() { ["ADAMANTIUM_WGSL"] = "1" };

    private static readonly Dictionary<string, string> WgslComputeDefines =
        new(WgslDefines) { ["ADAMANTIUM_COMPUTE"] = "1" };

    private readonly Dictionary<bool, SlangCompiler> wgslCompilers = [];
    private readonly Dictionary<bool, SlangCompiler> wgslAsSpirvCompilers = [];
    private SlangCompiler spirvCompiler;

    /// <summary>Compiles an entry point to SPIR-V.</summary>
    /// <param name="source">The shader's Slang source.</param>
    /// <param name="entryPoint">The function compiled.</param>
    /// <param name="stage">The stage it is compiled for.</param>
    /// <param name="resolveInclude">Maps an <c>#include</c> path to file contents (null = not found).</param>
    public ShaderCompilationResult Compile(string source, string entryPoint, SlangcStage stage,
        Func<string, string> resolveInclude)
    {
        spirvCompiler ??= CreateSpirvCompiler(null);
        return Compile(spirvCompiler, source, entryPoint, stage, resolveInclude);
    }

    /// <summary>Compiles an entry point to WGSL, as UTF-8 text, with <c>ADAMANTIUM_WGSL</c> defined, and
    /// <c>ADAMANTIUM_COMPUTE</c> for a compute shader.</summary>
    public ShaderCompilationResult CompileWgsl(string source, string entryPoint, SlangcStage stage,
        Func<string, string> resolveInclude) =>
        Compile(CompilerOf(stage, wgslCompilers, CreateWgslCompiler), source, entryPoint, stage, resolveInclude);

    /// <summary>Compiles what <see cref="CompileWgsl"/> does, to SPIR-V: its reflection tells what the WGSL binds.
    /// </summary>
    public ShaderCompilationResult CompileWgslAsSpirv(string source, string entryPoint, SlangcStage stage,
        Func<string, string> resolveInclude) =>
        Compile(CompilerOf(stage, wgslAsSpirvCompilers, CreateSpirvCompiler), source, entryPoint, stage, resolveInclude);

    public void Dispose()
    {
        spirvCompiler?.Dispose();
        spirvCompiler = null;
        foreach (var compilers in new[] { wgslCompilers, wgslAsSpirvCompilers })
        {
            foreach (var compiler in compilers.Values)
            {
                compiler.Dispose();
            }

            compilers.Clear();
        }
    }

    private static SlangCompiler CompilerOf(SlangcStage stage, Dictionary<bool, SlangCompiler> made,
        Func<Dictionary<string, string>, SlangCompiler> create)
    {
        // What a session defines is defined for good: a compute shader, which sees another memory, has one of its own.
        var isCompute = stage == SlangcStage.Compute;
        if (!made.TryGetValue(isCompute, out var compiler))
        {
            compiler = create(isCompute ? WgslComputeDefines : WgslDefines);
            made.Add(isCompute, compiler);
        }

        return compiler;
    }

    private static SlangCompiler CreateWgslCompiler(Dictionary<string, string> defines) => new(
        null,
        options:
        [
            // SlangWgsl is SLANG_WGSL of slang.h's SlangCompileTarget; the Target option stands in for the shim's SPIR-V.
            new SlangcCompilerOption
            {
                Name = (int)SlangcCompilerOptionName.Target,
                ValueKind = 0,
                IntValue0 = SlangWgsl
            }
        ],
        defines: defines);

    private static SlangCompiler CreateSpirvCompiler(Dictionary<string, string> defines) => new(
        EffectCompiler.SpirvProfile,
        options:
        [
            new SlangcCompilerOption
            {
                Name = (int)SlangcCompilerOptionName.VulkanUseEntryPointName,
                ValueKind = 0,
                IntValue0 = 1
            }
        ],
        defines: defines);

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
