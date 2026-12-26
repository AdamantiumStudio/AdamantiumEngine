using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.Metal;
using Adamantium.Vulkan.Spirv;
using Adamantium.Vulkan.Spirv.Cross;
using Adamantium.Vulkan.Spirv.Reflection;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>A shader in Metal's language, translated from the SPIR-V that Vulkan takes as it is.</summary>
internal sealed class MetalShader
{
    // Metal 3.2, as the translator counts: the last it knows.
    private const uint LanguageVersion = 30200;
    private const uint ArgumentBuffersTier2 = 1;

    // SPIR-V: the words before the first instruction, and the instructions that only name things.
    private const int HeaderWords = 5;
    private const uint NameInstruction = 5;
    private const uint MemberNameInstruction = 6;

    public MetalShader(byte[] spirv, string entryPoint, MetalPassLayout layout)
    {
        SpirvResultHelper.CheckResult(SpirvContext.Create(out var context), nameof(SpirvContext.Create));
        try
        {
            var unnamed = RemoveNames(spirv);
            SpirvResultHelper.CheckResult(
                context.ParseSpirv(unnamed, (ulong)unnamed.Length / sizeof(uint), out var parsed),
                nameof(context.ParseSpirv));
            SpirvResultHelper.CheckResult(
                context.CreateCompiler(Backend.Msl, parsed, CaptureMode.TakeOwnership, out var compiler),
                nameof(context.CreateCompiler));
            SetOptions(compiler);
            layout.Describe(compiler);
            if (GetResources(compiler, ResourceType.PushConstant).Length > 0)
            {
                throw new NotSupportedException($"{entryPoint} has uniform parameters: declare them in the effect.");
            }

            SpirvResultHelper.CheckResult(compiler.Compile(out var code), nameof(compiler.Compile));
            Code = Marshal.PtrToStringUTF8((nint)code);
            if (compiler.MslNeedsBufferSizeBuffer())
            {
                throw new NotSupportedException($"{entryPoint} asks how long a buffer is, which Metal does not know.");
            }

            var stage = compiler.GetExecutionModel();
            EntryPoint = compiler.GetCleansedEntryPointName(entryPoint, stage);
            if (stage == ExecutionModel.Fragment)
            {
                OutputCount = CountOutputs(compiler);
            }
            else if (stage != ExecutionModel.Vertex)
            {
                GroupSize = new Size
                {
                    Width = compiler.GetExecutionModeArgumentByIndex(ExecutionMode.LocalSize, 0),
                    Height = compiler.GetExecutionModeArgumentByIndex(ExecutionMode.LocalSize, 1),
                    Depth = compiler.GetExecutionModeArgumentByIndex(ExecutionMode.LocalSize, 2)
                };
                MakesTriangles = compiler.HasActiveBuiltin(BuiltIn.PrimitiveTriangleIndicesEXT, StorageClass.Output);
            }
        }
        catch (SpirvResultException failure)
        {
            throw new NotSupportedException($"{entryPoint}: {context.GetLastErrorString()}", failure);
        }
        finally
        {
            context.Destroy();
        }
    }

    public string Code { get; }

    /// <summary>The name of its function, which Metal may not have let be the effect's.</summary>
    public string EntryPoint { get; }

    /// <summary>How many threads a group of a compute, task or mesh shader is.</summary>
    public Size GroupSize { get; }

    /// <summary>Whether it is a mesh shader of triangles, not of lines or points.</summary>
    public bool MakesTriangles { get; }

    /// <summary>How many color targets a pixel shader writes, those it leaves out between them counted.</summary>
    public int OutputCount { get; }

    // A local keeps the name it has in the effect, and one called step hides Metal's function of that name.
    private static byte[] RemoveNames(byte[] spirv)
    {
        var words = MemoryMarshal.Cast<byte, uint>(spirv);
        var remaining = new List<uint>(words.Length);
        remaining.AddRange(words[..HeaderWords]);
        for (var at = HeaderWords; at < words.Length;)
        {
            var length = Math.Max((int)(words[at] >> 16), 1);
            if ((words[at] & ushort.MaxValue) is not (NameInstruction or MemberNameInstruction))
            {
                remaining.AddRange(words.Slice(at, length));
            }

            at += length;
        }

        return MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(remaining)).ToArray();
    }

    private static void SetOptions(SpirvCompiler compiler)
    {
        SpirvResultHelper.CheckResult(compiler.CreateCompilerOptions(out var options),
            nameof(compiler.CreateCompilerOptions));
        SetOption(options, CompilerOption.MslVersion, LanguageVersion);
        SetOption(options, CompilerOption.MslArgumentBuffers, true);
        SetOption(options, CompilerOption.MslArgumentBuffersTier, ArgumentBuffersTier2);
        // Written into one expression, two pointers read one through the other are indexed in the wrong place.
        SetOption(options, CompilerOption.ForceTemporary, true);
        SpirvResultHelper.CheckResult(compiler.InstallCompilerOptions(options), nameof(compiler.InstallCompilerOptions));
    }

    private static void SetOption(SpirvCompilerOptions options, CompilerOption option, uint value) =>
        SpirvResultHelper.CheckResult(options.SetUint(option, value), option.ToString());

    private static void SetOption(SpirvCompilerOptions options, CompilerOption option, bool value) =>
        SpirvResultHelper.CheckResult(options.SetBool(option, value), option.ToString());

    private static SpvcReflectedResource[] GetResources(SpirvCompiler compiler, ResourceType type)
    {
        SpirvResultHelper.CheckResult(compiler.CreateShaderResources(out var resources),
            nameof(compiler.CreateShaderResources));
        SpirvResultHelper.CheckResult(resources.GetResourceListForType(type, out var found, out _),
            nameof(resources.GetResourceListForType));
        return found;
    }

    private static int CountOutputs(SpirvCompiler compiler)
    {
        var count = 0u;
        foreach (var output in GetResources(compiler, ResourceType.StageOutput))
        {
            // An array takes a target for each of its elements.
            var type = compiler.GetTypeHandle(output.Type_id);
            var length = type.GetNumArrayDimensions() > 0 ? (uint)type.GetArrayDimension(0) : 1;
            count = Math.Max(count, compiler.GetDecoration(output.Id, Decoration.Location) + length);
        }

        return (int)count;
    }
}
