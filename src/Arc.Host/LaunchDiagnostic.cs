namespace Arc.Host;

internal sealed record LaunchDiagnostic(string Severity, string Code, string Source, string Message, string Remedy);
