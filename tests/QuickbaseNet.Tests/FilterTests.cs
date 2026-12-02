namespace QuickbaseNet.Tests;

public sealed class FilterTests
{
    public static TheoryData<Filter, string> Operators => new()
    {
        { Filter.Fid(6).Is("Open"), "{6.EX.'Open'}" },
        { Filter.Fid(6).IsNot("Open"), "{6.XEX.'Open'}" },
        { Filter.Fid(6).Contains("corp"), "{6.CT.'corp'}" },
        { Filter.Fid(6).DoesNotContain("corp"), "{6.XCT.'corp'}" },
        { Filter.Fid(6).StartsWith("A"), "{6.SW.'A'}" },
        { Filter.Fid(6).DoesNotStartWith("A"), "{6.XSW.'A'}" },
        { Filter.Fid(12).Has("Red"), "{12.HAS.'Red'}" },
        { Filter.Fid(12).DoesNotHave("Red"), "{12.XHAS.'Red'}" },
        { Filter.Fid(9).Under(10), "{9.LT.'10'}" },
        { Filter.Fid(9).AtMost(10), "{9.LTE.'10'}" },
        { Filter.Fid(9).Over(1000), "{9.GT.'1000'}" },
        { Filter.Fid(9).AtLeast(10.5m), "{9.GTE.'10.5'}" },
        { Filter.Fid(8).Before(FieldValue.Date(new DateTime(2025, 1, 31))), "{8.BF.'2025-01-31'}" },
        { Filter.Fid(8).OnOrBefore(FieldValue.Date(new DateTime(2025, 1, 31))), "{8.OBF.'2025-01-31'}" },
        { Filter.Fid(8).After(FieldValue.Date(new DateTime(2025, 1, 31))), "{8.AF.'2025-01-31'}" },
        { Filter.Fid(2).OnOrAfter(new DateTimeOffset(2025, 1, 31, 8, 30, 0, TimeSpan.FromHours(-5))), "{2.OAF.'2025-01-31T13:30:00.000Z'}" },
        { Filter.Fid(8).InRange("last 7 days"), "{8.IR.'last 7 days'}" },
        { Filter.Fid(8).NotInRange("this month"), "{8.XIR.'this month'}" },
        { Filter.Fid(14).TrueValue("57400113.c9bm"), "{14.TV.'57400113.c9bm'}" },
        { Filter.Fid(10).IsChecked(), "{10.EX.'true'}" },
        { Filter.Fid(10).IsUnchecked(), "{10.EX.'false'}" },
        { Filter.Fid(6).IsBlank(), "{6.EX.''}" },
        { Filter.Fid(6).IsNotBlank(), "{6.XEX.''}" },
    };

    [Theory]
    [MemberData(nameof(Operators))]
    public void Formats_every_operator(Filter filter, string expected) => Assert.Equal(expected, filter.ToString());

    [Fact]
    public void And_joins_without_extra_parentheses()
    {
        string where = Filter.Fid(7).Is("Open").And(Filter.Fid(9).Over(1000));

        Assert.Equal("{7.EX.'Open'}AND{9.GT.'1000'}", where);
    }

    [Fact]
    public void Mixed_groups_are_wrapped()
    {
        var filter = Filter.Fid(7).Is("Open").And(Filter.Fid(9).Over(1000).Or(Filter.Fid(10).IsChecked()));

        Assert.Equal("{7.EX.'Open'}AND({9.GT.'1000'}OR{10.EX.'true'})", filter.ToString());
    }

    [Fact]
    public void All_and_any_build_groups()
    {
        var filter = Filter.All(
            Filter.Fid(7).Is("Open"),
            Filter.Any(Filter.Fid(8).Is("East"), Filter.Fid(8).Is("West")),
            Filter.Fid(9).AtLeast(1));

        Assert.Equal("{7.EX.'Open'}AND({8.EX.'East'}OR{8.EX.'West'})AND{9.GTE.'1'}", filter.ToString());
    }

    [Fact]
    public void Same_joiner_chains_stay_flat()
    {
        var filter = Filter.Fid(1).Is(1).And(Filter.Fid(2).Is(2)).And(Filter.Fid(3).Is(3));

        Assert.Equal("{1.EX.'1'}AND{2.EX.'2'}AND{3.EX.'3'}", filter.ToString());
    }

    [Fact]
    public void Raw_filters_are_wrapped_when_combined()
    {
        var filter = Filter.Raw("{6.EX.'a'}OR{6.EX.'b'}").And(Filter.Fid(7).IsNotBlank());

        Assert.Equal("({6.EX.'a'}OR{6.EX.'b'})AND{7.XEX.''}", filter.ToString());
        Assert.Equal("{6.EX.'a'}", Filter.Raw("{6.EX.'a'}").ToString());
    }

    [Fact]
    public void Escapes_single_quotes()
    {
        Assert.Equal(@"{6.EX.'O\'Brien'}", Filter.Fid(6).Is("O'Brien").ToString());
    }

    [Fact]
    public void Single_filter_in_all_is_returned_as_is()
    {
        var only = Filter.Fid(6).Is("x");

        Assert.Same(only, Filter.All(only));
        Assert.Throws<ArgumentException>(() => Filter.Any());
    }

    [Fact]
    public void Numbers_and_dates_ignore_current_culture()
    {
        using var _ = new CultureScope("de-DE");

        Assert.Equal("{9.GT.'1234.56'}", Filter.Fid(9).Over(1234.56m).ToString());
        Assert.Equal("{9.LT.'0.25'}", Filter.Fid(9).Under(0.25).ToString());
        Assert.Equal("{8.OAF.'2025-12-01'}", Filter.Fid(8).OnOrAfter(FieldValue.Date(new DateTime(2025, 12, 1))).ToString());
        Assert.Equal("{2.AF.'2025-12-01T09:05:00.000Z'}", Filter.Fid(2).After(new DateTime(2025, 12, 1, 9, 5, 0, DateTimeKind.Utc)).ToString());
    }

#if !QB_NETSTANDARD
    [Fact]
    public void Date_only_values_format_as_dates()
    {
        Assert.Equal("{8.BF.'2025-01-31'}", Filter.Fid(8).Before(new DateOnly(2025, 1, 31)).ToString());
    }
#endif
}
