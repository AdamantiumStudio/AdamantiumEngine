using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Text;
using Adamantium.Vulkan.Spirv.Reflection;

namespace Adamantium.EffectsCompiler
{
   /// <summary>
   /// Compiles the engine's effect files (.fx) - read by <see cref="EffectSource"/> - with Slang.
   /// </summary>
   public static class EffectCompiler
   {
      /// <summary>The SPIR-V version every shader is compiled to. Its entry points keep their own names, not
      /// <c>main</c>, so shaders are created by them.</summary>
      public const string SpirvProfile = "spirv_1_6";

      /// <summary>
      /// Compiles an effect from file.
      /// </summary>
      /// <param name="filePath">The file path.</param>
      /// <param name="macros">The macrosArgs.</param>
      /// <param name="includeDirectoryList">The include directory list.</param>
      /// <param name="allowDynamicCompiling">Whether or not to allow dynamic compilation.</param>
      /// <param name="targets">What the shaders are compiled to.</param>
      /// <returns>The result of compilation.</returns>
      public static EffectCompilerResult CompileFromFile(string filePath, List<EffectData.ShaderMacro> macros = null, List<string> includeDirectoryList = null, bool allowDynamicCompiling = false, EffectTargets targets = EffectTargets.Spirv)
      {
         return Compile(File.ReadAllText(filePath, Encoding.UTF8), filePath, macros, includeDirectoryList, allowDynamicCompiling, targets);
      }

      /// <summary>
      /// Compiles an effect from the specified source code and file path.
      /// </summary>
      /// <param name="sourceCode">The source code.</param>
      /// <param name="filePath">The file path.</param>
      /// <param name="macrosArgs">The macrosArgs.</param>
      /// <param name="includeDirectoryList">The include directory list.</param>
      /// <param name="allowDynamicCompiling">Whether or not to allow dynamic compilation.</param>
      /// <param name="targets">What the shaders are compiled to.</param>
      /// <returns>The result of compilation.</returns>
      public static EffectCompilerResult Compile(string sourceCode, string filePath, List<EffectData.ShaderMacro> macrosArgs = null, List<string> includeDirectoryList = null, bool allowDynamicCompiling = false, EffectTargets targets = EffectTargets.Spirv)
      {
         using var compiler = new EffectCompilerInternal();
         return compiler.Compile(sourceCode, filePath, macrosArgs, includeDirectoryList, allowDynamicCompiling, targets);
      }

      public static EffectCompilerResult Compile(string sourceCode, string filePath, ImmutableArray<ShaderFileInfo> includes, List<EffectData.ShaderMacro> macrosArgs = null, List<string> includeDirectoryList = null, EffectTargets targets = EffectTargets.Spirv)
      {
         using var compiler = new EffectCompilerInternal();
         return compiler.Compile(sourceCode, filePath, includes, macrosArgs, includeDirectoryList, targets);
      }

      /// <summary>
      /// Disassembles a shader HLSL bytecode to asm code.
      /// </summary>
      /// <param name="shader">The shader.</param>
      /// <returns>A string containing asm code decoded from HLSL bytecode.</returns>
      public static SpirvReflectionResult DisassembleShader(EffectData.Shader shader)
      {
         using var compiler = new EffectCompilerInternal();
         return compiler.DisassembleShader(shader);
      }

   }
}
