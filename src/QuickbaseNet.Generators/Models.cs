namespace QuickbaseNet.Generators;

internal enum ValueKind
{
    Unsupported,
    String,
    Int32,
    Int64,
    Decimal,
    Double,
    Boolean,
    DateTime,
    DateTimeOffset,
    DateOnly,
    StringArray,
    JsonElement,
}

internal sealed record MappedType(
    string FullName,
    string? Namespace,
    EquatableArray<TypeDeclaration> Declarations,
    EquatableArray<MappedProperty> Properties,
    bool CanGenerate);

internal sealed record TypeDeclaration(string Keyword, string Name);

internal sealed record MappedProperty(string Name, int Fid, bool ReadOnly, ValueKind Kind, bool IsNullableValue, bool CanSet);
