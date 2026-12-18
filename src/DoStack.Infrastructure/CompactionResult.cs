namespace DoStack.Infrastructure;

/// <summary>What a compaction did, in words the user can be shown (SPEC §6.5).</summary>
/// <param name="Ran">False when nothing was written (not due, already running, failed); <see cref="Note"/> says why.</param>
/// <param name="Note">Something the user should know: why it did not run, or why old files were kept.</param>
/// <param name="Failed">Something went wrong that the user must hear about (not merely "not due yet").</param>
public sealed record CompactionResult(bool Ran, int Purged, int FilesDeleted, string? Note, bool Failed = false)
{
    public static CompactionResult NotRun(string why) => new(false, 0, 0, why);
    public static CompactionResult Failure(string why) => new(false, 0, 0, why, Failed: true);

    public string Summary => !Ran ? Note ?? "Nothing was done." :
        $"Compacted. Removed {Purged} finished task{(Purged == 1 ? "" : "s")} older than {DoStack.Core.Retention.PurgeAfterDays} days " +
        $"and {FilesDeleted} old log file{(FilesDeleted == 1 ? "" : "s")}." + (Note is null ? "" : "\n" + Note);
}
