using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Adamantium.MVVM.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Adamantium.MessagePack.Generators;

/// <summary>Writes the source of one resolver: a formatter for each type it meets on the way from those it is given to
/// all they hold.</summary>
internal sealed class FormattersWriter(INamedTypeSymbol resolver, LocationInfo location)
{
    private const string Formatters = "global::MessagePack.Formatters";
    private const string WriterParameter = "ref global::MessagePack.MessagePackWriter writer";
    private const string ReaderParameter = "ref global::MessagePack.MessagePackReader reader";
    private const string OptionsParameter = "global::MessagePack.MessagePackSerializerOptions options";

    private static readonly DiagnosticDescriptor NotWritable = new(
        "AMSGP001",
        "A type has no formatter",
        "'{0}' can not be written: only classes and structures with a public constructor without parameters and no " +
        "marks of MessagePack, enums, arrays, List, Dictionary and what derives from these two directly are. Name a " +
        "formatter of it in WrittenByHand or mark the member [IgnoreMember].",
        "Adamantium.MessagePack",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MemberNotWritable = new(
        "AMSGP003",
        "A member can not be written and read back",
        "'{0}' would be lost or written otherwise than MessagePack does: it is required, set by a constructor or an " +
        "initializer only, or overrides or hides a member of a base. Change it or mark it [IgnoreMember].",
        "Adamantium.MessagePack",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NotFormatter = new(
        "AMSGP004",
        "WrittenByHand names formatters",
        "'{0}' is no IMessagePackFormatter<T>",
        "Adamantium.MessagePack",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor ResolverNotPartial = new(
        "AMSGP002",
        "A class of generated formatters must be partial and stand on its own",
        "'{0}' must be a partial class in a namespace, not nested in another class",
        "Adamantium.MessagePack",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    // What MessagePack's own BuiltinResolver writes, beside the simple types.
    private static readonly HashSet<string> BuiltIn =
    [
        "byte[]", "System.TimeSpan", "System.DateTimeOffset", "System.Guid", "System.Uri", "System.Version"
    ];

    private readonly HashSet<ITypeSymbol> _met = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeSymbol> _writtenByHand = new(SymbolEqualityComparer.Default);
    private readonly Queue<ITypeSymbol> _waiting = new();
    private readonly List<DiagnosticInfo> _problems = [];
    private readonly StringBuilder _entries = new();
    private readonly StringBuilder _classes = new();

    public GeneratedResolver Write(IEnumerable<ITypeSymbol> types, IEnumerable<INamedTypeSymbol> writtenByHand,
        CancellationToken cancellation)
    {
        if (resolver.ContainingType != null || resolver.ContainingNamespace.IsGlobalNamespace
            || !IsPartial(cancellation))
        {
            _problems.Add(new DiagnosticInfo(ResolverNotPartial, location, resolver.Name));
        }

        foreach (var formatter in writtenByHand)
        {
            var faces = formatter.AllInterfaces.Where(IsFormatter).ToList();
            if (faces.Count == 0)
            {
                _problems.Add(new DiagnosticInfo(NotFormatter, location, formatter.ToDisplayString()));
            }

            foreach (var type in faces.Select(face => face.TypeArguments[0]).Where(_met.Add))
            {
                _writtenByHand.Add(type);
                AddEntry(type, NameOf(formatter));
            }
        }

        foreach (var type in types)
        {
            Meet(type);
        }

        while (_waiting.Count > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            WriteFormatterOf(_waiting.Dequeue());
        }

        return new GeneratedResolver($"{resolver.ToDisplayString()}.g.cs", ResolverSource(),
            new EquatableArray<DiagnosticInfo>(_problems.ToArray()));
    }

    private bool IsPartial(CancellationToken cancellation) => resolver.DeclaringSyntaxReferences
        .Select(reference => reference.GetSyntax(cancellation))
        .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>()
        .All(declaration => declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

    private static bool IsFormatter(INamedTypeSymbol face) =>
        face.Name == "IMessagePackFormatter" && face.TypeArguments.Length == 1;

    private void Meet(ITypeSymbol type)
    {
        if (!IsBuiltIn(type) && _met.Add(type))
        {
            _waiting.Enqueue(type);
        }
    }

    private static bool IsBuiltIn(ITypeSymbol type) =>
        IsSimple(type) || type.SpecialType is SpecialType.System_DateTime or SpecialType.System_Decimal
            or SpecialType.System_Char || BuiltIn.Contains(type.ToDisplayString());

    // Written and read by a call of the writer and the reader themselves.
    private static bool IsSimple(ITypeSymbol type) => type.SpecialType is SpecialType.System_Boolean
        or SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16
        or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64
        or SpecialType.System_UInt64 or SpecialType.System_Single or SpecialType.System_Double
        or SpecialType.System_String;

    private void WriteFormatterOf(ITypeSymbol type)
    {
        switch (type)
        {
            case IArrayTypeSymbol { Rank: 1 } array:
                AddStandardEntry(type, "ArrayFormatter", array.ElementType);
                break;
            case INamedTypeSymbol { TypeKind: TypeKind.Enum }:
                WriteEnumFormatter(type);
                break;
            case INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable:
                AddStandardEntry(type, "NullableFormatter", nullable.TypeArguments[0]);
                break;
            case INamedTypeSymbol named when IsList(named):
                AddStandardEntry(type, "ListFormatter", named.TypeArguments[0]);
                break;
            case INamedTypeSymbol named when IsDictionary(named):
                AddStandardEntry(type, "DictionaryFormatter", named.TypeArguments[0], named.TypeArguments[1]);
                break;
            case INamedTypeSymbol { BaseType: { } ofList } when IsList(ofList) && CanBeMade(type):
                Meet(ofList.TypeArguments[0]);
                AddEntry(type, StandardFormatter("GenericCollectionFormatter", ofList.TypeArguments[0], type));
                break;
            case INamedTypeSymbol { BaseType: { } ofDictionary } when IsDictionary(ofDictionary) && CanBeMade(type):
                Meet(ofDictionary.TypeArguments[0]);
                Meet(ofDictionary.TypeArguments[1]);
                AddEntry(type, StandardFormatter("GenericDictionaryFormatter", ofDictionary.TypeArguments[0],
                    ofDictionary.TypeArguments[1], type));
                break;
            case INamedTypeSymbol { SpecialType: SpecialType.None } plain when IsWrittenByMembers(plain):
                WriteMembersFormatter(plain);
                break;
            default:
                _problems.Add(new DiagnosticInfo(NotWritable, location, type.ToDisplayString()));
                break;
        }
    }

    private static bool IsList(INamedTypeSymbol type) =>
        type.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.List<T>";

    private static bool IsDictionary(INamedTypeSymbol type) =>
        type.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.Dictionary<TKey, TValue>";

    private static bool IsWrittenByMembers(ITypeSymbol type) =>
        CanBeMade(type) && !IsOfSystem(type) && !IsCollection(type) && !HasMarks(type) && !IsToldOfWriting(type);

    // It works on itself as it is written and read, which a formatter written here does not have it do.
    private static bool IsToldOfWriting(ITypeSymbol type) =>
        type.AllInterfaces.Any(face => face.Name == "IMessagePackSerializationCallbackReceiver");

    // Written by its members, it would lose its items.
    private static bool IsCollection(ITypeSymbol type) =>
        type.AllInterfaces.Any(face => face.SpecialType == SpecialType.System_Collections_IEnumerable);

    // The marks give a form of its own, which this generator does not write.
    private static bool HasMarks(ISymbol marked) => marked.GetAttributes()
        .Any(attribute => attribute.AttributeClass?.Name
            is "MessagePackObjectAttribute" or "MessagePackFormatterAttribute" or "DataContractAttribute");

    private static bool IsOfSystem(ITypeSymbol type) => type.ContainingNamespace?.ToDisplayString() is { } name
                                                        && (name == "System" || name.StartsWith("System."));

    private static bool CanBeMade(ITypeSymbol type) => type.TypeKind == TypeKind.Struct
        || (type is INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: false } named
            && named.InstanceConstructors.Any(made => made.Parameters.Length == 0 && IsOpen(made)));

    private void AddStandardEntry(ITypeSymbol type, string formatter, params ITypeSymbol[] held)
    {
        foreach (var heldType in held)
        {
            Meet(heldType);
        }

        AddEntry(type, StandardFormatter(formatter, held));
    }

    private static string StandardFormatter(string formatter, params ITypeSymbol[] held) =>
        $"{Formatters}.{formatter}<{string.Join(", ", held.Select(NameOf))}>";

    private void AddEntry(ITypeSymbol type, string formatter) =>
        _entries.AppendLine($"        [typeof({NameOf(type)})] = new {formatter}(),");

    private static string NameOf(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static string FormatterNameOf(ITypeSymbol type)
    {
        var name = new StringBuilder();
        foreach (var letter in type.ToDisplayString())
        {
            // An underscore of the name's own is doubled: A_B is not A.B.
            name.Append(char.IsLetterOrDigit(letter) ? letter : '_').Append(letter == '_' ? "_" : "");
        }

        return name.Append("Formatter").ToString();
    }

    private void WriteEnumFormatter(ITypeSymbol type)
    {
        var name = NameOf(type);
        AddFormatterClass(type, $"{WriteOf(type, "value")};", $"return {ReadOf(type)};", name);
    }

    private void WriteMembersFormatter(INamedTypeSymbol type)
    {
        var name = NameOf(type);
        var members = MembersOf(type);
        var writes = new StringBuilder();
        var reads = new StringBuilder();
        if (!type.IsValueType)
        {
            writes.AppendLine("if (value == null) { writer.WriteNil(); return; }");
            reads.AppendLine("if (reader.TryReadNil()) return null;");
        }

        writes.AppendLine($"writer.WriteMapHeader({members.Count});");
        reads.AppendLine("options.Security.DepthStep(ref reader);");
        reads.AppendLine("var count = reader.ReadMapHeader();");
        reads.AppendLine($"var value = new {name}();");
        reads.AppendLine("for (var index = 0; index < count; index++)");
        reads.AppendLine("{");
        reads.AppendLine("    var name = global::MessagePack.Internal.CodeGenHelpers.ReadStringSpan(ref reader);");
        foreach (var member in members)
        {
            Meet(member.Type);
            var place = $"value.@{member.Name}";
            writes.AppendLine($"writer.WriteString(\"{member.Name}\"u8); {WriteOf(member.Type, place)};");
            reads.AppendLine($"    if (name.SequenceEqual(\"{member.Name}\"u8))");
            reads.AppendLine($"    {{ {place} = {ReadOf(member.Type)}; continue; }}");
        }

        // Written by an engine that had more members than this one.
        reads.AppendLine("    reader.Skip();");
        reads.AppendLine("}");
        reads.AppendLine("reader.Depth--;");
        reads.Append("return value;");
        AddFormatterClass(type, writes.ToString(), reads.ToString(), name);
    }

    // Of the base first, its properties and then its fields, each both read and written: MessagePack's own order for a
    // type without marks, so files written that way are read here.
    private List<WrittenMember> MembersOf(INamedTypeSymbol type)
    {
        var bases = new Stack<ITypeSymbol>();
        for (ITypeSymbol current = type; current is { SpecialType: SpecialType.None }; current = current.BaseType)
        {
            bases.Push(current);
        }

        var members = new List<WrittenMember>();
        var names = new HashSet<string>();
        foreach (var member in bases.SelectMany(MembersDeclaredBy))
        {
            if (IsLost(member, type) || (IsWritten(member) && !names.Add(member.Name)))
            {
                _problems.Add(new DiagnosticInfo(MemberNotWritable, location, member.ToDisplayString()));
            }
            else if (IsWritten(member))
            {
                var held = member is IPropertySymbol property ? property.Type : ((IFieldSymbol)member).Type;
                members.Add(new WrittenMember(member.Name, held));
            }
        }

        return members;
    }

    private static bool IsWritten(ISymbol member) => member switch
    {
        IPropertySymbol property => IsOpen(property.GetMethod) && IsOpen(property.SetMethod),
        IFieldSymbol field => !field.IsReadOnly,
        _ => false
    };

    private static IEnumerable<ISymbol> MembersDeclaredBy(ITypeSymbol type)
    {
        var open = type.GetMembers()
            .Where(member => !member.IsStatic && IsOpen(member) && !IsIgnored(member))
            .ToList();
        return open.OfType<IPropertySymbol>().Where(property => !property.IsIndexer)
            .Concat<ISymbol>(open.OfType<IFieldSymbol>().Where(field => !field.IsImplicitlyDeclared));
    }

    // What MessagePack fills through a constructor or an initializer, or by a formatter of the member's own, and one
    // written here can not.
    private static bool IsLost(ISymbol member, INamedTypeSymbol type) => HasMarks(member) || member switch
    {
        IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true } => true,
        IPropertySymbol { SetMethod: { IsInitOnly: true } set } => IsOpen(set),
        IPropertySymbol property =>
            IsOpen(property.GetMethod) && !IsOpen(property.SetMethod) && IsParameter(member, type),
        IFieldSymbol { IsReadOnly: true } => IsParameter(member, type),
        _ => false
    };

    private static bool IsParameter(ISymbol member, INamedTypeSymbol type) => type.InstanceConstructors
        .Where(IsOpen)
        .SelectMany(constructor => constructor.Parameters)
        .Any(parameter => string.Equals(parameter.Name, member.Name, StringComparison.OrdinalIgnoreCase));

    private static bool IsOpen(ISymbol member) => member?.DeclaredAccessibility == Accessibility.Public;

    private static bool IsIgnored(ISymbol member) => member.GetAttributes()
        .Any(attribute => attribute.AttributeClass?.Name is "IgnoreMemberAttribute" or "IgnoreDataMemberAttribute");

    private string WriteOf(ITypeSymbol type, string value)
    {
        var isByHand = _writtenByHand.Contains(type);
        if (!isByHand && type is INamedTypeSymbol { EnumUnderlyingType: { } number })
        {
            return $"writer.Write(({NameOf(number)}){value})";
        }

        return !isByHand && IsSimple(type)
            ? $"writer.Write({value})"
            : $"{FormatterOf(type)}.Serialize(ref writer, {value}, options)";
    }

    private string ReadOf(ITypeSymbol type)
    {
        var isByHand = _writtenByHand.Contains(type);
        if (!isByHand && type is INamedTypeSymbol { EnumUnderlyingType: { } number })
        {
            return $"({NameOf(type)}){ReadSimple(number)}";
        }

        return !isByHand && IsSimple(type)
            ? ReadSimple(type)
            : $"{FormatterOf(type)}.Deserialize(ref reader, options)";
    }

    // A reader's method is named by the type's short name: ReadSingle, ReadInt32, ReadString.
    private static string ReadSimple(ITypeSymbol type) =>
        $"reader.Read{type.SpecialType.ToString().Substring("System_".Length)}()";

    private static string FormatterOf(ITypeSymbol type) =>
        $"global::MessagePack.FormatterResolverExtensions.GetFormatterWithVerify<{NameOf(type)}>(options.Resolver)";

    private void AddFormatterClass(ITypeSymbol type, string writes, string reads, string name)
    {
        var formatter = FormatterNameOf(type);
        AddEntry(type, formatter);
        _classes.AppendLine(
            $$"""

                  [global::MessagePack.ExcludeFormatterFromSourceGeneratedResolver]
                  private sealed class {{formatter}} : {{Formatters}}.IMessagePackFormatter<{{name}}>
                  {
                      public void Serialize({{WriterParameter}}, {{name}} value, {{OptionsParameter}})
                      {
              {{Indented(writes)}}
                      }

                      public {{name}} Deserialize({{ReaderParameter}}, {{OptionsParameter}})
                      {
              {{Indented(reads)}}
                      }
                  }
              """);
    }

    private static string Indented(string lines) =>
        string.Join("\n", lines.TrimEnd().Split('\n').Select(line => "            " + line.TrimEnd()));

    private string ResolverSource() =>
        $$"""
          // <auto-generated/>
          using System;
          using System.Collections.Generic;

          namespace {{resolver.ContainingNamespace.ToDisplayString()}};

          partial class {{resolver.Name}} : global::MessagePack.IFormatterResolver
          {
              private static readonly Dictionary<Type, object> FormattersByType = new()
              {
          {{_entries.ToString().TrimEnd()}}
              };

              /// <inheritdoc/>
              public {{Formatters}}.IMessagePackFormatter<T> GetFormatter<T>() =>
                  FormattersByType.TryGetValue(typeof(T), out var formatter)
                      ? ({{Formatters}}.IMessagePackFormatter<T>)formatter
                      : null;
          {{_classes}}}

          """;
}
