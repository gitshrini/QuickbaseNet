using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using QuickbaseNet.Generators;

namespace QuickbaseNet.Tests.Mapping;

public sealed class GeneratorTests
{
    private static readonly MetadataReference[] s_references =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p)),
        MetadataReference.CreateFromFile(typeof(Record).Assembly.Location),
    ];

    private const string OrderSource = """
        using System;
        using QuickbaseNet;

        namespace Demo
        {
            public partial class Order
            {
                [Fid(3)] public long Rid { get; set; }
                [Fid(6)] public string Customer { get; set; }
                [Fid(7)] public decimal? Amount { get; set; }
                [Fid(8)] public DateOnly Due { get; set; }
                [Fid(9, ReadOnly = true)] public bool Paid { get; set; }
            }
        }
        """;

    [Fact]
    public void Generates_a_mapper_for_partial_types()
    {
        var (output, generated) = Run(OrderSource);

        Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error));
        var code = Assert.Single(generated);
        Assert.Contains("partial class Order : global::QuickbaseNet.IRecordMapped<global::Demo.Order>", code, StringComparison.Ordinal);
        Assert.Contains("new int[] { 3, 6, 7, 8, 9 }", code, StringComparison.Ordinal);
        Assert.Contains("Rid = record.GetInt64(3).GetValueOrDefault(),", code, StringComparison.Ordinal);
        Assert.Contains("Amount = record.GetDecimal(7),", code, StringComparison.Ordinal);
        Assert.Contains("Due = ToDateOnly(record.GetDate(8)).GetValueOrDefault(),", code, StringComparison.Ordinal);
        Assert.Contains("data[7] = value.Amount.HasValue ? (global::QuickbaseNet.FieldValue)value.Amount.Value : global::QuickbaseNet.FieldValue.Null;", code, StringComparison.Ordinal);
        Assert.DoesNotContain("data[9]", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Output_compiles_as_csharp_7_3()
    {
        const string Source = """
            namespace Legacy
            {
                public partial class Invoice
                {
                    [QuickbaseNet.Fid(3)] public long Rid { get; set; }
                    [QuickbaseNet.Fid(6)] public string Number { get; set; }
                    [QuickbaseNet.Fid(7)] public System.DateTime? Issued { get; set; }
                }
            }
            """;

        var (output, _) = Run(Source, LanguageVersion.CSharp7_3);

        Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Handles_nested_records_and_global_namespace()
    {
        const string Source = """
            public static partial class Sync
            {
                public partial record Row
                {
                    [QuickbaseNet.Fid(6)] public string Name { get; init; }
                }
            }
            """;

        var (output, generated) = Run(Source);

        Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains("partial record Row : global::QuickbaseNet.IRecordMapped<global::Sync.Row>", Assert.Single(generated), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public class T { [Fid(6)] public string A { get; set; } }", "QBN001")]
    [InlineData("public partial class T { [Fid(6)] public System.Uri A { get; set; } }", "QBN002")]
    [InlineData("public partial class T { [Fid(6)] public string A { get; set; } [Fid(6)] public string B { get; set; } }", "QBN003")]
    [InlineData("public partial class T { public required string Key { get; set; } [Fid(6)] public string A { get; set; } }", "QBN004")]
    [InlineData("public partial class T { public T(int x) { } [Fid(6)] public string A { get; set; } }", "QBN004")]
    [InlineData("public partial class T<TValue> { [Fid(6)] public string A { get; set; } }", "QBN004")]
    public async Task Analyzer_explains_skipped_types(string body, string id)
    {
        var compilation = Compile("using QuickbaseNet;\nnamespace Demo;\n" + body);

        var diagnostics = await compilation
            .WithAnalyzers([new FidMappingAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Contains(diagnostics, d => d.Id == id);
        var (_, generated) = Run("using QuickbaseNet;\nnamespace Demo;\n" + body);
        Assert.Empty(generated);
    }

    [Fact]
    public void Unrelated_edits_reuse_cached_models()
    {
        var compilation = Compile(OrderSource);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new FidMapperGenerator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var edited = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("namespace Demo { class Unrelated { } }", cancellationToken: TestContext.Current.CancellationToken));
        driver = driver.RunGenerators(edited, TestContext.Current.CancellationToken);

        var steps = driver.GetRunResult().Results[0].TrackedSteps[FidMapperGenerator.TrackingName];
        Assert.All(steps.SelectMany(s => s.Outputs), o => Assert.True(o.Reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged));
    }

    private static (Compilation Output, ImmutableArray<string> Generated) Run(string source, LanguageVersion version = LanguageVersion.Latest)
    {
        var compilation = Compile(source, version);
        CSharpGeneratorDriver.Create([new FidMapperGenerator().AsSourceGenerator()], parseOptions: new CSharpParseOptions(version))
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out _, TestContext.Current.CancellationToken);

        var generated = output.SyntaxTrees.Skip(compilation.SyntaxTrees.Length).Select(t => t.ToString()).ToImmutableArray();
        return (output, generated);
    }

    private static CSharpCompilation Compile(string source, LanguageVersion version = LanguageVersion.Latest) =>
        CSharpCompilation.Create(
            "GeneratorInput",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(version), cancellationToken: TestContext.Current.CancellationToken)],
            s_references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
}
