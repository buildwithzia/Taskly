using Taskly.Models;

namespace Taskly.Services;

// Only the writer touches SQLite. Newer values supersede pending writes for the same ID.
public sealed class SaveQueue(TaskStore store)
{
    public TaskStore Store => store;
    public event Action? BackupFailed;
    private readonly object _gate = new();
    private Dictionary<Guid, Entry?> _pending = [];
    private Preferences? _settings;
    private Task? _writer;
    private bool _checkDaily;

    public void CheckDaily()
    {
        lock (_gate)
        {
            if (_error != null) return;
            _checkDaily = true;
            _writer ??= Task.Run(Write);
        }
    }
    private Exception? _error;
    public Exception? Error { get { lock (_gate) return _error; } }
    public event Action? StatusChanged;

    public void Enqueue(IEnumerable<KeyValuePair<Guid, Entry?>> changes, Preferences preferences)
    {
        lock (_gate)
        {
            foreach (var (id, value) in changes) _pending[id] = value;
            _settings = preferences;
            if (_error == null) _writer ??= Task.Run(Write);
        }
    }

    private void Write()
    {
        while (true)
        {
            Dictionary<Guid, Entry?> batch;
            Preferences? preferences;
            lock (_gate)
            {
                if (_settings == null && !_checkDaily) { _writer = null; return; }
                _checkDaily = false;
                batch = _pending;
                preferences = _settings;
                _pending = [];
                _settings = null;
            }
            try { if (preferences != null) store.Save(batch, preferences); }
            catch (Exception error)
            {
                ErrorLog.Write(store.Root, "save", error);
                lock (_gate)
                {
                    foreach (var pair in batch) _pending.TryAdd(pair.Key, pair.Value);
                    _settings ??= preferences;
                    _error = error;
                    _writer = null;
                }
                StatusChanged?.Invoke();
                return;
            }
            try { store.Daily(DateTime.Now, batch.Count != 0); }
            catch (Exception error)
            {
                ErrorLog.Write(store.Root, "daily", error);
                BackupFailed?.Invoke();
            }
        }
    }

    public async Task<bool> FlushAsync(bool retry = false)
    {
        while (true)
        {
            Task writer;
            lock (_gate)
            {
                if (_error != null && !retry) return false;
                if (_settings == null && _writer == null) return _error == null;
                _error = null;
                writer = _writer ??= Task.Run(Write);
            }
            retry = false;
            await writer.ConfigureAwait(false);
        }
    }
}
