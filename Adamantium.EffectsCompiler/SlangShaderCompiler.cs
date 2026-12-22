using System;
using System.Collections.Generic;
using Adamantium.Vulkan.Slang;

namespace Adamantium.EffectsCompiler;

/// <summary>Engine-side adapter over <see cref="Adamantium.Vulkan.Slang.SlangCompiler"/>: engine configuration and type
/// mapping. One instance per effect compile; a session a target is reused across its stages.</summary>
internal sealed class SlangShaderCompiler : IDisposable
{
    private const int SlangWgsl = 28;

    private SlangCompiler spirvCompiler;
    private SlangCompiler wgslCompiler;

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
            defines: new Dictionary<string, string> { ["ADAMANTIUM_WGSL"] = "1" });
        return Compile(wgslCompiler, source, entryPoint, stage, resolveInclude);
    }

    public void Dispose()
    {
        spirvCompiler?.Dispose();
        spirvCompiler = null;
        wgslCompiler?.Dispose();
        wgslCompiler = null;
    }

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
