namespace Arc.Host;

internal readonly record struct ModCall(uint Method, int Offset, uint Target, uint Constrained);
