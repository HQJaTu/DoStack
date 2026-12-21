using DoableStack.Core;

namespace DoableStack.Core.Tests;

/// <summary>Finished work is purged after the retention period (SPEC §6.5); live work never is.</summary>
public class RetentionTests
{
    private static readonly DateTime Start = new(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);

    private static (WorkStack Stack, Func<DateTime, DateTime> SetTime) NewStack()
    {
        var now = Start;
        var s = new WorkStack { Clock = () => now };
        return (s, t => now = t);
    }

    [Fact]
    public void Done_and_dropped_tasks_finished_before_the_cutoff_are_purged()
    {
        var (s, setTime) = NewStack();
        var a = s.Capture("old done"); var b = s.Capture("old dropped"); var c = s.Capture("recent done");
        s.Done(a.Id); s.Drop(b.Id);
        setTime(Start.AddDays(20));
        s.Done(c.Id);

        var state = Retention.Purge(s.Export(), Start.AddDays(10), out var purged);

        Assert.Equal(new[] { "recent done" }, state.History.Select(x => x.Title));
        Assert.Equal(new[] { "old done", "old dropped" }, purged.Select(x => x.Title).Order());
    }

    [Fact]
    public void Live_tasks_are_never_purged_however_old()
    {
        var (s, setTime) = NewStack();
        var inbox = s.Capture("inbox"); var stack = s.Capture("stack"); var waiting = s.Capture("waiting");
        s.NowSolo(stack.Id); s.Wait(waiting.Id, "Matti");
        setTime(Start.AddYears(1));

        var state = Retention.Purge(s.Export(), Start.AddDays(300), out var purged);

        Assert.Empty(purged);
        Assert.Single(state.Inbox); Assert.Single(state.Levels); Assert.Single(state.Waiting);
    }

    [Fact]
    public void Rebuild_from_a_snapshot_applies_the_later_ops_on_top()
    {
        var (s, _) = NewStack();
        var a = s.Capture("in the snapshot");
        var snapshot = s.Export();
        var later = new List<Op>();
        s.Journal += later.Add;
        s.NowSolo(a.Id);
        var b = s.Capture("after the snapshot");

        var other = new WorkStack();
        other.Rebuild(snapshot, later);

        Assert.Equal(new[] { "in the snapshot" }, other.Now.Select(x => x.Title));
        Assert.Equal(new[] { "after the snapshot" }, other.Inbox.Select(x => x.Title));
        Assert.Equal(b.Number, other.Inbox[0].Number);
    }
}
