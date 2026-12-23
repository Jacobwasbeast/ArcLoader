namespace Arc;

public enum DependencyKind
{
    Required = '!',
    Suggested = '?',
    Recommended = '+',
    Conflict = '-',
    Breaks = 'X'
}
