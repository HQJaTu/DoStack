using DoableStack.Core;

namespace DoableStack.Core.Tests;

public class AppendNoteTests
{
    private static (WorkStack Stack, List<Op> Ops) Recording()
    {
        var t = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        var s = new WorkStack { Clock = () => t = t.AddMinutes(1) };
        var ops = new List<Op>();
        s.Journal += ops.Add;
        return (s, ops);
    }

    [Fact]
    public void A_note_is_added_after_the_existing_notes()
    {
        var (s, _) = Recording();
        var x = s.Capture("task", notes: "first");
        Assert.True(s.AppendNote(x.Id, "  second  "));
        Assert.Equal("first\nsecond", x.Notes);
    }

    [Fact]
    public void The_first_note_does_not_start_with_a_blank_line()
    {
        var (s, _) = Recording();
        var x = s.Capture("task");
        s.AppendNote(x.Id, "only");
        Assert.Equal("only", x.Notes);
    }

    [Fact]
    public void Refused_notes_change_nothing_and_journal_nothing()
    {
        var (s, ops) = Recording();
        var x = s.Capture("task"); var done = s.Capture("old"); s.Done(done.Id);
        int before = ops.Count;

        Assert.False(s.AppendNote(x.Id, "   "));
        Assert.False(s.AppendNote(Guid.NewGuid(), "text"));
        Assert.False(s.AppendNote(done.Id, "too late"));
        Assert.False(s.AppendNote(x.Id, new string('x', WorkStack.MaxNotesLength + 1)));

        Assert.Equal(before, ops.Count);
        Assert.Equal("", x.Notes);
    }

    [Fact]
    public void Undo_removes_the_note_again()
    {
        var (s, _) = Recording();
        var x = s.Capture("task", notes: "first");
        s.AppendNote(x.Id, "second");
        s.Undo();
        Assert.Equal("first", x.Notes);
    }

    [Fact]
    public void Undo_removes_only_its_own_text_when_another_note_came_after()
    {
        // Another device appended "theirs" after our note; undoing ours must keep it.
        var t = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        var id = Guid.NewGuid();
        var ops = new[]
        {
            new Op(OpTypes.Capture, t, id, "task"),
            new Op(OpTypes.AppendNote, t.AddMinutes(1), id, Notes: "ours"),
            new Op(OpTypes.AppendNote, t.AddMinutes(2), id, Notes: "theirs"),
            new Op(OpTypes.Restore, t.AddMinutes(3), Entries: [new RestoreEntry(id, UnappendNotes: "ours")]),
        };
        var s = new WorkStack(); s.Replay(ops);
        Assert.Equal("theirs", s.Inbox.Single().Notes);
    }

    [Theory]
    [InlineData("a\nb\nc", "b", "a\nc")]
    [InlineData("a\nb", "b", "a")]
    [InlineData("a\nb", "a", "b")]
    [InlineData("a", "a", "")]
    [InlineData("ab\nb", "b", "ab")]      // only a whole block counts, and the latest one
    [InlineData("a\nb", "zzz", "a\nb")]  // already gone: leave the notes alone
    public void Undo_takes_out_the_right_block(string notes, string appended, string expected)
    {
        var id = Guid.NewGuid(); var t = DateTime.UtcNow;
        var s = new WorkStack();
        s.Replay([new Op(OpTypes.Capture, t, id, "task", Notes: notes),
                  new Op(OpTypes.Restore, t.AddMinutes(1), Entries: [new RestoreEntry(id, UnappendNotes: appended)])]);
        Assert.Equal(expected, s.Inbox.Single().Notes);
    }

    [Fact]
    public void Two_devices_appending_at_once_both_keep_their_note()
    {
        var t = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        var id = Guid.NewGuid();
        var s = new WorkStack();
        s.Replay([new Op(OpTypes.Capture, t, id, "task"),
                  new Op(OpTypes.AppendNote, t.AddMinutes(1), id, Notes: "from A"),
                  new Op(OpTypes.AppendNote, t.AddMinutes(1), id, Notes: "from B")]);
        Assert.Equal("from A\nfrom B", s.Inbox.Single().Notes);
    }

    [Fact]
    public void Replay_reproduces_the_notes()
    {
        var (a, ops) = Recording();
        var x = a.Capture("task"); a.AppendNote(x.Id, "one"); a.AppendNote(x.Id, "two");
        var b = new WorkStack(); b.Replay(ops);
        Assert.Equal("one\ntwo", b.Inbox.Single().Notes);
    }
}

public class ActorTests
{
    private static (WorkStack Stack, List<Op> Ops) Recording()
    {
        var s = new WorkStack(); var ops = new List<Op>(); s.Journal += ops.Add; return (s, ops);
    }

    [Fact]
    public void Ops_carry_nobody_by_default()
    {
        var (s, ops) = Recording();
        s.Capture("x");
        Assert.Null(ops[0].By); Assert.Null(ops[0].Instructed);
    }

    [Fact]
    public void While_an_actor_is_set_every_op_records_it()
    {
        var (s, ops) = Recording();
        var x = s.Capture("x");
        s.Actor = new OpActor("claude_code", Instructed: true);
        s.Done(x.Id);
        s.Actor = null;
        s.Capture("y");

        Assert.Equal("claude_code", ops[1].By); Assert.True(ops[1].Instructed);
        Assert.Null(ops[2].By);
    }

    [Fact]
    public void The_actor_does_not_change_what_happens()
    {
        var (a, _) = Recording(); var (b, _) = Recording();
        var xa = a.Capture("x"); var xb = b.Capture("x");
        a.Actor = new OpActor("claude_code", true);
        a.Done(xa.Id); b.Done(xb.Id);
        Assert.Equal(b.History.Count, a.History.Count);
    }
}
