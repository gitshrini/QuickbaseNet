using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace QuickbaseNet.Generators;

/// <summary>Writes a RecordMapper for every type that has properties marked with [Fid].</summary>
[Generator(LanguageNames.CSharp)]
public sealed class FidMapperGenerator : IIncrementalGenerator
{
    internal const string FidAttributeName = "QuickbaseNet.FidAttribute";
    internal const string TrackingName = "MappedTypes";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Every [Fid] property produces the model of its whole containing type. Models are
        // value-equal, so Distinct collapses them to one per type and unchanged types stay cached.
        var types = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                FidAttributeName,
                static (node, _) => node is PropertyDeclarationSyntax,
                static (ctx, ct) => TypeParser.Parse((INamedTypeSymbol)ctx.TargetSymbol.ContainingSymbol, ct))
            .Collect()
            .SelectMany(static (models, _) => models.Distinct())
            .WithTrackingName(TrackingName);

        // Problems are reported by FidMappingAnalyzer. Here a type that cannot be mapped is just skipped.
        context.RegisterSourceOutput(types.Where(static t => t.CanGenerate), static (spc, type) =>
            spc.AddSource(type.FullName.Replace('<', '[').Replace('>', ']') + ".Fid.g.cs", MapperEmitter.Emit(type)));
    }
}
