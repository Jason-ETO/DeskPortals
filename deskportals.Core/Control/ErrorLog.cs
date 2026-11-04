namespace DeskPortals.Core.Control;

/// <summary>The most recent errors, kept in memory only. Thread-safe.</summary>
public sealed class ErrorLog
{
    private readonly int _capacity;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Queue<ErrorEntry> _entries = new();
    private readonly object _lock = new();

    public ErrorLog(int capacity = 50, Func<DateTimeOffset>? clock = null)
    {
        _capacity = capacity;
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <summary>Raised after an error is added, on the thread that added it.</summary>
    public event Action? Changed;

    public void Add(string message)
    {
        lock (_lock)
        {
            _entries.Enqueue(new ErrorEntry { Time = _clock(), Message = message });
            while (_entries.Count > _capacity) _entries.Dequeue();
        }
        Changed?.Invoke();
    }

    /// <summary>Oldest first.</summary>
    public List<ErrorEntry> Snapshot()
    {
        lock (_lock)
        {
            return _entries.ToList();
        }
    }
}
