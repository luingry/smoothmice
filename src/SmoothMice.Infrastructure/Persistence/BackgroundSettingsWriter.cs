namespace SmoothMice.Infrastructure.Persistence;

/// <summary>
/// Runs settings saves on a pool thread, one at a time, so the disk never delays the thread that owns the mouse
/// hook. The write reads the current settings itself: requests that pile up collapse into one save of the latest
/// state, and an older state can never land on top of a newer one.
/// </summary>
public sealed class BackgroundSettingsWriter
{
    private readonly object _stateGate = new();
    private readonly object _writeGate = new();
    private readonly Action _write;
    private readonly Action<Exception> _onError;
    private bool _pending;
    private bool _running;

    /// <param name="onError">Receives a failed background write, on the pool thread.</param>
    public BackgroundSettingsWriter(Action write, Action<Exception> onError)
    {
        _write = write;
        _onError = onError;
    }

    /// <summary>Schedules a save and returns at once.</summary>
    public void Request()
    {
        lock (_stateGate)
        {
            _pending = true;
            if (_running) return;
            _running = true;
        }
        ThreadPool.QueueUserWorkItem(_ => Drain());
    }

    /// <summary>Saves on the calling thread, after any write in progress. Throws what the write throws.</summary>
    public void Flush()
    {
        lock (_stateGate) _pending = false;
        lock (_writeGate) _write();
    }

    private void Drain()
    {
        while (true)
        {
            lock (_stateGate)
            {
                if (!_pending)
                {
                    _running = false;
                    return;
                }
                _pending = false;
            }

            try
            {
                lock (_writeGate) _write();
            }
            catch (Exception error)
            {
                _onError(error);
            }
        }
    }
}
