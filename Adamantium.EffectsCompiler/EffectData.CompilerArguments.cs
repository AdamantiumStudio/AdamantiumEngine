using System.Collections.Generic;
using MessagePack;

namespace Adamantium.EffectsCompiler
{
   public sealed partial class EffectData
   {
      [MessagePackObject]
      public class CompilerArguments
      {
         /// <summary>
         /// The absolute path to the FX source file used to compile this effect.
         /// </summary>
         [Key(0)]
         public string FilePath;

         /// <summary>
         /// The macros used to compile this effect (may be null).
         /// </summary>
         [Key(2)]
         public List<ShaderMacro> Macros;

         /// <summary>
         /// The list of include directory used to compile this file (may be null)
         /// </summary>
         [Key(3)]
         public List<string> IncludeDirectoryList;

         /// <summary>
         /// Every header this compile pulled in, nested ones included (may be null).
         /// </summary>
         [Key(4)]
         public List<string> Includes;

         /// <summary>What the effect was compiled to, so compiling it again gives the same.</summary>
         [Key(5)]
         public EffectTargets Targets;

         /// <summary>
         /// Returns a string that represents the current object.
         /// </summary>
         /// <returns>
         /// A string that represents the current object.
         /// </returns>
         /// <filterpriority>2</filterpriority>
         public override string ToString()
         {
            return $"FilePath: {FilePath}";
         }
      }
   }
}
