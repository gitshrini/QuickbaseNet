# Filters

`Filter.Fid(n)` starts a condition on field `n`. The result converts to `string` wherever a where clause is expected, so it can go straight into `RecordQuery.Where` or `DeleteAsync`.

| Method | Quickbase operator | Notes |
|---|---|---|
| `Is` / `IsNot` | EX / XEX | Exact match. Case insensitive in Quickbase. |
| `Contains` / `DoesNotContain` | CT / XCT | Substring. |
| `StartsWith` / `DoesNotStartWith` | SW / XSW | |
| `Has` / `DoesNotHave` | HAS / XHAS | Multi-select text and list-user fields. |
| `Under` / `AtMost` | LT / LTE | Numbers and dates. |
| `Over` / `AtLeast` | GT / GTE | Numbers and dates. |
| `Before` / `OnOrBefore` | BF / OBF | Dates. |
| `After` / `OnOrAfter` | AF / OAF | Dates. |
| `InRange` / `NotInRange` | IR / XIR | Date ranges, including relative ones such as `"today"`. |
| `TrueValue` | TV | Matches a user field by its true value. |
| `IsChecked` / `IsUnchecked` | EX 'true' / EX 'false' | Checkbox fields. |
| `IsBlank` / `IsNotBlank` | EX '' / XEX '' | |

## Combining

```csharp
Filter.Fid(7).Is("Open").And(Filter.Fid(9).Over(1000));
Filter.All(a, b, c);   // a AND b AND c
Filter.Any(a, b);      // a OR b
```

Mixed groups get parentheses and chains of the same joiner stay flat:

```
{7.EX.'Open'}AND({8.EX.'East'}OR{8.EX.'West'})AND{9.GTE.'1000'}
```

## Values

- Numbers and dates use the invariant culture.
- `DateOnly` and date-only `DateTime` values are written as `yyyy-MM-dd`. `DateTimeOffset` is written in UTC.
- Single quotes inside values are escaped.
- `Filter.Raw("{6.CT.'roof'}")` passes a clause through untouched. Use it only for operators the builder does not cover.

## Date Modified

Fid 2 is Date Modified on every table. `Filter.Fid(2).OnOrAfter(watermark)` is the standard incremental filter. See [sync.md](sync.md) for why it is `OnOrAfter` and not `After`.
