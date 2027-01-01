namespace AuraBarWin.Core.Modules;

public sealed class TaskbarRefreshTracker
{
    private const int VerificationDelayTicks = 2;
    private const int VerificationPassCount = 2;

    private string? _lastShellState;
    private int _remainingVerificationPasses;
    private int _ticksUntilVerification;

    public bool ShouldForceReapply(string shellState)
    {
        if (!string.Equals(_lastShellState, shellState, StringComparison.Ordinal))
        {
            _lastShellState = shellState;
            _remainingVerificationPasses = VerificationPassCount;
            _ticksUntilVerification = VerificationDelayTicks;
            return true;
        }

        if (_remainingVerificationPasses == 0)
        {
            return false;
        }

        _ticksUntilVerification--;
        if (_ticksUntilVerification > 0)
        {
            return false;
        }

        _remainingVerificationPasses--;
        _ticksUntilVerification = VerificationDelayTicks;
        return true;
    }

    public void Invalidate()
    {
        _lastShellState = null;
        _remainingVerificationPasses = 0;
        _ticksUntilVerification = 0;
    }
}
