using Microsoft.CodeAnalysis;

namespace QuickbaseNet.Generators;

internal static class Diagnostics
{
    private const string Category = "QuickbaseNet";

    public static readonly DiagnosticDescriptor NotPartial = new(
        "QBN001",
        "Mapped type is not partial",
        "'{0}' has [Fid] properties but is not partial, so no mapper is generated. Mark it and any containing types partial. RecordMapper.Reflection<{0}>() works in the meantime.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnsupportedType = new(
        "QBN002",
        "Property type has no generated conversion",
        "'{0}' is a {1}, which the generated mapper cannot convert. Supported types are string, int, long, decimal, double, bool, DateTime, DateTimeOffset, DateOnly, string[] and JsonElement. RecordMapper.Reflection<T>() handles the rest.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor DuplicateFid = new(
        "QBN003",
        "Same fid mapped twice",
        "Fid {0} is mapped by both '{1}' and '{2}'",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NotCreatable = new(
        "QBN004",
        "Mapped type cannot be created",
        "'{0}' needs a public parameterless constructor and no required members outside its [Fid] properties to get a generated mapper",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);
}
