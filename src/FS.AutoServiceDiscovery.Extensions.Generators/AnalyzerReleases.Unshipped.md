; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
ASD001 | Usage | Warning | Decorator does not implement its decorated service type
ASD002 | Usage | Warning | Class does not implement its explicit service type
ASD003 | Usage | Warning | Class carries more than one form of a discovery attribute
ASD004 | Usage | Warning | [ServiceRegistration] on a generic type definition
ASD005 | Usage | Warning | Unusable condition type
ASD006 | Usage | Warning | Discovery attribute on a class that is never registered
