namespace RestoranSiparis.Server.Infrastructure;

/// <summary>Yedek geri yüklenirken diğer istekleri kısa süre durdurur.</summary>
public class RequestGate
{
    private readonly Lock _lock = new();
    private int _active;
    private bool _closed;
    private TaskCompletionSource? _drained;

    public IDisposable Enter()
    {
        lock (_lock)
        {
            if (_closed) throw new AppException(503, "Yedek geri yükleniyor. Birazdan tekrar deneyin.");
            _active++;
        }
        return new Releaser(Leave);
    }

    /// <summary>Yeni istekleri durdurur ve içerideki isteklerin bitmesini bekler.</summary>
    public async Task<IDisposable> CloseAsync(TimeSpan timeout)
    {
        Task drained;
        lock (_lock)
        {
            if (_closed) throw AppException.Conflict("Şu anda başka bir geri yükleme sürüyor.");
            _closed = true;
            _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
            if (_active == 0) _drained.SetResult();
            drained = _drained.Task;
        }
        try
        {
            await drained.WaitAsync(timeout);
        }
        catch (TimeoutException)
        {
            Open();
            throw AppException.Conflict("Program şu anda meşgul. Birazdan tekrar deneyin.");
        }
        return new Releaser(Open);
    }

    private void Leave()
    {
        lock (_lock)
        {
            if (--_active == 0 && _closed) _drained?.TrySetResult();
        }
    }

    private void Open()
    {
        lock (_lock) _closed = false;
    }

    private sealed class Releaser(Action release) : IDisposable
    {
        private Action? _release = release;
        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }
}
