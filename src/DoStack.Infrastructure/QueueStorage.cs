using System.Text.Json;
using DoStack.Core;

namespace DoStack.Infrastructure;

/// <summary>
/// Connects a <see cref="WorkStack"/> to the shared queue on disk (SPEC §6.2). The queue is the merge of every device's op
/// log, ordered by hybrid-logical-clock stamp, so any workstation that can reach the folder sees and changes the same queue.
/// <list type="bullet">
/// <item>At startup it reads all devices' logs and rebuilds the stack from them.</item>
/// <item>Every local change is stamped and appended to <b>this device's</b> log only (nobody else ever writes it).</item>
/// <item>While running it watches the folder (plus a slow poll as a fallback) and applies other devices' ops as OneDrive
/// delivers them. Ops that arrive "in the past" of ops already applied trigger a rebuild from the merged log.</item>
/// </list>
/// All members must be called on the thread that owns the stack (the UI thread); <c>post</c> is how timer and watcher
/// threads get back onto it.
/// </summary>
public sealed class QueueStorage : IDisposable
{
    private readonly WorkStack _stack;
    private readonly FileOpLog _log;
    private readonly DevicesReader _reader;
    private readonly HybridClock _clock;
    private readonly Action<Action> _post;
    private readonly List<StampedOp> _merged = new();             // every known op, in merge order
    private readonly HashSet<(string Device, long Seq)> _known = new();
    private readonly Queue<StampedOp> _pending = new();           // already applied in memory, not yet written to disk
    private long _seq;
    private StampedOp? _lastApplied;
    private FileSystemWatcher? _watcher;
    private Timer? _debounce, _poll;
    private bool _disposed;

    private QueueStorage(WorkStack stack, StorageLocation location, string deviceName, Action<Action> post, Func<DateTime>? utcNow)
    {
        _stack = stack; Location = location; _post = post;
        _log = new FileOpLog(location.Root, deviceName);
        _reader = new DevicesReader(location.Root);
        _clock = new HybridClock(utcNow);
    }

    public StorageLocation Location { get; }

    /// <summary>This device's name in the merged order (its folder name).</summary>
    public string DeviceName => _log.DeviceName;

    /// <summary>Something found at startup the user should hear about (unreadable lines in this device's own log). Null if clean.</summary>
    public string? Notice { get; private set; }

    /// <summary>Raised when writing a change failed. The change is still in memory and is retried on the next change or poll.</summary>
    public event Action<string>? Problem;

    /// <summary>Restores <paramref name="stack"/> from the shared queue in <paramref name="location"/> and starts journaling and
    /// watching. Throws if the folder cannot be read; the caller decides whether to run without saving.</summary>
    /// <param name="post">Runs an action on the stack's thread (the UI dispatcher). Default: run inline.</param>
    /// <param name="watch">False in tests: no watcher or timers; call <see cref="SyncNow"/> by hand.</param>
    public static QueueStorage Open(WorkStack stack, StorageLocation location, string deviceName,
        Action<Action>? post = null, bool watch = true, Func<DateTime>? utcNow = null)
    {
        var s = new QueueStorage(stack, location, deviceName, post ?? (a => a()), utcNow);
        s._log.Initialize();

        var (entries, skipped) = s._reader.ReadAll();
        entries.Sort(StampedOp.Order);
        foreach (var e in entries) { s._merged.Add(e); s._known.Add((e.Device, e.Seq)); s._clock.Observe(e.Hlc); }
        s._seq = entries.Where(e => e.Device == s._log.DeviceName).Select(e => e.Seq).DefaultIfEmpty(0).Max();
        s._lastApplied = entries.Count > 0 ? entries[^1] : null;
        stack.Rebuild(entries.Select(e => e.Op));

        if (skipped.GetValueOrDefault(s._log.DeviceName) is int n and > 0)
            s.Notice = $"{n} unreadable line(s) in this device's operation log were skipped.";

        stack.Journal += s.OnJournal;
        if (watch) s.StartWatching();
        return s;
    }

    private void OnJournal(Op op)
    {
        // The stamp is later than everything seen so far, so this op belongs at the end of the merged order.
        var e = new StampedOp(_clock.Next(), _log.DeviceName, ++_seq, op);
        _merged.Add(e); _known.Add((e.Device, e.Seq)); _lastApplied = e;
        _pending.Enqueue(e);
        FlushPending();
    }

    private void FlushPending()
    {
        while (_pending.Count > 0)
        {
            var e = _pending.Peek();
            try { _log.Append(new LogEntry(e.Seq, e.Hlc.ToString(), e.Op)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Still applied in memory and kept in the merged list, so nothing is lost while the app runs.
                Problem?.Invoke($"Could not save your last change to {Location.Root}: {ex.Message}");
                return;
            }
            _pending.Dequeue();
        }
    }

    /// <summary>Applies whatever other devices have written since the last look. Cheap when nothing changed.</summary>
    public void SyncNow()
    {
        if (_disposed) return;
        FlushPending();

        List<StampedOp> fresh;
        try
        {
            fresh = _reader.ReadAll(excludeDevice: _log.DeviceName).Entries.Where(e => !_known.Contains((e.Device, e.Seq))).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; } // try again at the next poll
        if (fresh.Count == 0) return;

        fresh.Sort(StampedOp.Order);
        foreach (var f in fresh) { _known.Add((f.Device, f.Seq)); _clock.Observe(f.Hlc); }

        if (_lastApplied is null || StampedOp.Order.Compare(fresh[0], _lastApplied) > 0)
        {
            _merged.AddRange(fresh);
            _stack.Replay(fresh.Select(f => f.Op)); // all newer than what is applied: just continue
        }
        else
        {
            _merged.AddRange(fresh);
            _merged.Sort(StampedOp.Order);
            _stack.Rebuild(_merged.Select(m => m.Op)); // something happened "before" ops we already applied: redo in order
        }
        _lastApplied = _merged[^1];
    }

    // ---- watching: change events (debounced) plus a slow poll, because file events can be missed on synced folders ----

    private void StartWatching()
    {
        var dir = Path.Combine(Location.Root, "devices");
        Directory.CreateDirectory(dir);
        _debounce = new Timer(_ => Post(SyncNow));
        _poll = new Timer(_ => Post(SyncNow), null, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60));
        _watcher = new FileSystemWatcher(dir, "*.jsonl")
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
        };
        void Kick() => _debounce?.Change(1000, Timeout.Infinite);
        _watcher.Created += (_, _) => Kick();
        _watcher.Changed += (_, _) => Kick();
        _watcher.Renamed += (_, _) => Kick();
        _watcher.EnableRaisingEvents = true;
    }

    private void Post(Action action) => _post(() =>
    {
        if (_disposed) return;
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { /* next poll retries */ }
    });

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _watcher?.Dispose(); _debounce?.Dispose(); _poll?.Dispose();
        _stack.Journal -= OnJournal;
        FlushPending(); // the ops are applied in memory; this is the last chance to get them onto disk
    }
}
