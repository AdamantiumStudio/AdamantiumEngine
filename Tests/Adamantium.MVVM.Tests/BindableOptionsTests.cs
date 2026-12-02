using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Adamantium.MVVM.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace Adamantium.MVVM.Tests;

/// <summary><c>[Bindable(Coerce = ...)]</c> and <c>[Bindable(ComparesByReference = true)]</c>: what they do on
/// <see cref="CoercedViewModel"/>, and what the generator says of a name or a type they can not use.</summary>
[TestFixture]
public class BindableOptionsTests
{
    private const string AttributeStubs = @"
namespace Adamantium.MVVM
{
    [System.AttributeUsage(System.AttributeTargets.Field | System.AttributeTargets.Property)]
    public sealed class BindableAttribute : System.Attribute
    {
        public string Coerce { get; set; }
        public bool ComparesByReference { get; set; }
    }

    [System.AttributeUsage(System.AttributeTargets.Class)]
    public sealed class ViewModelAttribute : System.Attribute {}
}";

    [Test]
    public void Coerce_KeepsTheValueWithinBounds()
    {
        var model = new CoercedViewModel();
        var raised = Count(model, nameof(CoercedViewModel.Level));

        model.Level = 5;

        Assert.That(model.Level, Is.EqualTo(1));
        Assert.That(raised(), Is.EqualTo(1));
    }

    [Test]
    public void Coerce_ToTheValueAlreadyKept_IsRaisedSoABindingTakesItBack()
    {
        var model = new CoercedViewModel { Level = 1 };
        var raised = Count(model, nameof(CoercedViewModel.Level));

        model.Level = 5;
        Assert.That(model.Level, Is.EqualTo(1));
        Assert.That(raised(), Is.EqualTo(1), "5 was set, 1 is kept");

        model.Level = 1;
        Assert.That(raised(), Is.EqualTo(1), "1 was set and kept: nothing changed");
    }

    [Test]
    public void Coerce_ToTheCurrentValue_RefusesTheOneSet()
    {
        var model = new CoercedViewModel { Name = "kept" };
        var raised = Count(model, nameof(CoercedViewModel.Name));

        model.Name = null;

        Assert.That(model.Name, Is.EqualTo("kept"));
        Assert.That(raised(), Is.EqualTo(1));
    }

    [Test]
    public void Coerce_GivesTheChangingHookTheValueKept()
    {
        var model = new CoercedViewModel();

        model.Level = -3;

        Assert.That(model.LevelChangingTo, Is.EqualTo(0));
    }

    [Test]
    public void ComparesByReference_RaisesAnEqualNewInstance_NotTheSameOne()
    {
        var model = new CoercedViewModel { Sample = new Sample(1) };
        var raised = Count(model, nameof(CoercedViewModel.Sample));

        model.Sample = new Sample(1);
        Assert.That(raised(), Is.EqualTo(1));

        model.Sample = model.Sample;
        Assert.That(raised(), Is.EqualTo(1));
    }

    [Test]
    public void Coerce_NamingNoMethod_ReportsAmvvm005()
    {
        var diagnostics = Run(@"[Adamantium.MVVM.Bindable(Coerce = ""Missing"")] public partial int Level { get; set; }");

        Assert.That(diagnostics.Select(d => d.Id), Does.Contain("AMVVM005"));
    }

    [Test]
    public void Coerce_NamingAMethodOfAnotherType_ReportsAmvvm005()
    {
        var diagnostics = Run(@"[Adamantium.MVVM.Bindable(Coerce = nameof(Round))] public partial int Level { get; set; }
        private double Round(double value) => value;");

        Assert.That(diagnostics.Select(d => d.Id), Does.Contain("AMVVM005"));
    }

    [Test]
    public void Coerce_NamingAMethodOfThePropertysType_ReportsNothing()
    {
        var diagnostics = Run(@"[Adamantium.MVVM.Bindable(Coerce = nameof(Keep))] public partial int Level { get; set; }
        private static int Keep(int value) => value;");

        Assert.That(diagnostics.Where(d => d.Id.StartsWith("AMVVM")), Is.Empty);
    }

    [Test]
    public void Coerce_AmongOverloads_FindsTheOneOfThePropertysType()
    {
        var diagnostics = Run(@"[Adamantium.MVVM.Bindable(Coerce = nameof(Keep))] public partial int Level { get; set; }
        private double Keep(double value) => value;
        private int Keep(int value) => value;");

        Assert.That(diagnostics.Where(d => d.Id.StartsWith("AMVVM") || d.Severity == DiagnosticSeverity.Error), Is.Empty);
    }

    [Test]
    public void Coerce_TakingItsArgumentByRef_ReportsAmvvm005()
    {
        var diagnostics = Run(@"[Adamantium.MVVM.Bindable(Coerce = nameof(Keep))] public partial int Level { get; set; }
        private int Keep(ref int value) => value;");

        Assert.That(diagnostics.Select(d => d.Id), Does.Contain("AMVVM005"));
    }

    [Test]
    public void Coerce_OfAFieldNamedAsTheSettersLocal_StillStoresIt()
    {
        var diagnostics = Run(@"[Adamantium.MVVM.Bindable(Coerce = nameof(Keep))] private int coerced;
        private static int Keep(int value) => value;");

        // CS1717: the field assigned to itself, as an unqualified store would be.
        Assert.That(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error || d.Id == "CS1717"), Is.Empty);
    }

    [Test]
    public void Coerce_AndComparesByReference_BothWrong_AreBothReported()
    {
        var diagnostics = Run(
            @"[Adamantium.MVVM.Bindable(Coerce = ""Missing"", ComparesByReference = true)] public partial int Level { get; set; }");

        Assert.That(diagnostics.Select(d => d.Id), Does.Contain("AMVVM005").And.Contain("AMVVM006"));
    }

    [Test]
    public void ComparesByReference_OfATypeParameter_ReportsNothing()
    {
        var diagnostics = Run(@"[Adamantium.MVVM.Bindable(ComparesByReference = true)] public partial T Item { get; set; }",
            "Vm<T>");

        Assert.That(diagnostics.Where(d => d.Id.StartsWith("AMVVM") || d.Severity == DiagnosticSeverity.Error), Is.Empty);
    }

    [Test]
    public void ComparesByReference_OfAValueType_ReportsAmvvm006()
    {
        var diagnostics = Run(@"[Adamantium.MVVM.Bindable(ComparesByReference = true)] public partial int Level { get; set; }");

        Assert.That(diagnostics.Select(d => d.Id), Does.Contain("AMVVM006"));
    }

    private static Func<int> Count(CoercedViewModel model, string property)
    {
        var count = 0;
        model.PropertyChanged += (_, e) => count += e.PropertyName == property ? 1 : 0;
        return () => count;
    }

    private static IList<Diagnostic> Run(string members, string typeName = "Vm")
    {
        var source = @"
namespace Demo
{
    [Adamantium.MVVM.ViewModel]
    public partial class " + typeName + @"
    {
        " + members + @"
    }
}";
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            .Split(Path.PathSeparator)
            .Where(p => p.Length > 0)
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToArray();
        var compilation = CSharpCompilation.Create("BindableOptionsProbe",
            new[] { CSharpSyntaxTree.ParseText(AttributeStubs), CSharpSyntaxTree.ParseText(source) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        // The generator's own diagnostics and those of compiling what it wrote.
        CSharpGeneratorDriver.Create(new MvvmGenerator().AsSourceGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out var diagnostics);
        return diagnostics.Concat(generated.GetDiagnostics()).ToList();
    }
}
