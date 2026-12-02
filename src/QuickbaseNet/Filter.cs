namespace QuickbaseNet;

/// <summary>Builds Quickbase query strings such as <c>{7.EX.'Open'}AND{9.GT.'1000'}</c>.</summary>
/// <example><code>Filter.Fid(7).Is("Open").And(Filter.Fid(9).Over(1000))</code></example>
public sealed class Filter
{
    private readonly string _text;
    private readonly string? _joiner;

    private Filter(string text, string? joiner)
    {
        _text = text;
        _joiner = joiner;
    }

    /// <summary>Starts a condition on a field.</summary>
    public static FilterField Fid(int fid) => new(fid);

    /// <summary>Wraps a query string written by hand.</summary>
    public static Filter Raw(string where)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(where);
        return new(where, "raw");
    }

    /// <summary>Matches records that satisfy every filter.</summary>
    public static Filter All(params Filter[] filters) => Join("AND", filters);

    /// <summary>Matches records that satisfy at least one filter.</summary>
    public static Filter Any(params Filter[] filters) => Join("OR", filters);

    /// <summary>Combines with another filter so both must match.</summary>
    public Filter And(Filter other) => Join("AND", [this, other]);

    /// <summary>Combines with another filter so either can match.</summary>
    public Filter Or(Filter other) => Join("OR", [this, other]);

    /// <summary>Returns the query string.</summary>
    public override string ToString() => _text;

    /// <summary>Returns the query string.</summary>
    public static implicit operator string(Filter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return filter._text;
    }

    internal static Filter Condition(int fid, string op, FieldValue value) =>
        new($"{{{fid}.{op}.'{Escape(value.ToString())}'}}", null);

    private static Filter Join(string joiner, Filter[] filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        if (filters.Length == 0)
        {
            throw new ArgumentException("At least one filter is required.", nameof(filters));
        }

        if (filters.Length == 1)
        {
            return filters[0];
        }

        // A group only needs parentheses when it mixes joiners: {1}AND{2}AND{3} is fine flat,
        // but {1}OR{2} inside an AND has to be wrapped or Quickbase reads it left to right.
        return new(string.Concat(filters.Select((f, i) => (i > 0 ? joiner : "") + (f._joiner is null || f._joiner == joiner ? f._text : "(" + f._text + ")"))), joiner);
    }

    // Quickbase ends a value at the first unescaped quote.
    private static string Escape(string value) => value.Replace("'", "\\'");
}

/// <summary>A field waiting for its comparison. Created by <see cref="Filter.Fid(int)"/>.</summary>
public readonly struct FilterField : IEquatable<FilterField>
{
    private readonly int _fid;

    internal FilterField(int fid) => _fid = fid;

    /// <summary>Equal to (EX).</summary>
    public Filter Is(FieldValue value) => Filter.Condition(_fid, "EX", value);

    /// <summary>Not equal to (XEX).</summary>
    public Filter IsNot(FieldValue value) => Filter.Condition(_fid, "XEX", value);

    /// <summary>Contains (CT).</summary>
    public Filter Contains(FieldValue value) => Filter.Condition(_fid, "CT", value);

    /// <summary>Does not contain (XCT).</summary>
    public Filter DoesNotContain(FieldValue value) => Filter.Condition(_fid, "XCT", value);

    /// <summary>Starts with (SW).</summary>
    public Filter StartsWith(FieldValue value) => Filter.Condition(_fid, "SW", value);

    /// <summary>Does not start with (XSW).</summary>
    public Filter DoesNotStartWith(FieldValue value) => Filter.Condition(_fid, "XSW", value);

    /// <summary>List or user field has the value (HAS).</summary>
    public Filter Has(FieldValue value) => Filter.Condition(_fid, "HAS", value);

    /// <summary>List or user field lacks the value (XHAS).</summary>
    public Filter DoesNotHave(FieldValue value) => Filter.Condition(_fid, "XHAS", value);

    /// <summary>Less than (LT).</summary>
    public Filter Under(FieldValue value) => Filter.Condition(_fid, "LT", value);

    /// <summary>Less than or equal to (LTE).</summary>
    public Filter AtMost(FieldValue value) => Filter.Condition(_fid, "LTE", value);

    /// <summary>Greater than (GT).</summary>
    public Filter Over(FieldValue value) => Filter.Condition(_fid, "GT", value);

    /// <summary>Greater than or equal to (GTE).</summary>
    public Filter AtLeast(FieldValue value) => Filter.Condition(_fid, "GTE", value);

    /// <summary>Date is before (BF).</summary>
    public Filter Before(FieldValue value) => Filter.Condition(_fid, "BF", value);

    /// <summary>Date is on or before (OBF).</summary>
    public Filter OnOrBefore(FieldValue value) => Filter.Condition(_fid, "OBF", value);

    /// <summary>Date is after (AF).</summary>
    public Filter After(FieldValue value) => Filter.Condition(_fid, "AF", value);

    /// <summary>Date is on or after (OAF).</summary>
    public Filter OnOrAfter(FieldValue value) => Filter.Condition(_fid, "OAF", value);

    /// <summary>Date falls in a named range such as <c>today</c> or <c>last 7 days</c> (IR).</summary>
    public Filter InRange(FieldValue range) => Filter.Condition(_fid, "IR", range);

    /// <summary>Date falls outside a named range (XIR).</summary>
    public Filter NotInRange(FieldValue range) => Filter.Condition(_fid, "XIR", range);

    /// <summary>Compares the stored value rather than the displayed one, such as a user ID (TV).</summary>
    public Filter TrueValue(FieldValue value) => Filter.Condition(_fid, "TV", value);

    /// <summary>Checkbox is checked.</summary>
    public Filter IsChecked() => Filter.Condition(_fid, "EX", true);

    /// <summary>Checkbox is not checked.</summary>
    public Filter IsUnchecked() => Filter.Condition(_fid, "EX", false);

    /// <summary>Field is empty.</summary>
    public Filter IsBlank() => Filter.Condition(_fid, "EX", "");

    /// <summary>Field has any value.</summary>
    public Filter IsNotBlank() => Filter.Condition(_fid, "XEX", "");

    /// <inheritdoc />
    public bool Equals(FilterField other) => _fid == other._fid;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is FilterField other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _fid;

    /// <summary>Compares two fields.</summary>
    public static bool operator ==(FilterField left, FilterField right) => left.Equals(right);

    /// <summary>Compares two fields.</summary>
    public static bool operator !=(FilterField left, FilterField right) => !left.Equals(right);
}
