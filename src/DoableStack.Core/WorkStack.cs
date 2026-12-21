namespace DoableStack.Core;

/// <summary>Outcome of an operation that may be refused by the hard parallel limit (SPEC §4.3).</summary>
public enum PlaceResult { Ok, LevelFull, NotFound, InvalidState }

/// <summary>
/// The work queue: Inbox (unprioritized), a stack of levels (#1 = Now, #2 = Next, ...), Waiting, and History.
/// In-memory model. Every successful change raises <see cref="Journal"/> with an <see cref="Op"/>; replaying the ops in
/// the same order on an empty stack gives the same state (SPEC §6.2). Ops refer to tasks by id, never by position, so
/// they stay meaningful when several devices' logs are merged. Undo is itself a journaled op that restores tasks.
/// </summary>
public sealed class WorkStack
{
    public const int MaxPerLevel = 3; // hard limit, not configurable (SPEC §4.3)
    private const int MaxUndo = 20;

    private List<WorkItem> _inbox = new();
    private List<List<WorkItem>> _levels = new();
    private List<WorkItem> _waiting = new();
    private List<WorkItem> _history = new();
    private readonly List<List<RestoreEntry>> _undo = new(); // newest last; local to this session, never replayed
    private int _lastNumber; // the number given to the most recent capture, in merge order
    private bool _replaying;
    private DateTime? _replayAt;

    /// <summary>Task numbers run 1..this and then wrap, skipping numbers of live tasks. A display handle, not a spec
    /// invariant: every device must use the same value or their numbers would diverge, so only tests change it.</summary>
    public int NumberCeiling { get; init; } = 99;

    /// <summary>Set by a host while it carries out an action for someone else (the Claude Code pipe). Every op journaled
    /// meanwhile records it. Purely informational.</summary>
    public OpActor? Actor { get; set; }

    /// <summary>Longest notes text a task may reach by appending.</summary>
    public const int MaxNotesLength = 50_000;

    public event Action? Changed;

    /// <summary>Raised once for every successful state change, before <see cref="Changed"/>. Never raised during replay.</summary>
    public event Action<Op>? Journal;

    /// <summary>Raised when a <see cref="Journal"/> handler throws. The change stays in memory; the host decides how to tell the user.</summary>
    public event Action<Exception>? JournalFailed;

    /// <summary>Time source for timestamps (tests inject a fake clock). During replay the op's own time is used.</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    private DateTime NowUtc => _replayAt ?? Clock();

    public IReadOnlyList<WorkItem> Inbox => _inbox;
    public IReadOnlyList<IReadOnlyList<WorkItem>> Levels => _levels;
    public IReadOnlyList<WorkItem> Waiting => _waiting;
    public IReadOnlyList<WorkItem> History => _history;
    public IReadOnlyList<WorkItem> Now => _levels.Count > 0 ? _levels[0] : Array.Empty<WorkItem>();
    public IReadOnlyList<WorkItem> Next => _levels.Count > 1 ? _levels[1] : Array.Empty<WorkItem>();
    public bool CanUndo => _undo.Count > 0;

    // ---- capture: everything new lands in the Inbox, unprioritized (SPEC §4.1) ----
    public WorkItem Capture(string title, string? sourceText = null, string? sourceLink = null, string notes = "", bool lowPriority = false) =>
        CaptureCore(Guid.NewGuid(), NowUtc, new Captured(title, sourceText, sourceLink, notes, lowPriority), claim: null);

    /// <summary>What a capture says about the new task, from the user or from a journaled op.</summary>
    private sealed record Captured(string Title, string? SourceText, string? SourceLink, string Notes, bool Low);

    private WorkItem CaptureCore(Guid id, DateTime at, Captured c, int? claim)
    {
        var (title, sourceText, sourceLink, notes, low) = c;
        var existing = Find(id, out _);
        if (existing is not null) return existing; // the same op seen twice (a merge replays everything): idempotent

        Remember(new RestoreEntry(id, Deleted: true));
        // Only https links are ever kept (SPEC §7.4): an explicit link must be https, otherwise look for one in the title.
        sourceLink = LinkDetector.IsHttps(sourceLink) ? sourceLink : LinkDetector.FindHttps(title);
        var item = new WorkItem { Id = id, CreatedUtc = at, Title = title.Trim(), Notes = notes, SourceText = sourceText, SourceLink = sourceLink, LowPriority = low, Number = Resolve(claim) };
        _lastNumber = item.Number;
        InsertNewestFirst(_inbox, item, x => x.CreatedUtc);
        Emit(new Op(OpTypes.Capture, at, id, item.Title, notes, sourceText, sourceLink, Low: low ? true : null, Num: item.Number));
        Notify();
        return item;
    }

    // ---- placing (from Inbox or Waiting; also re-placing a stack task) ----

    /// <summary>Now: solo (push). The task becomes #1 alone; the old #1 group becomes #2 intact.</summary>
    public PlaceResult NowSolo(Guid id) => PlaceAsLevel(id, OpTypes.NowSolo, _ => 0);

    /// <summary>Now: in parallel. Joins #1; refused when #1 already holds 3 (caller offers solo instead).</summary>
    public PlaceResult NowParallel(Guid id) =>
        _levels.Count == 0 ? NowSolo(id) : JoinCore(id, _levels[0], OpTypes.JoinNow, null);

    /// <summary>Next: the task becomes its own level at #2 (or #1 if the stack is empty).</summary>
    public PlaceResult NextUp(Guid id) => PlaceAsLevel(id, OpTypes.NextUp, count => Math.Min(1, count));

    /// <summary>Join Next: joins the existing #2 level (tandem), if it has room.</summary>
    public PlaceResult JoinNext(Guid id) =>
        _levels.Count > 1 ? JoinCore(id, _levels[1], OpTypes.JoinNext, null) : NextUp(id);

    /// <summary>Bottom: its own level at the end of the stack.</summary>
    public PlaceResult Bottom(Guid id) => PlaceAsLevel(id, OpTypes.Bottom, count => count);

    /// <summary>Place so that the task ends up as its own level at <paramref name="levelIndex"/> (counted without the task's
    /// own level, if it was alone there). Recorded as "before the level that contains X", not as an index.</summary>
    public PlaceResult PlaceAt(Guid id, int levelIndex)
    {
        var item = Find(id, out _);
        if (item is null) return PlaceResult.NotFound;
        var others = _levels.Where(l => !(l.Count == 1 && l[0] == item)).ToList();
        return PlaceBefore(id, levelIndex >= 0 && levelIndex < others.Count ? others[levelIndex][0].Id : null);
    }

    /// <summary>Drop between levels (drag): <paramref name="gap"/> is the gap as the user saw it, 0 = above #1,
    /// <c>Levels.Count</c> = below the last level. Dropping a lone task where it already is changes nothing.</summary>
    public PlaceResult PlaceBetween(Guid id, int gap)
    {
        gap = Math.Clamp(gap, 0, _levels.Count);
        return PlaceBefore(id, gap < _levels.Count ? _levels[gap][0].Id : null);
    }

    /// <summary>Own level directly above the level that contains <paramref name="anchorId"/>; no anchor (or an anchor no
    /// longer in the stack) means the bottom of the stack.</summary>
    public PlaceResult PlaceBefore(Guid id, Guid? anchorId)
    {
        var item = Find(id, out var where);
        if (item is null) return PlaceResult.NotFound;
        if (item.State is WorkState.Done or WorkState.Dropped) return PlaceResult.InvalidState;

        var target = anchorId is null ? null : LevelOf(anchorId.Value);
        if (where == Where.Stack)
        {
            var own = LevelOf(id)!;
            int li = _levels.IndexOf(own);
            int ti = target is null ? _levels.Count : _levels.IndexOf(target);
            if (own.Count == 1 && (ti == li || ti == li + 1)) return PlaceResult.Ok; // already exactly there
        }

        Remember(id);
        Detach(item, where);
        int at = target is null || !_levels.Contains(target) ? _levels.Count : _levels.IndexOf(target);
        _levels.Insert(at, new List<WorkItem> { item });
        EnterStack(item);
        Emit(new Op(OpTypes.PlaceBefore, NowUtc, id, AnchorId: anchorId));
        Notify();
        return PlaceResult.Ok;
    }

    /// <summary>Place onto an existing level (join), if it has room. Recorded as "join the level that contains X".</summary>
    public PlaceResult Join(Guid id, int levelIndex) =>
        levelIndex < 0 || levelIndex >= _levels.Count ? PlaceResult.NotFound : JoinLevelOf(id, _levels[levelIndex][0].Id);

    public PlaceResult JoinLevelOf(Guid id, Guid anchorId)
    {
        var target = LevelOf(anchorId);
        return target is null ? PlaceResult.NotFound : JoinCore(id, target, OpTypes.JoinOf, anchorId);
    }

    private PlaceResult JoinCore(Guid id, List<WorkItem> target, string opType, Guid? anchorId)
    {
        var item = Find(id, out var where);
        if (item is null) return PlaceResult.NotFound;
        if (item.State is WorkState.Done or WorkState.Dropped) return PlaceResult.InvalidState;
        if (target.Contains(item)) return PlaceResult.Ok;
        if (target.Count >= MaxPerLevel)
        {
            if (!_replaying) return PlaceResult.LevelFull;
            // Two devices filled the same level at once: the later task gets its own level just below (SPEC §4.3 split)
            // rather than disappearing, and every device makes the same choice.
            Detach(item, where);
            _levels.Insert(_levels.Contains(target) ? _levels.IndexOf(target) + 1 : _levels.Count, new List<WorkItem> { item });
            EnterStack(item);
            return PlaceResult.Ok;
        }

        Remember(id);
        Detach(item, where);
        target.Add(item);
        EnterStack(item);
        Emit(new Op(opType, NowUtc, id, AnchorId: anchorId));
        Notify();
        return PlaceResult.Ok;
    }

    /// <summary>Detaches the task and makes it its own level at the index computed from the remaining level count.</summary>
    private PlaceResult PlaceAsLevel(Guid id, string opType, Func<int, int> indexAfterDetach)
    {
        var item = Find(id, out var where);
        if (item is null) return PlaceResult.NotFound;
        if (item.State is WorkState.Done or WorkState.Dropped) return PlaceResult.InvalidState;

        Remember(id);
        Detach(item, where);
        _levels.Insert(Math.Clamp(indexAfterDetach(_levels.Count), 0, _levels.Count), new List<WorkItem> { item });
        EnterStack(item);
        Emit(new Op(opType, NowUtc, id));
        Notify();
        return PlaceResult.Ok;
    }

    private static void EnterStack(WorkItem item)
    {
        item.State = WorkState.Stack; item.WaitingOn = null; item.WaitingSinceUtc = null;
    }

    // ---- moving within the stack ----

    /// <summary>Move up/down one place (SPEC §4.2): alone in level → swap with neighbour level;
    /// in a group → leaves the group, becoming its own level directly above/below.</summary>
    public PlaceResult Move(Guid id, int direction)
    {
        var item = Find(id, out var where);
        if (item is null || where != Where.Stack) return PlaceResult.NotFound;
        var level = LevelOf(id)!;
        int li = _levels.IndexOf(level);

        if (level.Count == 1)
        {
            int to = li + Math.Sign(direction);
            if (to < 0 || to >= _levels.Count) return PlaceResult.Ok; // already at the end: nothing changes
            Remember(id);
            (_levels[li], _levels[to]) = (_levels[to], _levels[li]);
        }
        else
        {
            Remember(id);
            level.Remove(item);
            int insertAt = direction < 0 ? li : li + 1;
            _levels.Insert(insertAt, new List<WorkItem> { item });
        }
        Emit(new Op(OpTypes.Move, NowUtc, id, Direction: direction));
        Notify();
        return PlaceResult.Ok;
    }

    // ---- leaving the stack ----

    public bool Done(Guid id) => Finish(id, WorkState.Done, OpTypes.Done);
    public bool Drop(Guid id) => Finish(id, WorkState.Dropped, OpTypes.Drop);

    /// <summary>Done: whole level (Shift+D), for tandem tasks that finish together.</summary>
    public bool DoneLevel(int levelIndex) =>
        levelIndex >= 0 && levelIndex < _levels.Count && DoneLevelOf(_levels[levelIndex][0].Id);

    /// <summary>Done: the whole level that contains <paramref name="anchorId"/>.</summary>
    public bool DoneLevelOf(Guid anchorId)
    {
        var level = LevelOf(anchorId);
        if (level is null) return false;
        Remember(level.Select(x => x.Id).ToArray());
        var at = NowUtc;
        foreach (var it in level.ToList())
        {
            it.State = WorkState.Done; it.CompletedUtc = at;
            InsertNewestFirst(_history, it, x => x.CompletedUtc ?? DateTime.MinValue);
        }
        _levels.Remove(level);
        Emit(new Op(OpTypes.DoneLevelOf, at, AnchorId: anchorId));
        Notify();
        return true;
    }

    public bool Wait(Guid id, string waitingOn)
    {
        var item = Find(id, out var where);
        if (item is null || where is Where.History or Where.Waiting) return false;
        Remember(id);
        Detach(item, where);
        var at = NowUtc;
        item.State = WorkState.Waiting; item.WaitingOn = waitingOn; item.WaitingSinceUtc = at;
        InsertNewestFirst(_waiting, item, x => x.WaitingSinceUtc ?? DateTime.MinValue);
        Emit(new Op(OpTypes.Wait, at, id, WaitingOn: waitingOn));
        Notify();
        return true;
    }

    private bool Finish(Guid id, WorkState end, string opType)
    {
        var item = Find(id, out var where);
        if (item is null || where == Where.History) return false;
        Remember(id);
        Detach(item, where);
        var at = NowUtc;
        item.State = end; item.CompletedUtc = at; item.WaitingOn = null; item.WaitingSinceUtc = null;
        InsertNewestFirst(_history, item, x => x.CompletedUtc ?? DateTime.MinValue);
        Emit(new Op(opType, at, id));
        Notify();
        return true;
    }

    // ---- editing ----

    /// <summary>Changes a task's title (typo fixes). The op carries the full new text. An empty title is refused: the task would
    /// become invisible, and "I removed all the text by accident" must not be possible (SPEC §6.4). A task without a link
    /// picks up an https link typed into the new title.</summary>
    /// <summary>Adds a line to a task's notes. Never rewrites what is there; refused when empty, unknown, finished or too long.</summary>
    public bool AppendNote(Guid id, string text)
    {
        text = text.Trim();
        var item = Find(id, out var where);
        if (item is null || where == Where.History || text.Length == 0) return false;
        var combined = item.Notes.Length == 0 ? text : item.Notes + "\n" + text;
        if (combined.Length > MaxNotesLength) return false;

        Remember(new RestoreEntry(id, UnappendNotes: text));
        item.Notes = combined;
        Emit(new Op(OpTypes.AppendNote, NowUtc, id, Notes: text));
        Notify();
        return true;
    }

    // Takes out the latest whole block equal to what was appended (blocks are separated by a newline), wherever it
    // sits now: another device may have appended after it. Unchanged if it is not there any more.
    private static string RemoveAppended(string notes, string text)
    {
        for (int i = notes.Length - text.Length; i >= 0; i--)
        {
            if (string.CompareOrdinal(notes, i, text, 0, text.Length) != 0) continue;
            int end = i + text.Length;
            if ((i > 0 && notes[i - 1] != '\n') || (end < notes.Length && notes[end] != '\n')) continue;
            if (i > 0) return notes.Remove(i - 1, text.Length + 1); // with the newline before it
            return end < notes.Length ? notes.Remove(0, text.Length + 1) : ""; // first block: with the newline after it
        }
        return notes;
    }

    public bool Edit(Guid id, string title)
    {
        title = title.Trim();
        var item = Find(id, out _);
        if (item is null || title.Length == 0) return false;
        if (item.Title == title) return true; // nothing to change, nothing to journal

        Remember(new RestoreEntry(id, TextOnly: true, Title: item.Title, SourceLink: item.SourceLink));
        item.Title = title;
        item.SourceLink ??= LinkDetector.FindHttps(title);
        Emit(new Op(OpTypes.Edit, NowUtc, id, Title: title));
        Notify();
        return true;
    }

    // ---- undo: a journaled "restore these tasks" op (compensating, SPEC §6.4), so it works across devices ----

    public bool Undo()
    {
        if (_undo.Count == 0) return false;
        var entries = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        ApplyRestore(entries);
        Emit(new Op(OpTypes.Restore, NowUtc, Entries: entries));
        Notify();
        return true;
    }

    private void ApplyRestore(IEnumerable<RestoreEntry> entries)
    {
        foreach (var e in entries)
        {
            var item = Find(e.Id, out var where);
            if (item is null) continue; // not known (yet): nothing to restore
            if (RestoreText(item, e)) continue;
            Detach(item, where);
            if (e.Deleted) continue;

            Reinsert(item, e);
            // Undoing a done/drop whose number was reused meanwhile: the restored task takes a new one (rule applied
            // identically on every device, as the restore is replayed in the same order).
            if (e.State is not (WorkState.Done or WorkState.Dropped) && InUse(item.Number, item))
            { item.Number = NextNumber(); _lastNumber = item.Number; }
        }
    }

    /// <summary>Undo of a text change (notes appended, title or link edited): the task stays where it is.</summary>
    private static bool RestoreText(WorkItem item, RestoreEntry e)
    {
        if (e.UnappendNotes is not null) { item.Notes = RemoveAppended(item.Notes, e.UnappendNotes); return true; }
        if (!e.TextOnly) return false;
        item.Title = e.Title ?? item.Title; item.SourceLink = e.SourceLink;
        return true;
    }

    /// <summary>Puts a detached task back in the state the entry recorded.</summary>
    private void Reinsert(WorkItem item, RestoreEntry e)
    {
        item.CompletedUtc = null; item.WaitingOn = null; item.WaitingSinceUtc = null;
        item.State = e.State;
        switch (e.State)
        {
            case WorkState.Inbox:
                InsertNewestFirst(_inbox, item, x => x.CreatedUtc);
                break;
            case WorkState.Waiting:
                item.WaitingOn = e.WaitingOn; item.WaitingSinceUtc = e.WaitingSinceUtc;
                InsertNewestFirst(_waiting, item, x => x.WaitingSinceUtc ?? DateTime.MinValue);
                break;
            case WorkState.Done:
            case WorkState.Dropped:
                item.CompletedUtc = e.CompletedUtc;
                InsertNewestFirst(_history, item, x => x.CompletedUtc ?? DateTime.MinValue);
                break;
            case WorkState.Stack:
                ReinsertInStack(item, e);
                break;
        }
    }

    /// <summary>Back with its old level mates if any is still in the stack (as its own level below theirs when
    /// that level is full), otherwise as its own level above the level it used to be above.</summary>
    private void ReinsertInStack(WorkItem item, RestoreEntry e)
    {
        var mateLevel = e.Mates?.Select(LevelOf).FirstOrDefault(l => l is not null);
        if (mateLevel is not null && mateLevel.Count < MaxPerLevel)
            mateLevel.Insert(Math.Min(e.IndexInLevel ?? int.MaxValue, mateLevel.Count), item);
        else if (mateLevel is not null)
            _levels.Insert(_levels.IndexOf(mateLevel) + 1, new List<WorkItem> { item });
        else
        {
            var before = e.BeforeId is null ? null : LevelOf(e.BeforeId.Value);
            _levels.Insert(before is null ? _levels.Count : _levels.IndexOf(before), new List<WorkItem> { item });
        }
    }

    // ---- task numbers (SPEC §10.21) ----
    // A capture CLAIMS the next number after the previous capture (wrapping, skipping live tasks). Merging is a pure
    // function of the ordered ops, so every device resolves a clash the same way: the earlier capture keeps its claim,
    // the later one takes the next free number. Numbers of done and dropped tasks are free again.

    /// <summary>The live task (Inbox, stack or Waiting) with this number, or null.</summary>
    public WorkItem? FindLive(int number) => LiveItems().FirstOrDefault(x => x.Number == number);

    private IEnumerable<WorkItem> LiveItems() => _inbox.Concat(_levels.SelectMany(l => l)).Concat(_waiting);

    private bool InUse(int number, WorkItem? except = null) => LiveItems().Any(x => x.Number == number && x != except);

    private int Resolve(int? claim) => claim is >= 1 && !InUse(claim.Value) ? claim.Value : NextNumber();

    private int NextNumber()
    {
        for (int k = 1; k <= NumberCeiling; k++)
        {
            int n = (_lastNumber + k - 1) % NumberCeiling + 1;
            if (!InUse(n)) return n;
        }
        int beyond = NumberCeiling + 1; // every number is taken: a longer one is better than none
        while (InUse(beyond)) beyond++;
        return beyond;
    }

    // ---- persistence support (SPEC §6.2): snapshot export/load, replay of journaled ops ----

    /// <summary>A deep copy of the current state.</summary>
    public StackState Export() => new(
        _inbox.Select(x => x.Clone()).ToList(),
        _levels.Select(l => l.Select(x => x.Clone()).ToList()).ToList(),
        _waiting.Select(x => x.Clone()).ToList(),
        _history.Select(x => x.Clone()).ToList(),
        _lastNumber);

    /// <summary>Replaces the whole state (from a snapshot). Undo history starts empty.</summary>
    public void Load(StackState state)
    {
        SetState(state);
        _undo.Clear();
        Notify();
    }

    private void SetState(StackState state)
    {
        _inbox = state.Inbox.Select(x => x.Clone()).ToList();
        _levels = state.Levels.Select(l => l.Select(x => x.Clone()).ToList()).ToList();
        _waiting = state.Waiting.Select(x => x.Clone()).ToList();
        _history = state.History.Select(x => x.Clone()).ToList();
        _lastNumber = state.LastNumber;
    }

    /// <summary>Applies journaled ops in order without journaling them again. Refused ops are skipped and unknown op types
    /// are ignored, so a newer log never breaks an older app. The local undo history is kept.</summary>
    public void Replay(IEnumerable<Op> ops)
    {
        foreach (var op in ops) Apply(op);
        _replaying = false;
        Notify();
    }

    /// <summary>Throws the current state away and rebuilds it from <paramref name="ops"/>, which must be the complete
    /// history in merge order. Used when ops from another device arrive "in the past" of ops already applied.
    /// The local undo history is kept.</summary>
    public void Rebuild(IEnumerable<Op> ops) => Rebuild(new StackState(new(), new(), new(), new()), ops);

    /// <summary>Like <see cref="Rebuild(IEnumerable{Op})"/>, but starts from a snapshot (SPEC §6.5): <paramref name="ops"/>
    /// are the ops the snapshot does not contain, in merge order. The local undo history is kept.</summary>
    public void Rebuild(StackState baseState, IEnumerable<Op> ops)
    {
        SetState(baseState);
        Replay(ops);
    }

    /// <summary>Applies one journaled op. Returns false if the type is unknown.</summary>
    public bool Apply(Op op)
    {
        _replaying = true; _replayAt = op.At;
        try
        {
            var id = op.Id ?? Guid.Empty;
            switch (op.Type)
            {
                case OpTypes.Capture: CaptureCore(id, op.At, new Captured(op.Title ?? "", op.SourceText, op.SourceLink, op.Notes ?? "", op.Low == true), op.Num); break;
                case OpTypes.NowSolo: NowSolo(id); break;
                case OpTypes.JoinNow: NowParallel(id); break;
                case OpTypes.NextUp: NextUp(id); break;
                case OpTypes.JoinNext: JoinNext(id); break;
                case OpTypes.Bottom: Bottom(id); break;
                case OpTypes.PlaceBefore: PlaceBefore(id, op.AnchorId); break;
                case OpTypes.JoinOf: { if (op.AnchorId is Guid a) JoinLevelOf(id, a); } break;
                case OpTypes.Move: Move(id, op.Direction ?? 0); break;
                case OpTypes.Done: Done(id); break;
                case OpTypes.Drop: Drop(id); break;
                case OpTypes.DoneLevelOf: { if (op.AnchorId is Guid b) DoneLevelOf(b); } break;
                case OpTypes.Wait: Wait(id, op.WaitingOn ?? ""); break;
                case OpTypes.Edit: Edit(id, op.Title ?? ""); break;
                case OpTypes.AppendNote: AppendNote(id, op.Notes ?? ""); break;
                case OpTypes.Restore: { if (op.Entries is not null) ApplyRestore(op.Entries); } break;

                case OpTypes.LegacyPlaceAt: PlaceAt(id, op.Index ?? 0); break;
                case OpTypes.LegacyJoin: Join(id, op.Index ?? 0); break;
                case OpTypes.LegacyDoneLevel: DoneLevel(op.Index ?? -1); break;
                case OpTypes.LegacyUndo: break; // snapshot-based undo of format 1 cannot be reproduced; ignored

                default: return false;
            }
            return true;
        }
        finally { _replaying = false; _replayAt = null; }
    }

    // ---- internals ----

    private enum Where { None, Inbox, Stack, Waiting, History }

    private WorkItem? Find(Guid id, out Where where)
    {
        var i = _inbox.FirstOrDefault(x => x.Id == id);
        if (i is not null) { where = Where.Inbox; return i; }
        foreach (var lv in _levels)
        {
            var s = lv.FirstOrDefault(x => x.Id == id);
            if (s is not null) { where = Where.Stack; return s; }
        }
        var w = _waiting.FirstOrDefault(x => x.Id == id);
        if (w is not null) { where = Where.Waiting; return w; }
        var h = _history.FirstOrDefault(x => x.Id == id);
        if (h is not null) { where = Where.History; return h; }
        where = Where.None; return null;
    }

    private List<WorkItem>? LevelOf(Guid id) => _levels.FirstOrDefault(l => l.Any(x => x.Id == id));

    private void Detach(WorkItem item, Where where)
    {
        switch (where)
        {
            case Where.Inbox: _inbox.Remove(item); break;
            case Where.Waiting: _waiting.Remove(item); break;
            case Where.History: _history.Remove(item); break;
            case Where.Stack:
                foreach (var lv in _levels) lv.Remove(item);
                // Pop (SPEC §4.1): an empty level disappears, so if #1 became empty the whole #2 level is now #1.
                _levels.RemoveAll(lv => lv.Count == 0);
                break;
        }
    }

    /// <summary>Inbox, Waiting and History are ordered by a timestamp on the task (newest first), not by insertion order,
    /// so every device ends up with the same order. Among equal timestamps the newly inserted task goes first.</summary>
    private static void InsertNewestFirst(List<WorkItem> list, WorkItem item, Func<WorkItem, DateTime> key)
    {
        var k = key(item);
        int i = list.FindIndex(x => key(x) <= k);
        if (i < 0) list.Add(item); else list.Insert(i, item);
    }

    // ---- undo bookkeeping: before changing tasks, remember how to put them back ----

    private void Remember(params Guid[] ids) => Remember(ids.Select(PlacementOf).OfType<RestoreEntry>().ToArray());

    private void Remember(params RestoreEntry[] entries)
    {
        if (_replaying || entries.Length == 0) return;
        _undo.Add(entries.ToList());
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
    }

    private RestoreEntry? PlacementOf(Guid id)
    {
        var item = Find(id, out var where);
        if (item is null) return null;
        switch (where)
        {
            case Where.Inbox: return new RestoreEntry(id, State: WorkState.Inbox);
            case Where.Waiting: return new RestoreEntry(id, State: WorkState.Waiting, WaitingOn: item.WaitingOn, WaitingSinceUtc: item.WaitingSinceUtc);
            case Where.History: return new RestoreEntry(id, State: item.State, CompletedUtc: item.CompletedUtc);
            default:
                var level = LevelOf(id)!;
                int li = _levels.IndexOf(level);
                return new RestoreEntry(id, State: WorkState.Stack,
                    Mates: level.Where(x => x != item).Select(x => x.Id).ToList(),
                    BeforeId: li + 1 < _levels.Count ? _levels[li + 1][0].Id : null,
                    IndexInLevel: level.IndexOf(item));
        }
    }

    private void Notify() { if (!_replaying) Changed?.Invoke(); }

    private void Emit(Op op)
    {
        if (_replaying) return;
        try { Journal?.Invoke(Actor is null ? op : op with { By = Actor.By, Instructed = Actor.Instructed }); }
        catch (Exception ex) { JournalFailed?.Invoke(ex); }
    }
}
