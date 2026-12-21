using System.Text.Json;
using DoableStack.Core;

namespace DoableStack.Infrastructure;

/// <summary>
/// Connects a <see cref="WorkStack"/> to the shared queue on disk (SPEC §6.2). The queue is the merge of every device's op
/// log, ordered by hybrid-logical-clock stamp, so any workstation that can reach the folder sees and changes the same queue.
/// <list type="bullet">
/// <item>At startup it loads the shared snapshot (if any) and replays all devices' ops that the snapshot does not contain.</item>
/// <item>Every local change is stamped and appended to <b>this device's</b> log only (nobody else ever writes it).</item>
/// <item>While running it watches the folder (plus a slow poll as a fallback) and applies other devices' ops as OneDrive
/// delivers them. Ops that arrive "in the past" of ops already applied trigger a rebuild from the merged log.</item>
/// <item>Compaction (SPEC §6.5) writes a new shared snapshot without old finished tasks and deletes op files that the
/// previous snapshot already contained.</item>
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
    private readonly Func<DateTime> _utcNow;
    private readonly List<StampedOp> _merged = new();             // every known op not in the snapshot, in merge order
    private readonly HashSet<(string Device, long Seq)> _known = new();
    private readonly Queue<StampedOp> _pending = new();           // already applied in memory, not yet written to disk
    private long _seq;
    private StampedOp? _lastApplied;
    private StackState _base = Empty();                           // the snapshot's state; _merged is replayed on top of it
    private Dictionary<string, long> _covered = new(StringComparer.OrdinalIgnoreCase); // per device: last seq in _base
    private DateTime? _snapshotUtc;
    private bool _compacting;
    private FileSystemWatcher? _watcher;
    private Timer? _debounce, _poll;
    private bool _disposed;

    private QueueStorage(WorkStack stack, StorageLocation location, string deviceName, Action<Action> post, Func<DateTime>? utcNow)
    {
        _stack = stack; Location = location; _post = post; _utcNow = utcNow ?? (() => DateTime.UtcNow);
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

    /// <summary>Compaction runs by itself at startup when the snapshot is older than this ("monthly", SPEC §6.5).</summary>
    public const int CompactEveryDays = 30;

    /// <summary>Restores <paramref name="stack"/> from the shared queue in <paramref name="location"/> and starts journaling and
    /// watching. Throws if the folder (or an existing snapshot) cannot be read; the caller decides whether to run without saving.</summary>
    /// <param name="post">Runs an action on the stack's thread (the UI dispatcher). Default: run inline.</param>
    /// <param name="watch">False in tests: no watcher or timers; call <see cref="SyncNow"/> by hand.</param>
    public static QueueStorage Open(WorkStack stack, StorageLocation location, string deviceName,
        Action<Action>? post = null, bool watch = true, Func<DateTime>? utcNow = null)
    {
        var s = new QueueStorage(stack, location, deviceName, post ?? (a => a()), utcNow);
        s._log.Initialize();

        var snapshot = SnapshotFile.Read(location.Root);
        if (snapshot is not null) s.UseSnapshot(snapshot);

        var (all, skipped) = s._reader.ReadAll();
        var entries = all.Where(e => !s.IsCovered(e)).ToList();
        entries.Sort(StampedOp.Order);
        foreach (var e in entries) { s._merged.Add(e); s._known.Add((e.Device, e.Seq)); s._clock.Observe(e.Hlc); }
        // Our own files may have been deleted by compaction: numbering continues after what the snapshot contains,
        // or new ops would look like ones it already has.
        s._seq = Math.Max(s._covered.GetValueOrDefault(s._log.DeviceName),
            entries.Where(e => e.Device == s._log.DeviceName).Select(e => e.Seq).DefaultIfEmpty(0).Max());
        s._lastApplied = entries.Count > 0 ? entries[^1] : null;
        stack.Rebuild(s._base, entries.Select(e => e.Op));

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
            fresh = _reader.ReadAll(excludeDevice: _log.DeviceName).Entries
                .Where(e => !_known.Contains((e.Device, e.Seq)) && !IsCovered(e)).ToList();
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
            _stack.Rebuild(_base, _merged.Select(m => m.Op)); // something happened "before" ops we already applied: redo in order
        }
        _lastApplied = _merged[^1];
    }

    // ---- compaction (SPEC §6.5) ----

    /// <summary>
    /// Writes a new shared snapshot that contains every op known here (minus done and dropped tasks older than
    /// <see cref="Retention.PurgeAfterDays"/>, which go to the archive), then deletes op files of closed months that the
    /// <b>previous</b> snapshot already contained. Deleting one step behind means a file is only removed once a snapshot that
    /// covers it has been on disk for everyone to read. Disk work runs off the caller's thread; the stack is touched only
    /// on it. Never throws for I/O problems: the result says what happened.
    /// </summary>
    /// <param name="onlyIfDue">Startup: do nothing if the snapshot is younger than <see cref="CompactEveryDays"/>.</param>
    public async Task<CompactionResult> CompactAsync(bool onlyIfDue = false)
    {
        if (_disposed) return CompactionResult.NotRun("DoableStack is closing.");
        if (_compacting) return CompactionResult.NotRun("Compaction is already running.");
        var now = _utcNow();
        if (onlyIfDue && _snapshotUtc is DateTime last && now - last < TimeSpan.FromDays(CompactEveryDays))
            return CompactionResult.NotRun("Not due yet.");

        _compacting = true;
        try
        {
            FlushPending();
            var root = Location.Root;

            // Another device may have compacted since we loaded. A newer snapshot is taken as the starting point; one that
            // knows less than ours about some devices and more about others means two compactions crossed: stop.
            var onDisk = await Task.Run(() => SnapshotFile.Read(root));
            if (_disposed) return CompactionResult.NotRun("DoableStack is closing.");
            if (onDisk is not null && !Contains(_covered, onDisk.Covered))
            {
                if (!Contains(onDisk.Covered, _covered))
                    return CompactionResult.Failure("Another device compacted at the same time. Restart DoableStack and try again.");
                UseSnapshot(onDisk);
                Reapply();
            }

            var (ops, covered) = Coverable();
            var scratch = new WorkStack { NumberCeiling = _stack.NumberCeiling };
            scratch.Rebuild(_base, ops.Select(e => e.Op));
            var state = Retention.Purge(scratch.Export(), now.AddDays(-Retention.PurgeAfterDays), out var purged);
            var snapshot = new Snapshot(SnapshotFile.FormatVersion, DeviceName, now, _clock.Next().ToString(), covered, state);

            var deletable = onDisk?.Covered;
            var (deleted, kept) = await Task.Run(() =>
            {
                // Archive first: if writing the snapshot then fails, a later run archives them again (readers dedupe),
                // whereas the other way round a purged task could vanish without its line.
                ArchiveFile.Append(root, purged);
                SnapshotFile.Write(root, snapshot);
                return deletable is null ? (0, null) : DeleteCoveredFiles(root, deletable, now);
            });
            if (_disposed) return new CompactionResult(true, purged.Count, deleted, kept);

            UseSnapshot(snapshot);
            Reapply();
            return new CompactionResult(true, purged.Count, deleted, kept);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CompactionResult.Failure($"Compaction failed: {ex.Message}");
        }
        finally { _compacting = false; }
    }

    private bool IsCovered(StampedOp e) => e.Seq <= _covered.GetValueOrDefault(e.Device);

    private static bool Contains(Dictionary<string, long> a, Dictionary<string, long> b) =>
        b.All(kv => a.GetValueOrDefault(kv.Key) >= kv.Value);

    private void UseSnapshot(Snapshot snapshot)
    {
        _base = snapshot.State;
        _covered = new Dictionary<string, long>(snapshot.Covered, StringComparer.OrdinalIgnoreCase);
        _snapshotUtc = snapshot.WrittenUtc;
        if (Hlc.TryParse(snapshot.Clock, out var clock)) _clock.Observe(clock);
        _seq = Math.Max(_seq, _covered.GetValueOrDefault(DeviceName));
    }

    /// <summary>After a new snapshot: forget the ops it contains and rebuild the stack from it plus the rest.</summary>
    private void Reapply()
    {
        _merged.RemoveAll(IsCovered);
        _known.RemoveWhere(k => k.Seq <= _covered.GetValueOrDefault(k.Device));
        _lastApplied = _merged.Count > 0 ? _merged[^1] : null;
        _stack.Rebuild(_base, _merged.Select(m => m.Op));
    }

    /// <summary>The ops a new snapshot can contain: per device, the unbroken run of sequence numbers after what the current
    /// snapshot has. An op after a gap (a file not fully synced yet) waits for the next compaction.</summary>
    private (List<StampedOp> Ops, Dictionary<string, long> Covered) Coverable()
    {
        var covered = new Dictionary<string, long>(_covered, StringComparer.OrdinalIgnoreCase);
        var take = new HashSet<StampedOp>();
        foreach (var device in _merged.GroupBy(e => e.Device, StringComparer.OrdinalIgnoreCase))
        {
            long next = covered.GetValueOrDefault(device.Key) + 1;
            foreach (var e in device.OrderBy(e => e.Seq))
            {
                if (e.Seq != next) break;
                take.Add(e); next++;
            }
            if (next - 1 > covered.GetValueOrDefault(device.Key)) covered[device.Key] = next - 1;
        }
        return (_merged.Where(take.Contains).ToList(), covered);
    }

    /// <summary>Deletes op files (of any device) that <paramref name="covered"/> fully contains, for months before the current
    /// one: nobody appends to a closed month. Kept while a device on an older build, which cannot read snapshots, is in use.</summary>
    private static (int Deleted, string? Kept) DeleteCoveredFiles(string root, Dictionary<string, long> covered, DateTime now)
    {
        var reader = new DevicesReader(root); // a fresh one: the stack's reader belongs to the stack's thread
        var old = reader.Devices().FirstOrDefault(d =>
            d.FormatVersion < FileOpLog.FormatVersion && d.LastWriteUtc is DateTime w && now - w < TimeSpan.FromDays(OldBuildDays));
        if (old.Device is not null)
            return (0, $"Old log files were kept because {old.Device} runs an older DoableStack. Update it to free the space.");

        var month = now.ToString("yyyy-MM");
        int deleted = 0;
        foreach (var f in reader.OpFiles())
        {
            if (string.CompareOrdinal(f.Month, month) >= 0 || f.Skipped > 0 || f.Count == 0) continue;
            if (f.MaxSeq > covered.GetValueOrDefault(f.Device)) continue;
            try { File.Delete(f.Path); deleted++; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* stays; the next compaction tries again */ }
        }
        return (deleted, null);
    }

    /// <summary>A device on an older build that has not written for this long is no longer waited for.</summary>
    private const int OldBuildDays = 90;

    private static StackState Empty() => new(new(), new(), new(), new());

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
