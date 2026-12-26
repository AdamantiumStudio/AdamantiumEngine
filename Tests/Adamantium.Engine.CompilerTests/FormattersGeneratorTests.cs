using System;
using System.IO;
using System.Linq;
using Adamantium.MessagePack.Generators;
using MessagePack;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace Adamantium.Engine.CompilerTests;

/// <summary>What the generator can not write as MessagePack does has to stop the build: written in silence, a file
/// would lose it.</summary>
[TestFixture]
public class FormattersGeneratorTests
{
    private const string Attribute = """
        namespace Adamantium.Graphics.Core.Assets;

        [System.AttributeUsage(System.AttributeTargets.Class)]
        internal sealed class GeneratedFormattersAttribute(params System.Type[] types) : System.Attribute
        {
            public System.Type[] WrittenByHand { get; set; } = [];
        }
        """;

    [TestCase("public int X { get; set; } public float Y;", TestName = "Properties and fields")]
    [TestCase("public int Sum => 1; private int _x; public static int Z;", TestName = "What is not stored is left out")]
    [TestCase("[MessagePack.IgnoreMember] public int X { get; init; }", TestName = "An ignored member is left out")]
    [TestCase("public System.Collections.Generic.List<int[]> X; public Held Y;", TestName = "What it holds")]
    public void MembersMessagePackWrites_AreWritten(string members) =>
        Assert.That(ProblemsOf($"public class Held {{ }} public class Data {{ {members} }}"), Is.Empty);

    [TestCase("public int X { get; init; }")]
    [TestCase("public required int X { get; set; }")]
    [TestCase("public int X { get; } public Data() { } public Data(int x) => X = x;")]
    public void AMemberSetOtherwiseThanByItsSetter_IsAnError(string members) =>
        Assert.That(ProblemsOf($"public class Data {{ {members} }}"), Is.EqualTo(new[] { "AMSGP003" }));

    [Test]
    public void AMemberThatOverridesOrHidesAnother_IsAnError() =>
        Assert.That(ProblemsOf("""
            public class Base { public virtual int X { get; set; } public int Y; }
            public class Data : Base { public override int X { get; set; } public new int Y; }
            """), Is.EqualTo(new[] { "AMSGP003", "AMSGP003" }));

    [TestCase("public class Data : System.Collections.ObjectModel.Collection<int> { public int Flag { get; set; } }")]
    [TestCase("public class Middle : System.Collections.Generic.List<int> { } public class Data : Middle { }")]
    [TestCase("[MessagePack.MessagePackObject] public class Data { [MessagePack.Key(0)] public int X; }")]
    [TestCase("public abstract class Data { }")]
    [TestCase("public class Data(int x) { }")]
    public void ATypeWithAFormOfItsOwn_IsAnError(string type) =>
        Assert.That(ProblemsOf(type), Is.EqualTo(new[] { "AMSGP001" }));

    [Test]
    public void WhatIsNoFormatter_IsAnError() =>
        Assert.That(ProblemsOf("public class Data { }", ", WrittenByHand = [typeof(string)]"),
            Is.EqualTo(new[] { "AMSGP004" }));

    [Test]
    public void NamesThatDifferByAnUnderscore_AreTwoFormatters() =>
        Assert.That(ProblemsOf("""
            public class A { public class B { public int X; } }
            public class A_B { public int X; }
            public class Data { public A.B First; public A_B Second; }
            """), Is.Empty);

    // The problems the generator names, and those of the code it wrote.
    private static string[] ProblemsOf(string types, string more = "")
    {
        var source = $$"""
            namespace Demo;

            [Adamantium.Graphics.Core.Assets.GeneratedFormatters(typeof(Data){{more}})]
            public partial class Formatters { }

            {{types}}
            """;
        var compilation = CSharpCompilation.Create("FormattersProbe",
            [CSharpSyntaxTree.ParseText(Attribute), CSharpSyntaxTree.ParseText(source)], References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        CSharpGeneratorDriver.Create(new FormattersGenerator().AsSourceGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var problems);

        var named = problems.Select(problem => problem.Id).ToArray();
        return named.Length > 0
            ? named
            : updated.GetDiagnostics().Where(problem => problem.Severity == DiagnosticSeverity.Error)
                .Select(problem => problem.ToString()).ToArray();
    }

    private static MetadataReference[] References() =>
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path).StartsWith("System.") || path.EndsWith("netstandard.dll"))
            .Append(typeof(MessagePackSerializer).Assembly.Location)
            .Append(typeof(MessagePackObjectAttribute).Assembly.Location)
            .Distinct()
            .Select(path => MetadataReference.CreateFromFile(path))
    ];
}
