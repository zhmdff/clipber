using System.Runtime.InteropServices;

namespace Clipber.Services;

/// <summary>One running copy per user session; later launches only notify the first one.</summary>
public sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle _launched;
    private RegisteredWaitHandle? _wait;

    public SingleInstance(string name)
        => _launched = new EventWaitHandle(false, EventResetMode.AutoReset, name, out _isFirst);

    private readonly bool _isFirst;
    public bool IsFirst => _isFirst;

    /// <summary>Called by a later launch before it exits.</summary>
    public void SignalFirst()
    {
        // This process was just launched by the user, so it may hand over the right to take focus.
        AllowSetForegroundWindow(-1);
        _launched.Set();
    }

    /// <summary>Runs <paramref name="callback"/> on a pool thread for each later launch.</summary>
    public void OnSecondLaunch(Action callback)
        => _wait = ThreadPool.RegisterWaitForSingleObject(
            _launched, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _wait?.Unregister(null);
        _launched.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
