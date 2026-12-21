using DoableStack.Infrastructure.Agent;

namespace DoableStack.Infrastructure.Tests;

public class AddRequestTests
{
    [Fact]
    public void Title_is_one_trimmed_line()
    {
        var (r, error) = new AddRequest("  Fix\n the   flaky\ttest ").Check();
        Assert.Null(error);
        Assert.Equal("Fix the flaky test", r!.Title);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n ")]
    public void Empty_title_is_refused(string title) => Assert.NotNull(new AddRequest(title).Check().Error);

    [Fact]
    public void Oversized_fields_are_refused()
    {
        Assert.NotNull(new AddRequest(new string('x', AddRequest.MaxTitle + 1)).Check().Error);
        Assert.NotNull(new AddRequest("t", new string('x', AddRequest.MaxNotes + 1)).Check().Error);
        Assert.NotNull(new AddRequest("t", null, new string('x', AddRequest.MaxSource + 1)).Check().Error);
    }

    [Fact]
    public void Blank_notes_and_source_become_null()
    {
        var r = new AddRequest("t", "  ", "\n").Check().Request!;
        Assert.Null(r.Notes); Assert.Null(r.Source);
    }
}

public class AddArgsTests
{
    private static (AddRequest? R, string? E) Parse(string stdin, params string[] args) => AddArgs.Parse(args, () => stdin);

    [Fact]
    public void Words_make_the_title() => Assert.Equal("Need to fix SQL", Parse("", "Need", "to", "fix", "SQL").R!.Title);

    [Fact]
    public void Options_are_read_and_not_part_of_the_title()
    {
        var r = Parse("", "--source", "repo@main", "--notes", "why", "--link", "https://x.io/a", "Fix", "it").R!;
        Assert.Equal("Fix it", r.Title); Assert.Equal("repo@main", r.Source); Assert.Equal("why", r.Notes); Assert.Equal("https://x.io/a", r.Link);
    }

    [Fact]
    public void Stdin_first_line_is_title_and_the_rest_is_notes()
    {
        var r = Parse("Flaky test\r\nSeen in VaultClientTests line 40.\r\nRetry hides it.\r\n", "--stdin").R!;
        Assert.Equal("Flaky test", r.Title);
        Assert.Equal("Seen in VaultClientTests line 40.\nRetry hides it.", r.Notes);
    }

    [Fact]
    public void Later_flag_marks_the_task_and_is_not_part_of_the_title()
    {
        var r = Parse("", "--later", "Look", "at", "it").R!;
        Assert.True(r.Later); Assert.Equal("Look at it", r.Title);
        Assert.False(Parse("", "Look").R!.Later);
    }

    [Fact]
    public void Missing_title_and_dangling_option_are_errors()
    {
        Assert.NotNull(Parse("").E);
        Assert.NotNull(Parse("", "--notes").E);
    }
}

public class SpoolTests
{
    [Fact]
    public void Drain_adds_oldest_first_then_empties_the_folder()
    {
        using var dir = new TempDir();
        var spool = new Spool(dir.Sub("spool"));
        spool.Write(new AddRequest("first")); spool.Write(new AddRequest("second"));
        var seen = new List<string>();

        Assert.Equal(2, spool.Drain(r => { seen.Add(r.Title); return true; }));
        Assert.Equal(["first", "second"], seen);
        Assert.Equal(0, spool.Drain(_ => true));
    }

    [Fact]
    public void A_refused_task_stays_for_the_next_start()
    {
        using var dir = new TempDir();
        var spool = new Spool(dir.Sub("spool"));
        spool.Write(new AddRequest("keep me"));

        Assert.Equal(0, spool.Drain(_ => false));
        Assert.Equal(1, spool.Drain(_ => true));
    }

    [Fact]
    public void An_unreadable_file_is_set_aside_without_blocking_the_rest()
    {
        using var dir = new TempDir();
        var folder = dir.Sub("spool");
        var spool = new Spool(folder);
        spool.Write(new AddRequest("good"));
        File.WriteAllText(Path.Combine(folder, "0-broken.json"), "{ not json");

        Assert.Equal(1, spool.Drain(_ => true));
        Assert.True(File.Exists(Path.Combine(folder, "0-broken.json.bad")));
    }

    [Fact]
    public void Missing_folder_is_an_empty_spool() => Assert.Equal(0, new Spool(Path.Combine(Path.GetTempPath(), "ds-nope-" + Guid.NewGuid())).Drain(_ => true));
}

public class AgentPipeTests
{
    private static string NewName() => "DoableStack.Test." + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task A_request_reaches_the_handler_and_the_reply_comes_back()
    {
        var name = NewName();
        AddRequest? got = null;
        using var server = new AgentPipeServer(r => { got = r.Add; return new AgentReply(true); }, name);

        var reply = await AgentPipe.TrySendAsync(AgentRequest.ForAdd(new AddRequest("  Hello  world ", "n", "src")), name, connectTimeoutMs: 3000);

        Assert.True(reply!.Ok);
        Assert.Equal("Hello world", got!.Title); // cleaned by the server before the handler sees it
        Assert.Equal("n", got.Notes); Assert.Equal("src", got.Source);
    }

    [Fact]
    public async Task An_invalid_request_is_refused_and_never_reaches_the_handler()
    {
        var name = NewName(); int calls = 0;
        using var server = new AgentPipeServer(_ => { calls++; return new AgentReply(true); }, name);

        var reply = await AgentPipe.TrySendAsync(AgentRequest.ForAdd(new AddRequest("   ")), name, connectTimeoutMs: 3000);

        Assert.False(reply!.Ok); Assert.NotNull(reply.Error); Assert.Equal(0, calls);
    }

    [Fact]
    public async Task A_handler_that_throws_gives_an_error_reply_and_the_server_keeps_serving()
    {
        var name = NewName(); int n = 0;
        using var server = new AgentPipeServer(_ => n++ == 0 ? throw new InvalidOperationException("boom") : new AgentReply(true), name);

        var first = await AgentPipe.TrySendAsync(AgentRequest.ForAdd(new AddRequest("a")), name, connectTimeoutMs: 3000);
        var second = await AgentPipe.TrySendAsync(AgentRequest.ForAdd(new AddRequest("b")), name, connectTimeoutMs: 3000);

        Assert.False(first!.Ok); Assert.Equal("boom", first.Error);
        Assert.True(second!.Ok);
    }

    [Fact]
    public async Task Nobody_listening_gives_null_so_the_caller_can_spool()
        => Assert.Null(await AgentPipe.TrySendAsync(AgentRequest.ForAdd(new AddRequest("x")), NewName(), connectTimeoutMs: 100));
}

public class AgentViewTests
{
    private static string NewName() => "DoableStack.Test." + Guid.NewGuid().ToString("N");

    private static DoableStack.Core.WorkStack Sample()
    {
        var t = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        var s = new DoableStack.Core.WorkStack { Clock = () => t = t.AddMinutes(1) };
        var a = s.Capture("Fix retry test", "claude_code: repo @ main", "https://m-files.atlassian.net/browse/CPE-1", "Line 40.\nSeen twice.");
        var b = s.Capture("Review PR");
        var c = s.Capture("Update docs");
        var d = s.Capture("Wait for Matti");
        s.Capture("Look at flaky query", lowPriority: true);
        s.Capture("Unsorted idea");
        s.NowSolo(a.Id); s.NowParallel(b.Id); s.NextUp(c.Id); s.Wait(d.Id, "Matti");
        return s;
    }

    [Fact]
    public void Now_lists_only_the_first_level_with_notes_source_and_link()
    {
        var text = QueueReport.Render(Sample(), QueueScope.Now);

        Assert.Contains("#1 NOW  (2 tasks of equal priority", text);
        Assert.Contains("- [T1] Fix retry test", text);
        Assert.Contains("source: claude_code: repo @ main", text);
        Assert.Contains("link: https://m-files.atlassian.net/browse/CPE-1", text);
        Assert.Contains("      Line 40.", text);
        Assert.Contains("- [T2] Review PR", text);
        Assert.DoesNotContain("Update docs", text);
        Assert.DoesNotContain("INBOX", text);
    }

    [Fact]
    public void Next_adds_the_second_level() => Assert.Contains("#2 NEXT", QueueReport.Render(Sample(), QueueScope.Next));

    [Fact]
    public void Stack_adds_waiting_and_inbox_and_flags_low_priority()
    {
        var text = QueueReport.Render(Sample(), QueueScope.Stack);

        Assert.Contains("WAITING (1)", text);
        Assert.Contains("- [T4] Wait for Matti (waiting on Matti)", text);
        Assert.Contains("INBOX (2, not yet prioritised)", text);
        Assert.Contains("- [T5] Look at flaky query  [low priority]", text);
    }

    [Fact]
    public void Empty_queue_says_so() =>
        Assert.StartsWith("Nothing is in the stack", QueueReport.Render(new DoableStack.Core.WorkStack(), QueueScope.Now));

    [Fact]
    public void A_long_inbox_is_cut_short()
    {
        var s = new DoableStack.Core.WorkStack();
        for (int i = 0; i < 20; i++) s.Capture($"item {i}");
        Assert.Contains("… and 5 more", QueueReport.Render(s, QueueScope.Stack));
    }

    [Fact]
    public async Task A_view_request_gets_the_rendered_text_and_never_reaches_add()
    {
        var name = NewName(); QueueScope? seen = null;
        using var server = new AgentPipeServer(r => { seen = Enum.Parse<QueueScope>(r.Scope!); return new AgentReply(true, Text: "THE QUEUE"); }, name);

        var reply = await AgentPipe.TrySendAsync(AgentRequest.ForView(QueueScope.Next), name, connectTimeoutMs: 3000);

        Assert.Equal("THE QUEUE", reply!.Text); Assert.Equal(QueueScope.Next, seen);
    }

    [Fact]
    public async Task An_unknown_operation_or_scope_is_refused()
    {
        var name = NewName(); int calls = 0;
        using var server = new AgentPipeServer(_ => { calls++; return new AgentReply(true); }, name);

        var bad1 = await AgentPipe.TrySendAsync(new AgentRequest("drop-everything"), name, connectTimeoutMs: 3000);
        var bad2 = await AgentPipe.TrySendAsync(new AgentRequest(AgentRequest.OpView, null, "Everything"), name, connectTimeoutMs: 3000);

        Assert.False(bad1!.Ok); Assert.False(bad2!.Ok); Assert.Equal(0, calls);
    }
}

public class WriteCommandTests
{
    private static DoableStack.Core.WorkStack Sample(out List<DoableStack.Core.Op> ops)
    {
        var t = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        var s = new DoableStack.Core.WorkStack { Clock = () => t = t.AddMinutes(1) };
        var list = new List<DoableStack.Core.Op>(); s.Journal += list.Add; ops = list;
        s.Capture("Research Traefik failure");   // T1
        s.Capture("Review PR for Abhishek");     // T2
        return s;
    }

    private static AgentReply Run(DoableStack.Core.WorkStack s, string verb, params string[] args)
    {
        var (req, error) = WriteArgs.Parse(verb, args, () => "");
        Assert.True(req is not null, error);
        return AgentActions.Handle(s, req!);
    }

    [Fact]
    public void Done_finishes_the_task_with_that_number_and_says_which()
    {
        var s = Sample(out _);
        var reply = Run(s, "done", "T2");
        Assert.True(reply.Ok);
        Assert.Contains("T2 \"Review PR for Abhishek\"", reply.Text);
        Assert.Single(s.Inbox); Assert.Single(s.History);
    }

    [Fact]
    public void Wait_records_on_whom()
    {
        var s = Sample(out _);
        var reply = Run(s, "wait", "1", "Matti", "and", "Teppo");
        Assert.True(reply.Ok);
        Assert.Equal("Matti and Teppo", s.Waiting.Single().WaitingOn);
    }

    [Fact]
    public void Note_is_appended()
    {
        var s = Sample(out _);
        Assert.True(Run(s, "note", "t1", "Seen", "in", "Traefik", "v3").Ok);
        Assert.Equal("Seen in Traefik v3", s.FindLive(1)!.Notes);
    }

    [Fact]
    public void An_unknown_or_finished_number_is_refused_and_changes_nothing()
    {
        var s = Sample(out var ops);
        Run(s, "done", "1"); int count = ops.Count;

        var reply = Run(s, "done", "1");   // already done
        var other = Run(s, "done", "42");  // never existed

        Assert.False(reply.Ok); Assert.False(other.Ok);
        Assert.Equal(count, ops.Count);
    }

    [Fact]
    public void A_reused_number_is_caught_by_the_expected_word()
    {
        var s = Sample(out var ops);
        int count = ops.Count;

        var wrong = Run(s, "done", "T2", "--expect", "Traefik"); // T2 is the PR review now

        Assert.False(wrong.Ok); Assert.Contains("Nothing was changed", wrong.Error);
        Assert.Equal(count, ops.Count);

        var right = Run(s, "done", "T2", "--expect", "abhishek"); // not case sensitive
        Assert.True(right.Ok);
        Assert.Equal(count + 1, ops.Count);
    }

    [Fact]
    public void The_log_says_it_was_claude_code_and_whether_the_user_asked()
    {
        var s = Sample(out var ops);
        Run(s, "note", "1", "context", "--by-user");
        Run(s, "note", "2", "more context");

        var notes = ops.Where(o => o.Type == DoableStack.Core.OpTypes.AppendNote).ToList();
        Assert.All(notes, o => Assert.Equal("claude_code", o.By));
        Assert.True(notes[0].Instructed); Assert.False(notes[1].Instructed);
        Assert.Null(s.Actor); // not left set for the user's own actions
    }

    [Fact]
    public void A_user_can_undo_what_claude_did()
    {
        var s = Sample(out _);
        Run(s, "done", "1"); Run(s, "note", "2", "x");
        s.Undo(); s.Undo();
        Assert.Equal(2, s.Inbox.Count); Assert.Equal("", s.FindLive(2)!.Notes);
    }

    [Fact]
    public void Add_and_view_still_work_through_the_same_door()
    {
        var s = Sample(out _);
        var add = AgentActions.Handle(s, AgentRequest.ForAdd(new AddRequest("From Claude")));
        Assert.Equal("T3", add.Text);
        Assert.Contains("T3", AgentActions.Handle(s, AgentRequest.ForView(QueueScope.Stack)).Text);
    }
}

public class WriteArgsTests
{
    private static (AgentRequest? R, string? E) Parse(string verb, string stdin, params string[] args) => WriteArgs.Parse(verb, args, () => stdin);

    [Theory]
    [InlineData("17", 17)] [InlineData("T17", 17)] [InlineData("t5", 5)]
    public void Task_numbers_are_read_with_or_without_the_T(string text, int expected)
    {
        Assert.True(TaskRef.TryParse(text, out var n)); Assert.Equal(expected, n);
    }

    [Theory]
    [InlineData("")] [InlineData("T")] [InlineData("0")] [InlineData("-3")] [InlineData("1x")] [InlineData("123456")] [InlineData("T17a")] [InlineData(null)]
    public void Anything_else_is_not_a_task_number(string? text) => Assert.False(TaskRef.TryParse(text, out _));

    [Fact]
    public void Options_are_not_part_of_the_text()
    {
        var r = Parse("wait", "", "T3", "--expect", "Traefik", "--by-user", "Matti").R!;
        Assert.Equal(3, r.Task); Assert.Equal("Matti", r.Text); Assert.Equal("Traefik", r.Expect); Assert.True(r.ByUser);
    }

    [Fact]
    public void Multi_line_notes_come_from_stdin()
    {
        var r = Parse("note", "line one\r\nline two\r\n", "T3", "--stdin").R!;
        Assert.Equal("line one\nline two", r.Text);
    }

    [Fact]
    public void Missing_number_text_or_extra_text_are_errors()
    {
        Assert.NotNull(Parse("done", "").E);
        Assert.NotNull(Parse("done", "", "T1", "oops").E);
        Assert.NotNull(Parse("wait", "", "T1").E);
        Assert.NotNull(Parse("note", "", "T1").E);
        Assert.NotNull(Parse("note", "", "--expect").E);
    }

    [Fact]
    public void Oversized_text_is_refused()
    {
        Assert.NotNull(Parse("wait", "", "T1", new string('x', AgentRequest.MaxWaitingOn + 1)).E);
        Assert.NotNull(Parse("note", new string('x', AgentRequest.MaxNote + 1), "T1", "--stdin").E);
    }
}

public class WritePipeTests
{
    [Fact]
    public async Task A_change_without_a_task_number_never_reaches_the_handler()
    {
        var name = "DoableStack.Test." + Guid.NewGuid().ToString("N"); int calls = 0;
        using var server = new AgentPipeServer(_ => { calls++; return new AgentReply(true); }, name);

        var reply = await AgentPipe.TrySendAsync(new AgentRequest(AgentRequest.OpDone), name, connectTimeoutMs: 3000);

        Assert.False(reply!.Ok); Assert.Equal(0, calls);
    }

    [Fact]
    public async Task A_valid_change_reaches_the_handler_cleaned()
    {
        var name = "DoableStack.Test." + Guid.NewGuid().ToString("N"); AgentRequest? got = null;
        using var server = new AgentPipeServer(r => { got = r; return new AgentReply(true, Text: "ok"); }, name);

        var reply = await AgentPipe.TrySendAsync(new AgentRequest(AgentRequest.OpWait, Task: 7, Text: "  Matti   Meikalainen ", ByUser: true), name, connectTimeoutMs: 3000);

        Assert.Equal("ok", reply!.Text);
        Assert.Equal(7, got!.Task); Assert.Equal("Matti Meikalainen", got.Text); Assert.True(got.ByUser);
    }
}

public class PlaceCommandTests
{
    private static DoableStack.Core.WorkStack Stack(int tasks, out List<DoableStack.Core.Op> ops)
    {
        var t = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        var s = new DoableStack.Core.WorkStack { Clock = () => t = t.AddMinutes(1) };
        var list = new List<DoableStack.Core.Op>(); s.Journal += list.Add; ops = list;
        for (int i = 1; i <= tasks; i++) s.Capture($"task{i}");
        return s;
    }

    private static AgentReply Run(DoableStack.Core.WorkStack s, params string[] args)
    {
        var (req, error) = WriteArgs.Parse("place", args, () => "");
        Assert.True(req is not null, error);
        return AgentActions.Handle(s, req!);
    }

    private static string[] Levels(DoableStack.Core.WorkStack s) => s.Levels.Select(l => string.Join("+", l.Select(x => x.Title))).ToArray();

    [Fact]
    public void Now_puts_the_task_alone_in_front_and_the_old_now_moves_down()
    {
        var s = Stack(2, out _);
        Run(s, "T1", "now", "--by-user");
        var reply = Run(s, "T2", "now", "--by-user", "--expect", "task2");

        Assert.True(reply.Ok); Assert.Contains("Now, alone", reply.Text);
        Assert.Equal(["task2", "task1"], Levels(s));
    }

    [Fact]
    public void Parallel_joins_the_current_now()
    {
        var s = Stack(2, out _);
        Run(s, "T1", "now", "--by-user");
        Assert.True(Run(s, "T2", "parallel", "--by-user").Ok);
        Assert.Equal(["task1+task2"], Levels(s));
    }

    [Fact]
    public void Next_and_bottom_make_their_own_level()
    {
        var s = Stack(3, out _);
        Run(s, "T1", "now", "--by-user");
        Assert.True(Run(s, "T2", "bottom").Ok);
        Assert.True(Run(s, "T3", "next").Ok);
        Assert.Equal(["task1", "task3", "task2"], Levels(s));
    }

    [Fact]
    public void Claude_may_not_put_a_task_into_now_unless_the_user_asked()
    {
        var s = Stack(2, out var ops);
        int count = ops.Count;

        var solo = Run(s, "T1", "now");
        var parallel = Run(s, "T2", "parallel");

        Assert.False(solo.Ok); Assert.False(parallel.Ok); Assert.Contains("user's decision", solo.Error);
        Assert.Empty(s.Levels); Assert.Equal(count, ops.Count);
    }

    [Fact]
    public void A_full_now_refuses_parallel_and_changes_nothing()
    {
        var s = Stack(4, out var ops);
        Run(s, "T1", "now", "--by-user"); Run(s, "T2", "parallel", "--by-user"); Run(s, "T3", "parallel", "--by-user");
        int count = ops.Count;

        var reply = Run(s, "T4", "parallel", "--by-user");

        Assert.False(reply.Ok); Assert.Contains("already has 3", reply.Error);
        Assert.Equal(count, ops.Count);
        Assert.Equal(["task1+task2+task3"], Levels(s));
    }

    [Fact]
    public void A_waiting_task_can_be_placed_and_leaves_waiting()
    {
        var s = Stack(1, out _);
        Run(s, "T1", "bottom"); // into the stack first
        AgentActions.Handle(s, WriteArgs.Parse("wait", ["T1", "Matti"], () => "").Item1!);
        Assert.Single(s.Waiting);

        Assert.True(Run(s, "T1", "now", "--by-user").Ok);
        Assert.Empty(s.Waiting); Assert.Equal(["task1"], Levels(s));
    }

    [Fact]
    public void A_reused_number_is_caught_by_the_expected_word_and_nothing_moves()
    {
        var s = Stack(2, out var ops);
        int count = ops.Count;
        var reply = Run(s, "T2", "now", "--by-user", "--expect", "task1");
        Assert.False(reply.Ok); Assert.Equal(count, ops.Count); Assert.Empty(s.Levels);
    }

    [Fact]
    public void The_log_records_claude_code_and_undo_puts_it_back()
    {
        var s = Stack(1, out var ops);
        Run(s, "T1", "now", "--by-user");

        Assert.Equal("claude_code", ops.Last().By); Assert.True(ops.Last().Instructed);
        s.Undo();
        Assert.Empty(s.Levels); Assert.Single(s.Inbox);
    }

    [Theory]
    [InlineData("")] [InlineData("top")] [InlineData("now next")]
    public void Unknown_or_extra_destinations_are_errors(string dest)
    {
        var (req, error) = WriteArgs.Parse("place", dest.Length == 0 ? ["T1"] : ["T1", .. dest.Split(' ')], () => "");
        Assert.Null(req); Assert.NotNull(error);
    }

    [Fact]
    public void The_destination_is_not_case_sensitive()
    {
        var s = Stack(1, out _);
        Assert.True(Run(s, "T1", "NOW", "--by-user").Ok);
    }
}

public class DropEditMoveCommandTests
{
    private static DoableStack.Core.WorkStack Stack(int tasks, out List<DoableStack.Core.Op> ops)
    {
        var t = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        var s = new DoableStack.Core.WorkStack { Clock = () => t = t.AddMinutes(1) };
        var list = new List<DoableStack.Core.Op>(); s.Journal += list.Add; ops = list;
        for (int i = 1; i <= tasks; i++) s.Capture($"task{i}");
        return s;
    }

    private static AgentReply Run(DoableStack.Core.WorkStack s, string verb, params string[] args)
    {
        var (req, error) = WriteArgs.Parse(verb, args, () => "");
        Assert.True(req is not null, error);
        return AgentActions.Handle(s, req!);
    }

    private static string[] Levels(DoableStack.Core.WorkStack s) => s.Levels.Select(l => string.Join("+", l.Select(x => x.Title))).ToArray();

    // ---- drop ----

    [Fact]
    public void Drop_removes_the_task_and_says_which()
    {
        var s = Stack(2, out _);
        var reply = Run(s, "drop", "T2", "--expect", "task2");
        Assert.True(reply.Ok); Assert.Contains("Dropped: T2", reply.Text);
        Assert.Single(s.Inbox); Assert.Equal(DoableStack.Core.WorkState.Dropped, s.History.Single().State);
    }

    [Fact]
    public void Drop_with_extra_words_is_an_error() =>
        Assert.NotNull(WriteArgs.Parse("drop", ["T1", "now"], () => "").Item2);

    [Fact]
    public void Undo_brings_a_dropped_task_back()
    {
        var s = Stack(1, out _);
        Run(s, "drop", "T1"); s.Undo();
        Assert.Single(s.Inbox);
    }

    // ---- edit ----

    [Fact]
    public void Edit_renames_the_task_and_keeps_its_number()
    {
        var s = Stack(1, out _);
        var reply = Run(s, "edit", "T1", "Fix", "the", "typo", "--expect", "task1");
        Assert.True(reply.Ok); Assert.Contains("\"task1\" -> \"Fix the typo\"", reply.Text);
        Assert.Equal("Fix the typo", s.FindLive(1)!.Title);
    }

    [Fact]
    public void The_expected_word_is_checked_against_the_old_title_not_the_new_one()
    {
        var s = Stack(1, out var ops); int count = ops.Count;
        var wrong = Run(s, "edit", "T1", "Something", "else", "--expect", "else");
        Assert.False(wrong.Ok); Assert.Equal(count, ops.Count); Assert.Equal("task1", s.FindLive(1)!.Title);
    }

    [Fact]
    public void Editing_to_the_same_title_changes_nothing()
    {
        var s = Stack(1, out var ops); int count = ops.Count;
        var reply = Run(s, "edit", "T1", "task1");
        Assert.True(reply.Ok); Assert.Contains("already has that title", reply.Text); Assert.Equal(count, ops.Count);
    }

    [Fact]
    public void An_empty_or_oversized_title_is_an_error()
    {
        Assert.NotNull(WriteArgs.Parse("edit", ["T1"], () => "").Item2);
        Assert.NotNull(WriteArgs.Parse("edit", ["T1", new string('x', AddRequest.MaxTitle + 1)], () => "").Item2);
    }

    [Fact]
    public void Undo_restores_the_old_title()
    {
        var s = Stack(1, out _);
        Run(s, "edit", "T1", "new"); s.Undo();
        Assert.Equal("task1", s.FindLive(1)!.Title);
    }

    // ---- move ----

    private static DoableStack.Core.WorkStack ThreeLevels(out List<DoableStack.Core.Op> ops)
    {
        var s = Stack(3, out ops);
        s.NowSolo(s.FindLive(1)!.Id); s.Bottom(s.FindLive(2)!.Id); s.Bottom(s.FindLive(3)!.Id); // task1 / task2 / task3
        return s;
    }

    [Fact]
    public void Move_down_and_up_swap_levels_below_now_without_the_user_flag()
    {
        var s = ThreeLevels(out _);
        Assert.True(Run(s, "move", "T3", "up").Ok);        // task3 swaps with task2: does not touch #1
        Assert.Equal(["task1", "task3", "task2"], Levels(s));
        Assert.True(Run(s, "move", "T3", "down").Ok);
        Assert.Equal(["task1", "task2", "task3"], Levels(s));
    }

    [Fact]
    public void Anything_that_changes_now_needs_the_user_flag()
    {
        var s = ThreeLevels(out var ops); int count = ops.Count;

        var intoNow = Run(s, "move", "T2", "up");     // swaps with #1
        var outOfNow = Run(s, "move", "T1", "down");  // lets #2 into #1

        Assert.False(intoNow.Ok); Assert.False(outOfNow.Ok); Assert.Contains("user's decision", intoNow.Error);
        Assert.Equal(count, ops.Count); Assert.Equal(["task1", "task2", "task3"], Levels(s));

        Assert.True(Run(s, "move", "T2", "up", "--by-user").Ok);
        Assert.Equal(["task2", "task1", "task3"], Levels(s));
    }

    [Fact]
    public void At_the_end_it_says_so_and_journals_nothing()
    {
        var s = ThreeLevels(out var ops); int count = ops.Count;
        var reply = Run(s, "move", "T3", "down");
        Assert.True(reply.Ok); Assert.Contains("already at the bottom", reply.Text); Assert.Equal(count, ops.Count);
    }

    [Fact]
    public void A_task_outside_the_stack_cannot_be_moved()
    {
        var s = Stack(1, out var ops); int count = ops.Count;
        var reply = Run(s, "move", "T1", "up");
        Assert.False(reply.Ok); Assert.Contains("not in the stack", reply.Error); Assert.Equal(count, ops.Count);
    }

    [Fact]
    public void Undo_puts_a_moved_task_back_and_the_log_names_claude_code()
    {
        var s = ThreeLevels(out var ops);
        Run(s, "move", "T3", "up");
        Assert.Equal("claude_code", ops.Last().By);
        s.Undo();
        Assert.Equal(["task1", "task2", "task3"], Levels(s));
    }

    [Theory]
    [InlineData("")] [InlineData("left")] [InlineData("up down")]
    public void Unknown_directions_are_errors(string dir)
    {
        var (req, error) = WriteArgs.Parse("move", dir.Length == 0 ? ["T1"] : ["T1", .. dir.Split(' ')], () => "");
        Assert.Null(req); Assert.NotNull(error);
    }
}
