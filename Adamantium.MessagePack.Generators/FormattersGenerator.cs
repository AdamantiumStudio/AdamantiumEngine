using System.Linq;
using System.Text;
using System.Threading;
using Adamantium.MVVM.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Adamantium.MessagePack.Generators;

/// <summary>Fills a class marked <c>[GeneratedFormatters(...)]</c> with MessagePack's formatters of the types it names
/// and of all they hold: written while building, for a platform that makes no code at run time. The types themselves
/// need no marks; they are written as maps by the names of their public members.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class FormattersGenerator : IIncrementalGenerator
{
    // The generator can not reference Adamantium.Graphics.Core for nameof.
    private const string AttributeName = "Adamantium.Graphics.Core.Assets.GeneratedFormattersAttribute";
    private const string WrittenByHandKey = "WrittenByHand";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var resolvers = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeName,
            static (node, _) => node is ClassDeclarationSyntax,
            static (found, cancellation) => Generate(found, cancellation));

        context.RegisterSourceOutput(resolvers, static (output, resolver) =>
        {
            foreach (var problem in resolver.Problems)
            {
                output.ReportDiagnostic(problem.ToDiagnostic());
            }

            output.AddSource(resolver.FileName, SourceText.From(resolver.Source, Encoding.UTF8));
        });
    }

    private static GeneratedResolver Generate(GeneratorAttributeSyntaxContext found, CancellationToken cancellation)
    {
        var attribute = found.Attributes[0];
        var types = attribute.ConstructorArguments[0].Values.Select(value => (ITypeSymbol)value.Value);
        var writtenByHand = attribute.NamedArguments
            .Where(argument => argument.Key == WrittenByHandKey)
            .SelectMany(argument => argument.Value.Values)
            .Select(value => (INamedTypeSymbol)value.Value);

        var location = attribute.ApplicationSyntaxReference.GetSyntax(cancellation).GetLocation();
        var writer = new FormattersWriter((INamedTypeSymbol)found.TargetSymbol, LocationInfo.CreateFrom(location));
        return writer.Write(types, writtenByHand, cancellation);
    }
}
