namespace DoableStack.Core.Tests;

/// <summary>What must hold so that several devices replaying merged logs agree (SPEC §6.2).</summary>
public class MergeSemanticsTests
{
    private static readonly DateTime T0 = new(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc);

    private static WorkStack Fresh(out List<Op> ops, int startMinute = 0)
    {
        var t = T0.AddMinutes(startMinute);
        var s = new WorkStack { Clock = () => t = t.AddSeconds(1) };
        var list = new List<Op>();
        s.Journal += list.Add;
        ops = list;
        return s;
    }

    private static string[] Titles(WorkStack s) => s.Levels.Select(l => string.Join("+", l.Select(x => x.Title))).ToArray();
    private static string[] Titles(IEnumerable<WorkItem> items) => items.Select(x => x.Title).ToArray();

    private static string Dump(WorkStack s)
    {
        string One(WorkItem x) => $"{x.Id:N}|{x.Title}|{x.State}|{x.WaitingOn}|{x.CreatedUtc:O}|{x.CompletedUtc:O}|{x.WaitingSinceUtc:O}";
        return string.Join("\n", new[]
        {
            "I:" + string.Join(";", s.Inbox.Select(One)),
            "L:" + string.Join(" / ", s.Levels.Select(l => string.Join(";", l.Select(One)))),
            "W:" + string.Join(";", s.Waiting.Select(One)),
            "H:" + string.Join(";", s.History.Select(One)),
        });
    }

    // ---- ops refer to tasks, not positions ----

    [Fact]
    public void A_join_means_the_level_of_the_task_the_user_saw_even_if_other_ops_came_in_between()
    {
        // Device A: stack is [P, Q]; the user drags X onto Q's level (Join level index 1 on A's screen).
        var a = Fresh(out var opsA);
        var p = a.Capture("P"); var q = a.Capture("Q"); var x = a.Capture("X");
        a.NowSolo(q.Id); a.NowSolo(p.Id);                    // stack: P / Q
        opsA.Clear();
        a.Join(x.Id, 1);                                      // join Q's level
        var join = opsA.Single();

        // Device B, merged into a different order: R was pushed on top of everything first.
        var b = Fresh(out _);
        foreach (var op in ReplayBase(p, q, x)) b.Apply(op);
        var r = b.Capture("R");
        b.NowSolo(r.Id);                                      // stack is now R / P / Q: "index 1" would now be P
        b.Apply(join);

        Assert.Equal(new[] { "R", "P", "Q+X" }, Titles(b));  // X joined Q's level, as the user intended
    }

    private static IEnumerable<Op> ReplayBase(WorkItem p, WorkItem q, WorkItem x)
    {
        var at = T0;
        yield return new Op(OpTypes.Capture, at, p.Id, "P");
        yield return new Op(OpTypes.Capture, at.AddSeconds(1), q.Id, "Q");
        yield return new Op(OpTypes.Capture, at.AddSeconds(2), x.Id, "X");
        yield return new Op(OpTypes.NowSolo, at.AddSeconds(3), q.Id);
        yield return new Op(OpTypes.NowSolo, at.AddSeconds(4), p.Id);
    }

    [Fact]
    public void Dropping_between_levels_is_anchored_to_a_task_and_survives_interleaving()
    {
        var a = Fresh(out var opsA);
        var p = a.Capture("P"); var q = a.Capture("Q"); var x = a.Capture("X");
        a.NowSolo(q.Id); a.NowSolo(p.Id);                     // P / Q
        opsA.Clear();
        a.PlaceBetween(x.Id, 1);                               // between P and Q
        Assert.Equal(new[] { "P", "X", "Q" }, Titles(a));

        var b = Fresh(out _);
        foreach (var op in ReplayBase(p, q, x)) b.Apply(op);
        var r = b.Capture("R"); b.NowSolo(r.Id);               // R / P / Q
        b.Apply(opsA.Single());

        Assert.Equal(new[] { "R", "P", "X", "Q" }, Titles(b));
    }

    [Fact]
    public void Done_level_finishes_the_level_the_user_saw_not_whatever_is_at_that_index_now()
    {
        var a = Fresh(out var opsA);
        var p = a.Capture("P"); var q = a.Capture("Q"); var x = a.Capture("X");
        a.NowSolo(q.Id); a.NowSolo(p.Id);
        opsA.Clear();
        a.DoneLevel(1);                                        // Q's level
        var done = opsA.Single();

        var b = Fresh(out _);
        foreach (var op in ReplayBase(p, q, x)) b.Apply(op);
        var r = b.Capture("R"); b.NowSolo(r.Id);
        b.Apply(done);

        Assert.Equal(new[] { "R", "P" }, Titles(b));
        Assert.Equal(new[] { "Q" }, Titles(b.History));
    }

    // ---- two devices filling the same level ----

    [Fact]
    public void When_two_devices_fill_the_same_level_the_later_task_gets_its_own_level_below_not_lost()
    {
        var s = new WorkStack();
        var t = new[] { "A", "B", "C", "D" }.Select(n => s.Capture(n)).ToArray();
        s.NowSolo(t[0].Id); s.NowParallel(t[1].Id); s.NowParallel(t[2].Id); // #1 = A+B+C, full

        // D's "join #1" arrives from another device after #1 was already filled there.
        var replay = new WorkStack();
        replay.Replay(new[]
        {
            new Op(OpTypes.Capture, T0, t[0].Id, "A"), new Op(OpTypes.Capture, T0.AddSeconds(1), t[1].Id, "B"),
            new Op(OpTypes.Capture, T0.AddSeconds(2), t[2].Id, "C"), new Op(OpTypes.Capture, T0.AddSeconds(3), t[3].Id, "D"),
            new Op(OpTypes.NowSolo, T0.AddSeconds(4), t[0].Id), new Op(OpTypes.JoinNow, T0.AddSeconds(5), t[1].Id),
            new Op(OpTypes.JoinNow, T0.AddSeconds(6), t[2].Id), new Op(OpTypes.JoinNow, T0.AddSeconds(7), t[3].Id),
        });

        Assert.Equal(new[] { "A+B+C", "D" }, Titles(replay));
        Assert.All(replay.Levels, l => Assert.InRange(l.Count, 1, WorkStack.MaxPerLevel));
    }

    // ---- undo as a restore op ----

    [Fact]
    public void Undoing_a_capture_removes_it_and_replays_the_same_on_another_device()
    {
        var a = Fresh(out var ops);
        a.Capture("keep"); a.Capture("oops");
        a.Undo();

        var b = new WorkStack(); b.Replay(ops);

        Assert.Equal(new[] { "keep" }, Titles(a.Inbox));
        Assert.Equal(Dump(a), Dump(b));
    }

    [Fact]
    public void Undo_restores_each_kind_of_change_exactly()
    {
        var a = Fresh(out var ops);
        var x = a.Capture("X"); var y = a.Capture("Y"); var z = a.Capture("Z");
        a.NowSolo(x.Id); a.NowParallel(y.Id); a.NextUp(z.Id);   // X+Y / Z
        var before = Dump(a);

        a.Done(x.Id); a.Undo();
        Assert.Equal(before, Dump(a));

        a.Wait(y.Id, "Anna"); a.Undo();
        Assert.Equal(before, Dump(a));

        a.Move(z.Id, -1); a.Undo();
        Assert.Equal(before, Dump(a));

        a.DoneLevel(0); a.Undo();
        Assert.Equal(before, Dump(a));

        a.NowSolo(z.Id); a.Undo();
        Assert.Equal(before, Dump(a));

        var b = new WorkStack(); b.Replay(ops);
        Assert.Equal(before, Dump(b));
    }

    [Fact]
    public void Undo_only_touches_the_tasks_of_the_undone_action_not_changes_made_elsewhere_meanwhile()
    {
        var a = Fresh(out _);
        var x = a.Capture("X"); var y = a.Capture("Y");
        a.NowSolo(x.Id);                                        // the action we will undo
        // Meanwhile another device's op arrives: Y is done.
        a.Apply(new Op(OpTypes.Done, T0.AddHours(1), y.Id));

        a.Undo();                                               // undoes only X's move to Now

        Assert.Equal(new[] { "X" }, Titles(a.Inbox));
        Assert.Equal(new[] { "Y" }, Titles(a.History));
    }

    [Fact]
    public void Undo_history_survives_a_rebuild_from_the_merged_log()
    {
        var a = Fresh(out var ops);
        var x = a.Capture("X");
        a.NowSolo(x.Id);

        a.Rebuild(ops);                                         // remote ops arrived "in the past": everything is rebuilt
        Assert.True(a.CanUndo);
        a.Undo();

        Assert.Equal(new[] { "X" }, Titles(a.Inbox));
    }

    // ---- idempotence and determinism ----

    [Fact]
    public void The_same_capture_seen_twice_creates_one_task()
    {
        var s = new WorkStack();
        var op = new Op(OpTypes.Capture, T0, Guid.NewGuid(), "X");

        s.Apply(op); s.Apply(op);

        Assert.Single(s.Inbox);
    }

    [Fact]
    public void Inbox_waiting_and_history_order_does_not_depend_on_the_order_ops_were_applied_in()
    {
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var caps = ids.Select((id, i) => new Op(OpTypes.Capture, T0.AddMinutes(i), id, $"T{i}")).ToList();

        var inOrder = new WorkStack(); inOrder.Replay(caps);
        var shuffled = new WorkStack(); shuffled.Replay(new[] { caps[2], caps[0], caps[3], caps[1] });

        Assert.Equal(new[] { "T3", "T2", "T1", "T0" }, Titles(inOrder.Inbox));
        Assert.Equal(Titles(inOrder.Inbox), Titles(shuffled.Inbox));
    }

    // ---- logs written before format 2 ----

    [Fact]
    public void Positional_ops_from_format_1_logs_still_replay()
    {
        var x = Guid.NewGuid(); var y = Guid.NewGuid();
        var s = new WorkStack();
        s.Replay(new[]
        {
            new Op(OpTypes.Capture, T0, x, "X"), new Op(OpTypes.Capture, T0.AddSeconds(1), y, "Y"),
            new Op(OpTypes.NowSolo, T0.AddSeconds(2), x),
            new Op(OpTypes.LegacyJoin, T0.AddSeconds(3), y, Index: 0),
            new Op(OpTypes.LegacyUndo, T0.AddSeconds(4)), // cannot be reproduced; ignored
        });

        Assert.Equal(new[] { "X+Y" }, Titles(s));
    }
}

public class HybridClockTests
{
    private static readonly DateTime T = new(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Stamps_strictly_increase_even_when_the_wall_clock_stands_still_or_goes_back()
    {
        var now = T;
        var c = new HybridClock(() => now);
        var a = c.Next(); var b = c.Next();
        now = T.AddSeconds(-30); // clock stepped back
        var d = c.Next();

        Assert.True(a < b);
        Assert.True(b < d);
    }

    [Fact]
    public void After_seeing_a_remote_stamp_from_the_future_local_stamps_sort_after_it()
    {
        var c = new HybridClock(() => T);
        var remote = new Hlc(Hlc.FromTime(T.AddHours(2)).Ms, 5); // the other machine's clock runs 2 h ahead

        c.Observe(remote);

        Assert.True(c.Next() > remote);
    }

    [Fact]
    public void Text_form_round_trips_and_string_order_equals_time_order()
    {
        var small = new Hlc(1000, 2); var big = new Hlc(1000, 11); var later = new Hlc(2000, 0);

        Assert.True(Hlc.TryParse(big.ToString(), out var back));
        Assert.Equal(big, back);
        Assert.True(string.CompareOrdinal(small.ToString(), big.ToString()) < 0);
        Assert.True(string.CompareOrdinal(big.ToString(), later.ToString()) < 0);
        Assert.False(Hlc.TryParse("garbage", out _));
    }
}
