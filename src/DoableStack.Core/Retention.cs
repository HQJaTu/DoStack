namespace DoableStack.Core;

/// <summary>Finished work is kept for a while and then purged, so the stored data stays small (SPEC §6.5).</summary>
public static class Retention
{
    /// <summary>Done and dropped tasks stay in History this long, then compaction purges them.</summary>
    public const int PurgeAfterDays = 30;

    /// <summary>The state without the done and dropped tasks that finished before <paramref name="cutoffUtc"/>.
    /// Live tasks are never purged, however old they are.</summary>
    public static StackState Purge(StackState state, DateTime cutoffUtc, out List<WorkItem> purged)
    {
        bool Old(WorkItem x) => x.State is WorkState.Done or WorkState.Dropped && x.CompletedUtc is DateTime c && c < cutoffUtc;
        purged = state.History.Where(Old).ToList();
        return state with { History = state.History.Where(x => !Old(x)).ToList() };
    }
}
