using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace QuickbaseNet.Generators;

/// <summary>Explains why a type with [Fid] properties did not get a generated mapper.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FidMappingAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Diagnostics.NotPartial, Diagnostics.UnsupportedType, Diagnostics.DuplicateFid, Diagnostics.NotCreatable);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var fid = start.Compilation.GetTypeByMetadataName(FidMapperGenerator.FidAttributeName);
            if (fid is null)
            {
                return;
            }

            start.RegisterSymbolAction(ctx => Analyze(ctx, fid), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol fid)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        var mapped = type.GetMembers().OfType<IPropertySymbol>()
            .Any(p => p.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, fid)));
        if (!mapped)
        {
            return;
        }

        var diagnostics = new List<Diagnostic>();
        TypeParser.Parse(type, context.CancellationToken, diagnostics);
        foreach (var diagnostic in diagnostics)
        {
            context.ReportDiagnostic(diagnostic);
        }
    }
}
