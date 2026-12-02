using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;

namespace QuickbaseNet;

[RequiresUnreferencedCode(RecordMapper.ReflectionWarning)]
[RequiresDynamicCode(RecordMapper.ReflectionWarning)]
internal sealed class ReflectionRecordMapper<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor | DynamicallyAccessedMemberTypes.PublicProperties)] T> : RecordMapper<T>
    where T : new()
{
    public static readonly ReflectionRecordMapper<T> Instance = new();

    private readonly (PropertyInfo Property, FidAttribute Fid)[] _properties;
    private readonly int[] _fids;

    private ReflectionRecordMapper()
    {
        _properties = [.. typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => (Property: p, Fid: p.GetCustomAttribute<FidAttribute>()))
            .Where(p => p.Fid is not null)
            .Select(p => (p.Property, Fid: p.Fid!))
            .OrderBy(p => p.Fid.Id)];

        var duplicate = _properties.GroupBy(p => p.Fid.Id).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"{typeof(T).Name} maps fid {duplicate.Key} more than once.");
        }

        _fids = [.. _properties.Select(p => p.Fid.Id)];
    }

    public override IReadOnlyList<int> Fids => _fids;

    public override T Read(Record record)
    {
        ArgumentNullException.ThrowIfNull(record);
        object item = new T();
        foreach (var (property, fid) in _properties)
        {
            // Assign even when the field is missing, so initializer defaults are replaced the same way generated mappers do it.
            if (property.CanWrite)
            {
                property.SetValue(item, Convert(record.TryGetValue(fid.Id, out var value) ? value : default, property.PropertyType, fid.Id));
            }
        }

        return (T)item;
    }

    public override void Write(T value, RecordData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        foreach (var (property, fid) in _properties)
        {
            if (!fid.ReadOnly && property.CanRead)
            {
                data[fid.Id] = FieldValue.From(property.GetValue(value));
            }
        }
    }

    private static object? Convert(JsonElement value, Type type, int fid)
    {
        var target = Nullable.GetUnderlyingType(type) ?? type;
        object? result = target switch
        {
            _ when target == typeof(string) => FieldConvert.ToString(value),
            _ when target == typeof(JsonElement) => value,
            _ when target == typeof(long) => FieldConvert.ToInt64(value, fid),
            _ when target == typeof(int) => checked((int?)FieldConvert.ToInt64(value, fid)),
            _ when target == typeof(decimal) => FieldConvert.ToDecimal(value, fid),
            _ when target == typeof(double) => FieldConvert.ToDouble(value, fid),
            _ when target == typeof(bool) => FieldConvert.ToBoolean(value, fid),
            _ when target == typeof(DateTimeOffset) => FieldConvert.ToDateTime(value, fid),
            _ when target == typeof(DateTime) => FieldConvert.ToDateTime(value, fid)?.UtcDateTime,
#if NET
            _ when target == typeof(DateOnly) => FieldConvert.ToDate(value, fid) is { } date ? DateOnly.FromDateTime(date) : null,
#endif
            _ when target == typeof(string[]) => FieldConvert.ToStringArray(value),
            _ => FieldConvert.IsEmpty(value) ? null : value.Deserialize(type),
        };

        // Missing values leave non-nullable value types at their default, matching generated mappers.
        return result is null && type.IsValueType && Nullable.GetUnderlyingType(type) is null ? Activator.CreateInstance(type) : result;
    }
}
