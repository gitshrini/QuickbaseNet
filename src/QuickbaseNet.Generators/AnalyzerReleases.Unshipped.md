; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
QBN001 | QuickbaseNet | Warning | Type with [Fid] properties is not partial
QBN002 | QuickbaseNet | Warning | Property type has no generated conversion
QBN003 | QuickbaseNet | Error | Same fid mapped twice
QBN004 | QuickbaseNet | Warning | Type cannot be created by the mapper
