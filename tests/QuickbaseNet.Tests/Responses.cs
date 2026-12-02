using System.Globalization;
using System.Text;

namespace QuickbaseNet.Tests;

internal static class Responses
{
    // Builds a query response with records whose Record ID# runs from firstRid.
    public static string Page(int firstRid, int count, int totalRecords, int skip)
    {
        var data = new StringBuilder();
        for (var i = 0; i < count; i++)
        {
            if (i > 0)
            {
                data.Append(',');
            }

            data.Append(CultureInfo.InvariantCulture, $$$"""{"3":{"value":{{{firstRid + i}}}},"6":{"value":"Row {{{firstRid + i}}}"}}""");
        }

        return $$"""
            {
              "data": [{{data}}],
              "fields": [{"id":3,"label":"Record ID#","type":"recordid"},{"id":6,"label":"Name","type":"text"}],
              "metadata": {"totalRecords":{{totalRecords}},"numRecords":{{count}},"numFields":2,"skip":{{skip}}}
            }
            """;
    }
}
