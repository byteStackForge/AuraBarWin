using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class SliderAdjustmentPolicyTests
{
    [Theory]
    [InlineData(10, 0, 255, 5, 1, 15)]
    [InlineData(10, 0, 255, 5, -1, 5)]
    [InlineData(0, 0, 255, 5, -1, 0)]
    [InlineData(255, 0, 255, 5, 1, 255)]
    [InlineData(1, 1, 12, 0.25, 1, 1.25)]
    public void Adjust_UsesConfiguredStepAndClampsToRange(
        double current,
        double minimum,
        double maximum,
        double step,
        int direction,
        double expected)
    {
        Assert.Equal(expected, SliderAdjustmentPolicy.Adjust(current, minimum, maximum, step, direction), 6);
    }

    [Fact]
    public void TryNormalizeStep_PreservesIntegerAndFractionalSemantics()
    {
        Assert.True(SliderAdjustmentPolicy.TryNormalizeStep(2.6, 1, 0, 255, out var integerStep));
        Assert.Equal(3, integerStep);

        Assert.True(SliderAdjustmentPolicy.TryNormalizeStep(0.126, 0.5, 1, 12, out var fractionalStep));
        Assert.Equal(0.13, fractionalStep);

        Assert.False(SliderAdjustmentPolicy.TryNormalizeStep(0, 1, 0, 255, out _));
        Assert.False(SliderAdjustmentPolicy.TryNormalizeStep(double.NaN, 1, 0, 255, out _));
    }
}
