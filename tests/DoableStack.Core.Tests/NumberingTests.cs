using DoableStack.Core;

namespace DoableStack.Core.Tests;

public class NumberingTests
{
    private static WorkStack Stack(int ceiling = 99)
    {
        var t = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        return new WorkStack { NumberCeiling = ceiling, Clock = () => t = t.AddMinutes(1) };
    }

    private static WorkStack Replayed(IEnumerable<Op> ops, int ceiling = 99) { var s = Stack(ceiling); s.Replay(ops); return s; }

    [Fact]
    public void Tasks_are_numbered_in_capture_order_from_one()
    {
        var s = Stack();
        Assert.Equal([1, 2, 3], new[] { s.Capture("a"), s.Capture("b"), s.Capture("c") }.Select(x => x.Number));
    }

    [Fact]
    public void A_new_task_does_not_take_the_number_of_one_just_finished()
    {
        var s = Stack();
        var a = s.Capture("a"); s.Done(a.Id);
        Assert.Equal(2, s.Capture("b").Number); // not 1: "your every task can not be #1"
    }

    [Fact]
    public void Numbers_wrap_after_the_ceiling_and_reuse_finished_ones()
    {
        var s = Stack(ceiling: 3);
        var a = s.Capture("a"); var b = s.Capture("b"); var c = s.Capture("c");
        s.Done(a.Id);
        Assert.Equal(1, s.Capture("d").Number);
    }

    [Fact]
    public void A_long_lived_task_keeps_its_number_and_is_skipped_on_wrap()
    {
        var s = Stack(ceiling: 3);
        var one = s.Capture("old"); var b = s.Capture("b"); var c = s.Capture("c");
        s.Done(b.Id);
        Assert.Equal(2, s.Capture("d").Number); // 1 is still live, so the wrap skips it
        Assert.Equal(1, one.Number);
    }

    [Fact]
    public void When_every_number_is_taken_a_longer_one_is_used()
    {
        var s = Stack(ceiling: 2);
        s.Capture("a"); s.Capture("b");
        Assert.Equal(3, s.Capture("c").Number);
        Assert.Equal(4, s.Capture("d").Number);
    }

    [Fact]
    public void Numbers_stay_when_a_task_moves_or_waits()
    {
        var s = Stack();
        var a = s.Capture("a"); var b = s.Capture("b");
        s.NowSolo(a.Id); s.Wait(b.Id, "Matti");
        Assert.Equal(1, a.Number); Assert.Equal(2, b.Number);
    }

    [Fact]
    public void FindLive_finds_live_tasks_only()
    {
        var s = Stack();
        var a = s.Capture("a"); var b = s.Capture("b"); s.Done(a.Id);
        Assert.Null(s.FindLive(1));
        Assert.Same(b, s.FindLive(2));
    }

    [Fact]
    public void Replaying_the_journal_gives_the_same_numbers()
    {
        var a = Stack(); var ops = new List<Op>(); a.Journal += ops.Add;
        var x = a.Capture("x"); var y = a.Capture("y"); a.Done(x.Id); var z = a.Capture("z");

        var b = Replayed(ops);
        Assert.Equal(new[] { y.Number, z.Number }, b.Inbox.Select(i => i.Number).OrderBy(n => n));
        Assert.Equal(a.Inbox.Select(i => (i.Id, i.Number)), b.Inbox.Select(i => (i.Id, i.Number)));
    }

    [Fact]
    public void Two_devices_that_claim_the_same_number_end_up_with_different_ones_everywhere()
    {
        // Both capture while offline, so both claim 1.
        var devA = Stack(); var opsA = new List<Op>(); devA.Journal += opsA.Add; devA.Capture("from A");
        var devB = Stack(); var opsB = new List<Op>(); devB.Journal += opsB.Add; devB.Capture("from B");
        Assert.Equal(1, opsA[0].Num); Assert.Equal(1, opsB[0].Num);

        // Merge order: A's op, then B's (the same order on every device).
        var merged = opsA.Concat(opsB).ToList();
        var seenByA = Replayed(merged); var seenByB = Replayed(merged);

        Assert.Equal(seenByA.Inbox.Select(i => (i.Title, i.Number)).OrderBy(t => t.Title).ToList(),
                     seenByB.Inbox.Select(i => (i.Title, i.Number)).OrderBy(t => t.Title).ToList());
        Assert.Equal(1, seenByA.Inbox.Single(i => i.Title == "from A").Number); // earlier keeps its claim
        Assert.Equal(2, seenByA.Inbox.Single(i => i.Title == "from B").Number); // later is bumped
    }

    [Fact]
    public void Clashing_claims_always_resolve_to_unique_numbers()
    {
        var a = Stack(); var oa = new List<Op>(); a.Journal += oa.Add; a.Capture("A");
        var b = Stack(); var ob = new List<Op>(); b.Journal += ob.Add; b.Capture("B");
        var c = Stack(); var oc = new List<Op>(); c.Journal += oc.Add; c.Capture("x"); c.Capture("C"); // claims 2

        var s = Replayed(oa.Concat(ob).Concat(oc.Skip(1)).ToList()); // C's claim 2 arrives after B was bumped to 2
        var numbers = s.Inbox.Select(i => i.Number).ToList();
        Assert.Equal(numbers.Distinct().Count(), numbers.Count); // always unique
    }

    [Fact]
    public void Old_log_entries_without_a_number_are_numbered_on_replay()
    {
        var t = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        var ops = new[]
        {
            new Op(OpTypes.Capture, t, Guid.NewGuid(), "old 1"),
            new Op(OpTypes.Capture, t.AddMinutes(1), Guid.NewGuid(), "old 2"),
        };
        Assert.Equal([1, 2], Replayed(ops).Inbox.Select(i => i.Number).OrderBy(n => n));
    }

    [Fact]
    public void Undoing_a_done_gets_its_old_number_back_when_nobody_took_it()
    {
        var s = Stack(ceiling: 3);
        var a = s.Capture("a"); s.Done(a.Id); s.Undo();
        Assert.Equal(1, a.Number);
    }

    [Fact]
    public void A_restore_that_meets_a_reused_number_gives_the_restored_task_a_new_one()
    {
        // Merged history: a, b, c are captured (1, 2, 3); a is done; another device captures d, which wraps onto the
        // freed 1; then a's done is undone (from the first device). Two live tasks would both be 1.
        var t = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid();
        var ops = new[]
        {
            new Op(OpTypes.Capture, t.AddMinutes(1), a, "a", Num: 1),
            new Op(OpTypes.Capture, t.AddMinutes(2), b, "b", Num: 2),
            new Op(OpTypes.Capture, t.AddMinutes(3), c, "c", Num: 3),
            new Op(OpTypes.Done, t.AddMinutes(4), a),
            new Op(OpTypes.Capture, t.AddMinutes(5), d, "d", Num: 1),
            new Op(OpTypes.Restore, t.AddMinutes(6), Entries: [new RestoreEntry(a, State: WorkState.Inbox)]),
        };

        var s = Replayed(ops, ceiling: 3);

        var live = s.Inbox.Select(i => i.Number).ToList();
        Assert.Equal(4, live.Count); Assert.Equal(live.Count, live.Distinct().Count());
        Assert.Equal(1, s.Inbox.Single(i => i.Id == d).Number); // the task that was there keeps its number
        Assert.NotEqual(1, s.Inbox.Single(i => i.Id == a).Number);
    }

    [Fact]
    public void Export_and_load_keep_the_counter()
    {
        var s = Stack(); s.Capture("a"); s.Capture("b");
        var t = Stack(); t.Load(s.Export());
        Assert.Equal(3, t.Capture("c").Number);
    }

    [Fact]
    public void The_claim_survives_the_json_round_trip_of_the_op()
    {
        var s = Stack(); var ops = new List<Op>(); s.Journal += ops.Add; s.Capture("a");
        var json = System.Text.Json.JsonSerializer.Serialize(ops[0]);
        Assert.Equal(1, System.Text.Json.JsonSerializer.Deserialize<Op>(json)!.Num);
    }
}
