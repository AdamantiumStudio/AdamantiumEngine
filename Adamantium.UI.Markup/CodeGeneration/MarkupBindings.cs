using Adamantium.UI.Markup.AST;
using Adamantium.UI.Markup.AST.MarkupExtension;

namespace Adamantium.UI.Markup.CodeGeneration;

/// <summary>What markup writes as a binding - one answer for the transformer, which judges where one may stand, and the
/// generator, which builds it.</summary>
internal static class MarkupBindings
{
    /// <summary>A binding written in braces - <c>{Binding}</c>, <c>{MultiBinding}</c>, and <c>{Ancestor}</c> and
    /// <c>{Self}</c>, which are bindings too - or as an element: <c>&lt;Binding/&gt;</c>, <c>&lt;MultiBinding&gt;</c>,
    /// <c>&lt;Ancestor/&gt;</c>, <c>&lt;Self/&gt;</c>. Told by name, as a <c>{ResourceReference}</c> is.</summary>
    internal static bool IsBinding(IAumlAstNode node) => node switch
    {
        AumlAstMarkupExtensionNode extension => extension.TypeReference?.Name is "Binding" or "MultiBinding" or "Ancestor" or "Self",
        AumlAstObjectNode element => element.TypeReference?.Name is "Binding" or "MultiBinding" or "Ancestor" or "Self",
        _ => false,
    };

    /// <summary>An <c>&lt;Ancestor/&gt;</c> or a <c>&lt;Self/&gt;</c> as the same thing written in braces, its attributes
    /// as named arguments - so the one builder of each serves both.</summary>
    internal static AumlAstMarkupExtensionNode InBraces(AumlAstObjectNode element)
    {
        var extension = new AumlAstMarkupExtensionNode(element, element.TypeReference);
        foreach (var property in element.GetProperties())
        {
            if (property.Property is AumlAstPropertyReference reference && property.Values.Count > 0)
            {
                extension.Arguments.Add(new MarkupArgument(property, reference.Name, property.Values[0]));
            }
        }

        return extension;
    }
}
