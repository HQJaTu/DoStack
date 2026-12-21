namespace DoableStack.Infrastructure;

/// <summary>What a compaction did, in words the user can be shown (SPEC §6.5).</summary>
/// <param name="Ran">False when nothing was written (not due, already running, failed); <see cref="Note"/> says why.</param>
/// <param name="Note">Something the user should know: why it did not run, or why old files were kept.</param>
/// <param name="Failed">Something went wrong that the user must hear about (not merely "not due yet").</param>
public sealed record CompactionResult(bool Ran, int Purged, int FilesDeleted, string? Note, bool Failed = false)
{
    public static CompactionResult NotRun(string why) => new(false, 0, 0, why);
    public static CompactionResult Failure(string why) => new(false, 0, 0, why, Failed: true);

    public string Summary
    {
        get
        {
            if (!Ran) return Note ?? "Nothing was done.";
            var text = $"Compacted. Removed {Count(Purged, "finished task")} older than {DoableStack.Core.Retention.PurgeAfterDays} days " +
                       $"and {Count(FilesDeleted, "old log file")}.";
            return Note is null ? text : text + "\n" + Note;
        }
    }

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";
}
