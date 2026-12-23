using KeelCompare.Core;

namespace KeelCompare.Application;

/// <summary>The edited inputs and the last known disk versions for safe saves after reopening.</summary>
public sealed record WorkspaceDraft(WorkspaceState Inputs, LoadedTextFile? LeftBaseline, LoadedTextFile? RightBaseline);

/// <summary>Immutable input snapshot for one comparison.</summary>
public sealed record WorkspaceState
{
    public string LeftText { get; init; } = string.Empty;
    public string RightText { get; init; } = string.Empty;
    public ComparisonOptions Options { get; init; } = new();
}
