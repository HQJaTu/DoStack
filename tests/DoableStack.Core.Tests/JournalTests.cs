namespace DoableStack.Core.Tests;

public class JournalTests
{
    private static (WorkStack Stack, List<Op> Ops) Recording()
    {
        var t = new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc);
        var s = new WorkStack { Clock = () => t = t.AddMinutes(1) };
        var ops = new List<Op>();
        s.Journal += ops.Add;
        return (s, ops);
    }

    /// <summary>Compact, order-sensitive picture of the whole state, including ids and timestamps.</summary>
    private static string Dump(WorkStack s)
    {
        string One(WorkItem x) => $"{x.Id:N}|{x.Title}|{x.State}|{x.WaitingOn}|{x.CreatedUtc:O}|{x.CompletedUtc:O}";
        return string.Join("\n", new[]
        {
            "I:" + string.Join(";", s.Inbox.Select(One)),
            "L:" + string.Join(" / ", s.Levels.Select(l => string.Join(";", l.Select(One)))),
            "W:" + string.Join(";", s.Waiting.Select(One)),
            "H:" + string.Join(";", s.History.Select(One)),
        });
    }

    [Fact]
    public void Replaying_the_journal_reproduces_the_exact_state()
    {
        var (a, ops) = Recording();
        var x = a.Capture("X"); var y = a.Capture("Y"); var z = a.Capture("Z");
        var w = a.Capture("W"); var v = a.Capture("V", "src text", "https://example/1", "some notes");
        a.NowSolo(x.Id);
        a.NowParallel(y.Id);
        a.NextUp(z.Id);
        a.Bottom(w.Id);
        a.PlaceAt(v.Id, 1);
        a.Move(y.Id, 1);
        a.Wait(w.Id, "Matti");
        a.Join(w.Id, 0);
        a.Done(x.Id);
        a.DoneLevel(0);
        a.Drop(v.Id);

        var b = new WorkStack();
        b.Replay(ops);

        Assert.Equal(Dump(a), Dump(b));
    }

    [Fact]
    public void Undo_is_journaled_and_replays_to_the_same_state()
    {
        var (a, ops) = Recording();
        var x = a.Capture("X"); var y = a.Capture("Y");
        a.NowSolo(x.Id);
        a.NowSolo(y.Id);
        a.Undo();
        a.Done(x.Id);
        a.Undo();

        var b = new WorkStack();
        b.Replay(ops);

        Assert.Equal(Dump(a), Dump(b));
        Assert.Contains(ops, o => o.Type == OpTypes.Restore);
    }

    [Fact]
    public void Refused_or_no_op_calls_are_not_journaled()
    {
        var (s, ops) = Recording();
        var items = Enumerable.Range(0, 4).Select(i => s.Capture($"T{i}")).ToList();
        s.NowSolo(items[0].Id);
        s.NowParallel(items[1].Id);
        s.NowParallel(items[2].Id);
        ops.Clear();

        Assert.Equal(PlaceResult.LevelFull, s.NowParallel(items[3].Id)); // #1 already has 3
        Assert.False(s.Done(Guid.NewGuid()));                            // unknown id
        Assert.Equal(PlaceResult.NotFound, s.NowSolo(Guid.NewGuid()));   // unknown id

        Assert.Empty(ops);
    }

    [Fact]
    public void Undo_with_nothing_to_undo_is_not_journaled()
    {
        var (s, ops) = Recording();

        Assert.False(s.Undo());

        Assert.Empty(ops);
    }

    [Fact]
    public void Moving_past_the_end_changes_nothing_and_journals_nothing()
    {
        var (s, ops) = Recording();
        var x = s.Capture("X");
        s.NowSolo(x.Id);
        ops.Clear();

        s.Move(x.Id, -1); // already at the top

        Assert.Empty(ops);
    }

    [Fact]
    public void Journal_is_not_raised_during_replay()
    {
        var (a, ops) = Recording();
        var x = a.Capture("X");
        a.NowSolo(x.Id);

        var b = new WorkStack();
        var echoed = new List<Op>();
        b.Journal += echoed.Add;
        b.Replay(ops);

        Assert.Empty(echoed);
        Assert.Single(b.Now);
    }

    [Fact]
    public void Snapshot_export_and_load_round_trip_and_start_without_undo_history()
    {
        var (a, _) = Recording();
        var x = a.Capture("X"); var y = a.Capture("Y");
        a.NowSolo(x.Id);
        a.Wait(y.Id, "Anna");

        var b = new WorkStack();
        b.Load(a.Export());

        Assert.Equal(Dump(a), Dump(b));
        Assert.False(b.CanUndo);
    }

    [Fact]
    public void Ops_after_a_snapshot_replay_on_top_of_it()
    {
        var (a, ops) = Recording();
        var x = a.Capture("X");
        a.NowSolo(x.Id);
        var snapshot = a.Export();
        ops.Clear();
        var y = a.Capture("Y");
        a.NextUp(y.Id);
        a.Done(x.Id);

        var b = new WorkStack();
        b.Load(snapshot);
        b.Replay(ops);

        Assert.Equal(Dump(a), Dump(b));
    }

    [Fact]
    public void Unknown_op_types_are_ignored_on_replay()
    {
        var s = new WorkStack();
        var known = s.Apply(new Op("FutureThing", DateTime.UtcNow));

        Assert.False(known);
        Assert.Empty(s.Inbox);
    }

    [Fact]
    public void A_failing_journal_handler_does_not_break_the_operation_and_is_reported()
    {
        var s = new WorkStack();
        Exception? reported = null;
        s.Journal += _ => throw new IOException("disk full");
        s.JournalFailed += ex => reported = ex;

        var x = s.Capture("X");

        Assert.Single(s.Inbox);
        Assert.Equal(x.Id, s.Inbox[0].Id);
        Assert.IsType<IOException>(reported);
    }

    [Fact]
    public void Timestamps_come_from_the_clock_and_are_kept_in_the_journal()
    {
        var (s, ops) = Recording();
        var x = s.Capture("X");
        s.NowSolo(x.Id);
        s.Done(x.Id);

        Assert.Equal(x.CreatedUtc, ops[0].At);
        Assert.Equal(s.History[0].CompletedUtc, ops[^1].At);
    }
}
