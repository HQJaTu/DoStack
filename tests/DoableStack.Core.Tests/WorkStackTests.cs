using DoableStack.Core;

namespace DoableStack.Core.Tests;

public class WorkStackTests
{
    private static (WorkStack s, WorkItem a, WorkItem b, WorkItem c, WorkItem d) Four()
    {
        var s = new WorkStack();
        return (s, s.Capture("A"), s.Capture("B"), s.Capture("C"), s.Capture("D"));
    }

    private static string Shape(WorkStack s) =>
        string.Join(" | ", s.Levels.Select(l => string.Join(",", l.Select(x => x.Title))));

    [Fact]
    public void Capture_lands_in_inbox_unprioritized_newest_first()
    {
        var s = new WorkStack();
        s.Capture("first"); s.Capture("second");
        Assert.Equal(new[] { "second", "first" }, s.Inbox.Select(x => x.Title));
        Assert.Empty(s.Levels);
        Assert.All(s.Inbox, x => Assert.Equal(WorkState.Inbox, x.State));
    }

    [Fact]
    public void NowSolo_pushes_and_keeps_old_now_group_intact_as_next()
    {
        var (s, a, b, c, _) = Four();
        s.NowSolo(a.Id); s.NowParallel(b.Id);          // #1 = A,B
        s.NowSolo(c.Id);                                // urgent C
        Assert.Equal("C | A,B", Shape(s));
        Assert.Equal(new[] { "A", "B" }, s.Next.Select(x => x.Title));
    }

    [Fact]
    public void Pop_whole_next_level_becomes_now_when_now_empties()
    {
        var (s, a, b, c, _) = Four();
        s.NowSolo(a.Id); s.NowParallel(b.Id); s.NowSolo(c.Id); // C | A,B
        Assert.True(s.Done(c.Id));
        Assert.Equal("A,B", Shape(s));
        Assert.Equal(new[] { "A", "B" }, s.Now.Select(x => x.Title));
        Assert.Single(s.History);
    }

    [Fact]
    public void Now_level_with_remaining_tasks_does_not_pull_up_next()
    {
        var (s, a, b, c, _) = Four();
        s.NowSolo(a.Id); s.NowParallel(b.Id); s.NextUp(c.Id); // A,B | C
        s.Done(a.Id);
        Assert.Equal("B | C", Shape(s));
    }

    [Fact]
    public void Hard_limit_of_three_refuses_fourth_parallel_task()
    {
        var (s, a, b, c, d) = Four();
        s.NowSolo(a.Id); s.NowParallel(b.Id); s.NowParallel(c.Id);
        Assert.Equal(PlaceResult.LevelFull, s.NowParallel(d.Id));
        Assert.Equal(3, s.Now.Count);
        Assert.Single(s.Inbox);                         // D untouched
        // the recommended action: solo, current three drop to #2 intact
        Assert.Equal(PlaceResult.Ok, s.NowSolo(d.Id));
        Assert.Equal("D | A,B,C", Shape(s));
    }

    [Fact]
    public void Join_next_is_tandem_with_existing_next_and_respects_limit()
    {
        var (s, a, b, c, d) = Four();
        s.NowSolo(a.Id); s.NextUp(b.Id); s.JoinNext(c.Id);
        Assert.Equal("A | B,C", Shape(s));
        s.JoinNext(d.Id);
        Assert.Equal("A | B,C,D", Shape(s));
        var e = s.Capture("E");
        Assert.Equal(PlaceResult.LevelFull, s.JoinNext(e.Id));
    }

    [Fact]
    public void NextUp_inserts_at_level_two_and_shifts_lower_levels()
    {
        var (s, a, b, c, _) = Four();
        s.NowSolo(a.Id); s.Bottom(b.Id);                // A | B
        s.NextUp(c.Id);                                 // A | C | B
        Assert.Equal("A | C | B", Shape(s));
    }

    [Fact]
    public void Move_alone_swaps_levels_and_group_member_splits_out()
    {
        var (s, a, b, c, _) = Four();
        s.NowSolo(a.Id); s.NextUp(b.Id); s.Bottom(c.Id); // A | B | C
        s.Move(c.Id, -1);
        Assert.Equal("A | C | B", Shape(s));

        var (s2, a2, b2, _, _) = Four();
        s2.NowSolo(a2.Id); s2.NowParallel(b2.Id);        // A,B
        s2.Move(b2.Id, +1);                              // leaves group, own level below
        Assert.Equal("A | B", Shape(s2));
    }

    [Fact]
    public void DoneLevel_completes_all_tandem_tasks_and_pops()
    {
        var (s, a, b, c, _) = Four();
        s.NowSolo(a.Id); s.NowParallel(b.Id); s.NextUp(c.Id);
        s.DoneLevel(0);
        Assert.Equal("C", Shape(s));
        Assert.Equal(2, s.History.Count);
    }

    [Fact]
    public void Wait_leaves_stack_and_frees_slot_and_can_be_replaced()
    {
        var (s, a, b, c, _) = Four();
        s.NowSolo(a.Id); s.NowParallel(b.Id); s.NowParallel(c.Id);
        Assert.True(s.Wait(b.Id, "Anna"));
        Assert.Equal(2, s.Now.Count);
        Assert.Equal("Anna", s.Waiting.Single().WaitingOn);
        Assert.Equal(PlaceResult.Ok, s.NowParallel(b.Id)); // resume: place again
        Assert.Empty(s.Waiting);
        Assert.Equal(3, s.Now.Count);
    }

    [Fact]
    public void Done_and_dropped_items_cannot_be_placed_again()
    {
        var (s, a, _, _, _) = Four();
        s.NowSolo(a.Id); s.Done(a.Id);
        Assert.Equal(PlaceResult.InvalidState, s.NowSolo(a.Id));
    }

    [Fact]
    public void Undo_restores_previous_state_including_pop()
    {
        var (s, a, b, c, _) = Four();
        s.NowSolo(a.Id); s.NowParallel(b.Id); s.NowSolo(c.Id); // C | A,B
        s.Done(c.Id);                                           // A,B
        Assert.True(s.Undo());
        Assert.Equal("C | A,B", Shape(s));
        Assert.Empty(s.History);
    }

    [Fact]
    public void Undo_is_capped_at_twenty_steps()
    {
        var s = new WorkStack();
        for (int i = 0; i < 30; i++) s.Capture($"t{i}");
        int undone = 0; while (s.Undo()) undone++;
        Assert.Equal(20, undone);
        Assert.Equal(10, s.Inbox.Count);
    }

    [Fact]
    public void Refused_operations_do_not_create_undo_steps()
    {
        var s2 = new WorkStack();
        var x = s2.Capture("x"); var y = s2.Capture("y"); var z = s2.Capture("z"); var w = s2.Capture("w");
        s2.NowSolo(x.Id); s2.NowParallel(y.Id); s2.NowParallel(z.Id);
        Assert.Equal(PlaceResult.LevelFull, s2.NowParallel(w.Id)); // refused
        Assert.True(s2.Undo());                  // undoes z's join, not a phantom step
        Assert.Equal("x,y", Shape(s2));
    }
}

public class PlaceBetweenTests
{
    private static (WorkStack S, WorkItem[] I) Stack(int levels)
    {
        var s = new WorkStack();
        var items = Enumerable.Range(0, levels).Select(i => s.Capture($"L{i}")).ToArray();
        for (int i = levels - 1; i >= 0; i--) s.NowSolo(items[i].Id); // L0 ends up at #1, L1 at #2, ...
        return (s, items);
    }

    private static string[] Titles(WorkStack s) => s.Levels.Select(l => string.Join("+", l.Select(x => x.Title))).ToArray();

    [Fact]
    public void An_inbox_item_dropped_between_levels_gets_its_own_level_there()
    {
        var (s, _) = Stack(2);
        var x = s.Capture("X");

        s.PlaceBetween(x.Id, 1); // between #1 and #2

        Assert.Equal(new[] { "L0", "X", "L1" }, Titles(s));
    }

    [Fact]
    public void Dropping_at_the_very_top_and_the_very_bottom_works()
    {
        var (s, _) = Stack(2);
        var top = s.Capture("TOP"); var bottom = s.Capture("BOTTOM");

        s.PlaceBetween(top.Id, 0);
        s.PlaceBetween(bottom.Id, s.Levels.Count);

        Assert.Equal(new[] { "TOP", "L0", "L1", "BOTTOM" }, Titles(s));
    }

    [Fact]
    public void A_task_alone_in_its_level_moved_down_lands_in_the_gap_the_user_saw()
    {
        var (s, i) = Stack(3); // L0, L1, L2

        s.PlaceBetween(i[0].Id, 3); // gap below L2

        Assert.Equal(new[] { "L1", "L2", "L0" }, Titles(s));
    }

    [Fact]
    public void A_task_alone_in_its_level_moved_up_lands_in_the_gap_the_user_saw()
    {
        var (s, i) = Stack(3);

        s.PlaceBetween(i[2].Id, 1); // gap between L0 and L1

        Assert.Equal(new[] { "L0", "L2", "L1" }, Titles(s));
    }

    [Fact]
    public void Dropping_a_lone_task_next_to_where_it_already_is_does_nothing_and_journals_nothing()
    {
        var (s, i) = Stack(3);
        var ops = new List<Op>();
        s.Journal += ops.Add;

        Assert.Equal(PlaceResult.Ok, s.PlaceBetween(i[1].Id, 1));
        Assert.Equal(PlaceResult.Ok, s.PlaceBetween(i[1].Id, 2));

        Assert.Empty(ops);
        Assert.Equal(new[] { "L0", "L1", "L2" }, Titles(s));
    }

    [Fact]
    public void A_task_in_a_group_dropped_below_its_group_becomes_its_own_level()
    {
        var (s, i) = Stack(1);
        var y = s.Capture("Y");
        s.NowParallel(y.Id); // #1 = L0 + Y

        s.PlaceBetween(y.Id, 1);

        Assert.Equal(new[] { "L0", "Y" }, Titles(s));
    }

    [Fact]
    public void Unknown_task_is_not_found()
    {
        Assert.Equal(PlaceResult.NotFound, new WorkStack().PlaceBetween(Guid.NewGuid(), 0));
    }
}
