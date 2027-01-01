namespace AuraBarWin.Core.Updates;

public sealed class UpdateOperationLifetime
{
    private CancellationTokenSource? _active;

    public void BeginChecking(CancellationTokenSource checking)
    {
        TryCancel(_active);
        _active = checking;
    }

    public void CompleteChecking(CancellationTokenSource checking)
    {
        if (ReferenceEquals(_active, checking))
        {
            _active = null;
        }
    }

    public CancellationTokenSource BeginInstalling()
    {
        TryCancel(_active);
        var installing = new CancellationTokenSource();
        _active = installing;
        return installing;
    }

    public void CompleteInstalling(CancellationTokenSource installing)
    {
        if (ReferenceEquals(_active, installing))
        {
            _active = null;
        }

        installing.Dispose();
    }

    public void CancelActive() => TryCancel(_active);

    private static void TryCancel(CancellationTokenSource? cancellation)
    {
        try
        {
            cancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
