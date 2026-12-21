namespace DoableStack.Core.Tests;

public class LinkDetectorTests
{
    [Theory]
    [InlineData("see https://m-files.atlassian.net/browse/CTX-123 please", "https://m-files.atlassian.net/browse/CTX-123")]
    [InlineData("https://example.com", "https://example.com")]
    [InlineData("HTTPS://Example.com/Path", "HTTPS://Example.com/Path")]
    [InlineData("Is it this one? https://example.com/a?b=c&d=e.", "https://example.com/a?b=c&d=e")]
    [InlineData("(https://example.com/x)", "https://example.com/x")]
    [InlineData("[the doc](https://example.com/doc)", "https://example.com/doc")]
    [InlineData("<https://example.com/angle>", "https://example.com/angle")]
    [InlineData("https://en.wikipedia.org/wiki/Foo_(bar) is good", "https://en.wikipedia.org/wiki/Foo_(bar)")]
    [InlineData("first https://a.example/1 then https://b.example/2", "https://a.example/1")]
    [InlineData("Teams: https://teams.microsoft.com/l/message/19:abc@thread.v2/1700000000000?context=%7B%7D,", "https://teams.microsoft.com/l/message/19:abc@thread.v2/1700000000000?context=%7B%7D")]
    public void Finds_an_https_link_and_drops_trailing_punctuation(string text, string expected)
    {
        Assert.Equal(expected, LinkDetector.FindHttps(text));
    }

    [Theory]
    [InlineData("http://example.com/insecure")]
    [InlineData("HTTP://EXAMPLE.COM")]
    [InlineData("ftp://example.com/file")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("example.com/no-scheme")]
    [InlineData("www.example.com")]
    [InlineData("xhttps://example.com")]
    [InlineData("https://")]
    [InlineData("https:// not a link")]
    [InlineData("https://user:secret@example.com/")]
    [InlineData("https://example.com@evil.site/")]
    [InlineData("")]
    [InlineData(null)]
    public void Ignores_everything_that_is_not_a_plain_https_link(string? text)
    {
        Assert.Null(LinkDetector.FindHttps(text));
    }

    [Fact]
    public void An_insecure_link_does_not_hide_a_later_secure_one()
    {
        Assert.Equal("https://good.example/ok", LinkDetector.FindHttps("http://bad.example/x and https://good.example/ok"));
    }

    [Theory]
    [InlineData("https://example.com/x", true)]
    [InlineData("http://example.com/x", false)]
    [InlineData("https://u@example.com/", false)]
    [InlineData("/relative/path", false)]
    [InlineData(" https://example.com", false)]
    [InlineData(null, false)]
    public void IsHttps_is_the_gate_for_anything_that_opens_a_link(string? url, bool expected)
    {
        Assert.Equal(expected, LinkDetector.IsHttps(url));
    }

    [Fact]
    public void Absurdly_long_links_are_rejected()
    {
        Assert.Null(LinkDetector.FindHttps("https://example.com/" + new string('a', 3000)));
    }
}

public class EditAndLinkTests
{
    private static readonly DateTime T0 = new(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc);

    private static WorkStack Fresh(out List<Op> ops)
    {
        var t = T0;
        var s = new WorkStack { Clock = () => t = t.AddSeconds(1) };
        var list = new List<Op>();
        s.Journal += list.Add;
        ops = list;
        return s;
    }

    [Fact]
    public void Editing_a_title_fixes_the_typo_wherever_the_task_is()
    {
        var s = Fresh(out _);
        var inbox = s.Capture("Fix SQL urgenly");
        var nowItem = s.Capture("Revew plan");
        s.NowSolo(nowItem.Id);

        Assert.True(s.Edit(inbox.Id, "Fix SQL urgently"));
        Assert.True(s.Edit(nowItem.Id, "  Review plan  "));

        Assert.Equal("Fix SQL urgently", s.Inbox[0].Title);
        Assert.Equal("Review plan", s.Now[0].Title);
    }

    [Fact]
    public void An_empty_title_is_refused_and_changes_nothing()
    {
        var s = Fresh(out var ops);
        var x = s.Capture("Keep me");
        ops.Clear();

        Assert.False(s.Edit(x.Id, "   "));
        Assert.False(s.Edit(Guid.NewGuid(), "ghost"));

        Assert.Equal("Keep me", s.Inbox[0].Title);
        Assert.Empty(ops);
    }

    [Fact]
    public void Saving_the_same_title_journals_nothing_and_adds_no_undo_step()
    {
        var s = Fresh(out var ops);
        var x = s.Capture("Same");
        s.Undo(); // clear the undo step of the capture
        s.Capture("Same"); ops.Clear();
        var y = s.Inbox[0];

        Assert.True(s.Edit(y.Id, "Same"));

        Assert.Empty(ops);
    }

    [Fact]
    public void Undo_puts_the_old_title_back_and_only_the_title()
    {
        var s = Fresh(out _);
        var x = s.Capture("Old title https://example.com/a");
        s.NowSolo(x.Id);
        s.Edit(x.Id, "New title");

        s.Undo();

        Assert.Equal("Old title https://example.com/a", s.Now[0].Title);
        Assert.Single(s.Levels); // it was not moved back into the Inbox by the undo
    }

    [Fact]
    public void An_edit_replays_the_same_on_another_device_and_undo_does_too()
    {
        var a = Fresh(out var ops);
        var x = a.Capture("Typo");
        a.Edit(x.Id, "Fixed");
        a.Capture("Other"); a.Edit(a.Inbox[0].Id, "Other 2"); a.Undo();

        var b = new WorkStack(); b.Replay(ops);

        Assert.Equal(a.Inbox.Select(i => i.Title), b.Inbox.Select(i => i.Title));
        Assert.Contains("Fixed", b.Inbox.Select(i => i.Title));
        Assert.Contains("Other", b.Inbox.Select(i => i.Title));
    }

    [Fact]
    public void Two_edits_of_the_same_task_are_resolved_by_merge_order_on_every_device()
    {
        var id = Guid.NewGuid();
        var ops = new[]
        {
            new Op(OpTypes.Capture, T0, id, "Start"),
            new Op(OpTypes.Edit, T0.AddMinutes(1), id, Title: "From laptop"),
            new Op(OpTypes.Edit, T0.AddMinutes(2), id, Title: "From VM"),
        };
        var one = new WorkStack(); one.Replay(ops);
        var two = new WorkStack(); two.Replay(ops);

        Assert.Equal("From VM", one.Inbox[0].Title);
        Assert.Equal(one.Inbox[0].Title, two.Inbox[0].Title);
    }

    // ---- links ----

    [Fact]
    public void A_captured_title_with_an_https_link_stores_that_link()
    {
        var s = Fresh(out var ops);

        var x = s.Capture("Review https://github.com/org/repo/pull/42 today");

        Assert.Equal("https://github.com/org/repo/pull/42", x.SourceLink);
        Assert.Equal("https://github.com/org/repo/pull/42", ops[0].SourceLink); // replay needs the same value
    }

    [Fact]
    public void An_http_link_is_never_stored_neither_typed_nor_passed_in()
    {
        var s = Fresh(out _);

        var typed = s.Capture("see http://insecure.example/page");
        var passed = s.Capture("plain title", sourceLink: "http://insecure.example/other");
        var javascript = s.Capture("evil", sourceLink: "javascript:alert(1)");

        Assert.Null(typed.SourceLink);
        Assert.Null(passed.SourceLink);
        Assert.Null(javascript.SourceLink);
    }

    [Fact]
    public void An_explicit_https_link_wins_over_one_in_the_title()
    {
        var s = Fresh(out _);

        var x = s.Capture("look at https://in.title/x", sourceLink: "https://explicit.example/y");

        Assert.Equal("https://explicit.example/y", x.SourceLink);
    }

    [Fact]
    public void Editing_in_a_link_attaches_it_but_never_replaces_an_existing_one()
    {
        var s = Fresh(out _);
        var plain = s.Capture("no link yet");
        var linked = s.Capture("has one https://first.example/a");

        s.Edit(plain.Id, "now https://added.example/b");
        s.Edit(linked.Id, "retitled https://second.example/c");

        Assert.Equal("https://added.example/b", plain.SourceLink);
        Assert.Equal("https://first.example/a", linked.SourceLink);
    }

    [Fact]
    public void Undoing_an_edit_that_attached_a_link_removes_it_again()
    {
        var s = Fresh(out _);
        var x = s.Capture("no link yet");
        s.Edit(x.Id, "now https://added.example/b");

        s.Undo();

        Assert.Null(s.Inbox[0].SourceLink);
        Assert.Equal("no link yet", s.Inbox[0].Title);
    }
}
