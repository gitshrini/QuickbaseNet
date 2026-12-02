using System.Diagnostics.CodeAnalysis;

namespace QuickbaseNet;

/// <summary>Converts between <see cref="Record"/> and <typeparamref name="T"/>.</summary>
/// <typeparam name="T">The mapped type.</typeparam>
public abstract class RecordMapper<T>
{
    /// <summary>Fids the type reads, used as the default <c>select</c> list.</summary>
    public abstract IReadOnlyList<int> Fids { get; }

    /// <summary>Creates an instance from a record.</summary>
    public abstract T Read(Record record);

    /// <summary>Copies writable values from an instance into <paramref name="data"/>.</summary>
    public abstract void Write(T value, RecordData data);
}

/// <summary>Factory for mappers that the source generator cannot produce.</summary>
public static class RecordMapper
{
    internal const string ReflectionWarning =
        "Reflection mapping reads properties at runtime and can lose them to trimming. Make the type partial so the source generator maps it instead.";

    /// <summary>Returns a mapper that reads <see cref="FidAttribute"/> properties through reflection.</summary>
    /// <remarks>
    /// For types the generator skips: non-partial types, types from another assembly, or properties whose type
    /// needs System.Text.Json to convert. Generated mappers are faster and safe under trimming and Native AOT.
    /// </remarks>
    [RequiresUnreferencedCode(ReflectionWarning)]
    [RequiresDynamicCode(ReflectionWarning)]
    public static RecordMapper<T> Reflection<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor | DynamicallyAccessedMemberTypes.PublicProperties)] T>()
        where T : new()
        => ReflectionRecordMapper<T>.Instance;

    internal static RecordMapper<T> For<T>()
        where T : IRecordMapped<T>, new()
        => Cache<T>.Mapper;

    // A throwaway instance is the only way to reach the generated mapper without static abstract
    // interface members, which netstandard2.0 cannot use. It runs once per type.
    private static class Cache<T>
        where T : IRecordMapped<T>, new()
    {
        public static readonly RecordMapper<T> Mapper = new T().Mapper;
    }
}
