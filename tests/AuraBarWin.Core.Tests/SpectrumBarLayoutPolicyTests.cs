using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class SpectrumBarLayoutPolicyTests
{
    [Fact]
    public void ResolveMaxHeight_ClampsToTaskbarAvailableHeight()
    {
        Assert.Equal(22, SpectrumBarLayoutPolicy.ResolveMaxHeight(22, 26));
        Assert.Equal(26, SpectrumBarLayoutPolicy.ResolveMaxHeight(40, 26));
    }

    [Fact]
    public void CalculateBarHeight_UsesMaximumOnlyAtFullScale()
    {
        Assert.Equal(2, SpectrumBarLayoutPolicy.CalculateBarHeight(0, 2, 22));
        Assert.Equal(12, SpectrumBarLayoutPolicy.CalculateBarHeight(0.5, 2, 22));
        Assert.Equal(22, SpectrumBarLayoutPolicy.CalculateBarHeight(1, 2, 22));
    }
}
