using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace QuickbaseNet.Generators;

internal static class TypeParser
{
    // The generator only needs to know whether a mapper can be written. The analyzer passes a list
    // to collect the reasons, with real locations so #pragma and .editorconfig can silence them.
    public static MappedType Parse(INamedTypeSymbol type, CancellationToken cancellationToken, List<Diagnostic>? diagnostics = null)
    {
        var canGenerate = true;
        void Report(DiagnosticDescriptor descriptor, Location? at, params object[] args)
        {
            canGenerate = false;
            diagnostics?.Add(Diagnostic.Create(descriptor, at, args));
        }

        var properties = ImmutableArray.CreateBuilder<MappedProperty>();
        var location = type.Locations.FirstOrDefault();
        var displayName = type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

        var declarations = new List<TypeDeclaration>();
        for (var current = type; current is not null; current = current.ContainingType)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsPartial(current, cancellationToken))
            {
                Report(Diagnostics.NotPartial, location, displayName);
                break;
            }

            declarations.Insert(0, new TypeDeclaration(Keyword(current), current.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }

        if (type.IsGenericType || type.IsAbstract || type.IsStatic || !HasPublicParameterlessConstructor(type))
        {
            Report(Diagnostics.NotCreatable, location, displayName);
        }

        var seen = new Dictionary<int, string>();
        foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
        {
            if (property.IsStatic || property.IsIndexer)
            {
                continue;
            }

            var fid = property.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == FidMapperGenerator.FidAttributeName);
            if (fid is null)
            {
                if (property.IsRequired)
                {
                    Report(Diagnostics.NotCreatable, location, displayName);
                }

                continue;
            }

            var id = fid.ConstructorArguments.Length == 1 && fid.ConstructorArguments[0].Value is int value ? value : 0;
            var readOnly = fid.NamedArguments.Any(a => a.Key == "ReadOnly" && a.Value.Value is true);
            var propertyLocation = property.Locations.FirstOrDefault();

            if (seen.TryGetValue(id, out var other))
            {
                Report(Diagnostics.DuplicateFid, propertyLocation, id.ToString(System.Globalization.CultureInfo.InvariantCulture), other, property.Name);
            }

            seen[id] = property.Name;

            var (kind, nullableValue) = Classify(property.Type);
            if (kind == ValueKind.Unsupported)
            {
                Report(Diagnostics.UnsupportedType, propertyLocation, property.Name, property.Type.ToDisplayString());
                continue;
            }

            properties.Add(new MappedProperty(property.Name, id, readOnly, kind, nullableValue, property.SetMethod is not null));
        }

        return new MappedType(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", ""),
            type.ContainingNamespace.IsGlobalNamespace ? null : type.ContainingNamespace.ToDisplayString(),
            new EquatableArray<TypeDeclaration>(declarations.ToImmutableArray()),
            new EquatableArray<MappedProperty>(properties.OrderBy(p => p.Fid).ToImmutableArray()),
            canGenerate);
    }

    private static (ValueKind Kind, bool NullableValue) Classify(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            var inner = Classify(nullable.TypeArguments[0]).Kind;
            return (inner is ValueKind.String or ValueKind.StringArray or ValueKind.JsonElement ? ValueKind.Unsupported : inner, true);
        }

        var kind = type.SpecialType switch
        {
            SpecialType.System_String => ValueKind.String,
            SpecialType.System_Int32 => ValueKind.Int32,
            SpecialType.System_Int64 => ValueKind.Int64,
            SpecialType.System_Decimal => ValueKind.Decimal,
            SpecialType.System_Double => ValueKind.Double,
            SpecialType.System_Boolean => ValueKind.Boolean,
            SpecialType.System_DateTime => ValueKind.DateTime,
            _ => type.ToDisplayString() switch
            {
                "System.DateTimeOffset" => ValueKind.DateTimeOffset,
                "System.DateOnly" => ValueKind.DateOnly,
                "System.Text.Json.JsonElement" => ValueKind.JsonElement,
                _ when type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_String } => ValueKind.StringArray,
                _ => ValueKind.Unsupported,
            },
        };

        return (kind, false);
    }

    private static bool IsPartial(INamedTypeSymbol type, CancellationToken cancellationToken) =>
        type.DeclaringSyntaxReferences.Any(r =>
            r.GetSyntax(cancellationToken) is TypeDeclarationSyntax declaration
            && declaration.Modifiers.Any(m => m.IsKind(SyntaxKind.PartialKeyword)));

    private static bool HasPublicParameterlessConstructor(INamedTypeSymbol type) =>
        type.IsValueType || type.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public);

    private static string Keyword(INamedTypeSymbol type) => (type.IsRecord, type.TypeKind) switch
    {
        (true, TypeKind.Struct) => "record struct",
        (true, _) => "record",
        (false, TypeKind.Struct) => "struct",
        (false, TypeKind.Interface) => "interface",
        _ => "class",
    };
}
