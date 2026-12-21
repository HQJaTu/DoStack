using DoableStack.Core;

namespace DoableStack.Infrastructure.Tests;

/// <summary>The words the user is shown after a compaction (SPEC §6.5).</summary>
public class CompactionResultTests
{
    private static readonly int Days = Retention.PurgeAfterDays;

    [Fact]
    public void Not_run_says_why()
    {
        Assert.Equal("Not due yet.", CompactionResult.NotRun("Not due yet.").Summary);
    }

    [Fact]
    public void Not_run_without_a_reason_says_nothing_was_done()
    {
        Assert.Equal("Nothing was done.", new CompactionResult(false, 0, 0, null).Summary);
    }

    [Fact]
    public void One_of_each_is_singular()
    {
        Assert.Equal($"Compacted. Removed 1 finished task older than {Days} days and 1 old log file.",
            new CompactionResult(true, 1, 1, null).Summary);
    }

    [Fact]
    public void Other_counts_are_plural()
    {
        Assert.Equal($"Compacted. Removed 0 finished tasks older than {Days} days and 3 old log files.",
            new CompactionResult(true, 0, 3, null).Summary);
    }

    [Fact]
    public void A_note_goes_on_its_own_line()
    {
        Assert.Equal($"Compacted. Removed 2 finished tasks older than {Days} days and 1 old log file.\nKept one file.",
            new CompactionResult(true, 2, 1, "Kept one file.").Summary);
    }
}
