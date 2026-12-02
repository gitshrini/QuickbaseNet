using System.ComponentModel;

namespace QuickbaseNet;

/// <summary>Implemented by the source generator on partial types with <see cref="FidAttribute"/> properties.</summary>
/// <typeparam name="T">The mapped type.</typeparam>
/// <remarks>Do not implement it by hand. Derive from <see cref="RecordMapper{T}"/> instead and pass the mapper explicitly.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IRecordMapped<T>
    where T : IRecordMapped<T>
{
    /// <summary>The generated mapper for <typeparamref name="T"/>.</summary>
    RecordMapper<T> Mapper { get; }
}
