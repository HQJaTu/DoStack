namespace DoableStack.Core;

/// <summary>Names of journaled operations. Strings (not an enum) so old logs stay readable when new ops are added.</summary>
public static class OpTypes
{
    public const string Capture = "Capture";
    public const string NowSolo = "NowSolo";
    public const string JoinNow = "JoinNow";          // join whatever is #1 when the op is applied
    public const string NextUp = "NextUp";
    public const string JoinNext = "JoinNext";        // join whatever is #2 when the op is applied
    public const string Bottom = "Bottom";
    public const string PlaceBefore = "PlaceBefore";  // own level directly above the level that contains AnchorId (none = bottom)
    public const string JoinOf = "JoinOf";            // join the level that contains AnchorId
    public const string Move = "Move";
    public const string Done = "Done";
    public const string Drop = "Drop";
    public const string DoneLevelOf = "DoneLevelOf";  // finish the whole level that contains AnchorId
    public const string Wait = "Wait";
    public const string AppendNote = "AppendNote";    // the appended text only, so two devices appending at once both survive
    public const string Edit = "Edit";                // new full title (full values, not diffs: history and "oops" recovery stay trivial, SPEC §6.4)
    public const string Restore = "Restore";          // undo: put the listed tasks back (compensating op, SPEC §6.4)

    // Format 1 (single device, positional). Still replayed so old logs keep their meaning; never written any more.
    public const string LegacyPlaceAt = "PlaceAt";
    public const string LegacyJoin = "Join";
    public const string LegacyDoneLevel = "DoneLevel";
    public const string LegacyUndo = "Undo";
}

/// <summary>
/// One user action, as written to the operation log (SPEC §6.2). Ops describe <b>intent in terms of task ids</b>
/// ("join the level that contains X"), never positions ("join level 2"): when several devices' logs are merged, a
/// position can mean something different than what the user saw, an id cannot. Ids and timestamps are carried in the
/// op, never generated during replay, so every device that replays the same ops reaches the same state.
/// </summary>
public sealed record Op(
    string Type,
    DateTime At,
    Guid? Id = null,
    string? Title = null,
    string? Notes = null,
    string? SourceText = null,
    string? SourceLink = null,
    string? WaitingOn = null,
    int? Index = null,
    int? Direction = null,
    Guid? AnchorId = null,
    List<RestoreEntry>? Entries = null,
    bool? Low = null,
    int? Num = null,
    string? By = null,
    bool? Instructed = null);

/// <summary>How to put one task back (undo): where it was before the operation that is being undone.</summary>
/// <param name="Deleted">The task did not exist before (undoing a capture): remove it.</param>
/// <param name="Mates">For a stack task: the other tasks of its level. If any is still in the stack, it rejoins that level.</param>
/// <param name="TextOnly">Restore only <see cref="Title"/> and <see cref="SourceLink"/> (undoing an edit); the task stays where it is.</param>
/// <param name="UnappendNotes">Undoing an appended note: remove this text from the end of the notes (and leave anything appended later).</param>
/// <param name="IndexInLevel">For a stack task: its slot inside the level, so a group keeps its order.</param>
/// <param name="BeforeId">For a stack task: the first task of the level that followed it. Otherwise it goes to the end.</param>
public sealed record RestoreEntry(
    Guid Id,
    bool Deleted = false,
    WorkState State = WorkState.Inbox,
    string? WaitingOn = null,
    DateTime? CompletedUtc = null,
    DateTime? WaitingSinceUtc = null,
    List<Guid>? Mates = null,
    Guid? BeforeId = null,
    int? IndexInLevel = null,
    bool TextOnly = false,
    string? Title = null,
    string? SourceLink = null,
    string? UnappendNotes = null);

/// <summary>Who caused an op when it was not the user at the keyboard: recorded in the log, never used for decisions
/// (SPEC §7.4: "via Claude Code", and whether the user asked for it).</summary>
public sealed record OpActor(string By, bool? Instructed = null);

/// <summary>The whole queue at one point in time. Contains no undo history.</summary>
public sealed record StackState(
    List<WorkItem> Inbox,
    List<List<WorkItem>> Levels,
    List<WorkItem> Waiting,
    List<WorkItem> History,
    int LastNumber = 0);
