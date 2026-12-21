using System;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Core.Vertices;

/// <summary>Marks a field of a vertex structure as one input of the vertex shader. The fields are the inputs in the
/// order they are declared, each at its place in the structure.</summary>
[AttributeUsage(AttributeTargets.Field)]
public class VertexInputElementAttribute : Attribute
{
   /// <summary>The input the field is, by the semantic the shader names it with.</summary>
   public String SemanticName { get; }

   public PixelFormat Format { get; }

   /// <summary>An input read in <paramref name="format"/>, or in its field type's format when that is undefined.</summary>
   public VertexInputElementAttribute(String semanticName, PixelFormat format = PixelFormat.UNDEFINED)
   {
      SemanticName = semanticName ?? throw new ArgumentNullException(nameof(semanticName));
      Format = format;
   }
}
