namespace AuraBarWin.Core.Settings;

public static class SliderAdjustmentPolicy
{
    public static bool TryNormalizeStep(
        double requestedStep,
        double defaultStep,
        double minimum,
        double maximum,
        out double normalizedStep)
    {
        normalizedStep = defaultStep;
        if (!double.IsFinite(requestedStep) ||
            !double.IsFinite(defaultStep) ||
            requestedStep <= 0 ||
            defaultStep <= 0 ||
            maximum <= minimum)
        {
            return false;
        }

        var supportsFractions = Math.Abs(defaultStep % 1) > 0.000001;
        normalizedStep = Math.Round(requestedStep, supportsFractions ? 2 : 0, MidpointRounding.AwayFromZero);
        normalizedStep = Math.Max(normalizedStep, supportsFractions ? 0.01 : 1);
        normalizedStep = Math.Min(normalizedStep, maximum - minimum);
        return true;
    }

    public static double Adjust(
        double currentValue,
        double minimum,
        double maximum,
        double step,
        int direction)
    {
        if (direction == 0 || step <= 0 || !double.IsFinite(step))
        {
            return currentValue;
        }

        var adjusted = currentValue + Math.Sign(direction) * step;
        return Math.Clamp(Math.Round(adjusted, 6), minimum, maximum);
    }
}
