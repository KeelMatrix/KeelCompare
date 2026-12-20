using KeelCompare.Application;
using Xunit;

namespace KeelCompare.Tests;

public class WorkspaceStateTests
{
    [Fact]
    public void NewWorkspaceStartsWithTwoEmptyInputs()
    {
        var workspace = new WorkspaceState();

        Assert.Empty(workspace.LeftText);
        Assert.Empty(workspace.RightText);
    }

    [Fact]
    public void NewWorkspaceUsesExactComparisonByDefault()
    {
        var options = new WorkspaceState().Options;

        Assert.False(options.IgnoreCase);
        Assert.False(options.IgnoreTrailingWhitespace);
        Assert.False(options.IgnoreBlankLines);
        Assert.False(options.IgnoreLineEndings);
    }
}
