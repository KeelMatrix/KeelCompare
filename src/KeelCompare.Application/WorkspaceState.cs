using KeelCompare.Core;

namespace KeelCompare.Application;

/// <summary>Immutable input snapshot for one comparison.</summary>
public sealed record WorkspaceState
{
    public string LeftText { get; init; } = string.Empty;
    public string RightText { get; init; } = string.Empty;
    public ComparisonOptions Options { get; init; } = new();
}
