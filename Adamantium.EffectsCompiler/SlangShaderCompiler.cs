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

    private SlangCompiler spirvCompiler;
    private SlangCompiler wgslCompiler;
    private SlangCompiler wgslAsSpirvCompiler;

    /// <summary>Compiles an entry point to SPIR-V, a vertex shader's position invariant.</summary>
    /// <param name="source">The shader's Slang source.</param>
    /// <param name="entryPoint">The function compiled.</param>
    /// <param name="stage">The stage it is compiled for.</param>
    /// <param name="resolveInclude">Maps an <c>#include</c> path to file contents (null = not found).</param>
    public ShaderCompilationResult Compile(string source, string entryPoint, SlangcStage stage,
        Func<string, string> resolveInclude)
    {
        spirvCompiler ??= CreateSpirvCompiler(null);
        var result = Compile(spirvCompiler, source, entryPoint, stage, resolveInclude);
        if (stage == SlangcStage.Vertex && result.Bytecode != null)
        {
            result.Bytecode = SpirvPosition.MarkInvariant(result.Bytecode);
        }

        return result;
    }

    /// <summary>Compiles an entry point to WGSL, as UTF-8 text, with <c>ADAMANTIUM_WGSL</c> defined.</summary>
    public ShaderCompilationResult CompileWgsl(string source, string entryPoint, SlangcStage stage,
        Func<string, string> resolveInclude)
    {
        // SlangWgsl is SLANG_WGSL of slang.h's SlangCompileTarget; the Target option stands in for the shim's SPIR-V.
        wgslCompiler ??= new SlangCompiler(
            null,
            options:
            [
                new SlangcCompilerOption
                {
                    Name = (int)SlangcCompilerOptionName.Target,
                    ValueKind = 0,
                    IntValue0 = SlangWgsl
                }
            ],
            defines: WgslDefines);
        return Compile(wgslCompiler, source, entryPoint, stage, resolveInclude);
    }

    /// <summary>Compiles what <see cref="CompileWgsl"/> does, to SPIR-V: its reflection tells what the WGSL binds.
    /// </summary>
    public ShaderCompilationResult CompileWgslAsSpirv(string source, string entryPoint, SlangcStage stage,
        Func<string, string> resolveInclude)
    {
        wgslAsSpirvCompiler ??= CreateSpirvCompiler(WgslDefines);
        return Compile(wgslAsSpirvCompiler, source, entryPoint, stage, resolveInclude);
    }

    public void Dispose()
    {
        spirvCompiler?.Dispose();
        spirvCompiler = null;
        wgslCompiler?.Dispose();
        wgslCompiler = null;
        wgslAsSpirvCompiler?.Dispose();
        wgslAsSpirvCompiler = null;
    }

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
