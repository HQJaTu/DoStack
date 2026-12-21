using DoableStack.Infrastructure.Agent;

namespace DoableStack.Infrastructure.Tests;

public class AgentToolsTests
{
    /// <summary>Stands in for the running app: records what reaches the pipe and answers with a fixed reply
    /// (null = the app is not running).</summary>
    private sealed class FakeApp(AgentReply? reply)
    {
        public List<AgentRequest> Received { get; } = new();
        public Task<AgentReply?> Send(AgentRequest r) { Received.Add(r); return Task.FromResult(reply); }
    }

    private static (AgentTools Tools, FakeApp App, Spool Spool) Make(TempDir dir, AgentReply? reply)
    {
        var app = new FakeApp(reply);
        var spool = new Spool(dir.Sub("spool"));
        return (new AgentTools(app.Send, spool), app, spool);
    }

    [Fact]
    public async Task Add_goes_to_the_app_when_it_runs()
    {
        using var dir = new TempDir();
        var (tools, app, spool) = Make(dir, new AgentReply(true));

        var answer = await tools.AddToInbox("  Fix   flaky test ", "notes", null, "claude_code: repo @ main", later: true);

        Assert.True(answer.Ok);
        Assert.Contains("low priority", answer.Text);
        var add = Assert.Single(app.Received).Add!;
        Assert.Equal(("Fix flaky test", true, "claude_code: repo @ main"), (add.Title, add.Later, add.Source));
        Assert.Equal(0, spool.Drain(_ => true));
    }

    [Fact]
    public async Task Add_is_spooled_when_the_app_is_not_running()
    {
        using var dir = new TempDir();
        var (tools, _, spool) = Make(dir, null);

        var answer = await tools.AddToInbox("Check the log", null, null, null, later: false);

        Assert.True(answer.Ok);
        Assert.Contains("not running", answer.Text);
        var titles = new List<string>();
        spool.Drain(r => { titles.Add(r.Title); return true; });
        Assert.Equal(["Check the log"], titles);
    }

    [Fact]
    public async Task An_empty_title_is_refused_without_asking_the_app()
    {
        using var dir = new TempDir();
        var (tools, app, _) = Make(dir, new AgentReply(true));

        var answer = await tools.AddToInbox("   ", null, null, null, later: false);

        Assert.False(answer.Ok);
        Assert.Empty(app.Received);
    }

    [Fact]
    public async Task A_read_needs_the_running_app()
    {
        using var dir = new TempDir();
        var (tools, _, _) = Make(dir, null);

        var answer = await tools.View(QueueScope.Stack);

        Assert.False(answer.Ok);
        Assert.Contains("not running", answer.Text);
    }

    [Fact]
    public async Task A_read_returns_the_apps_report()
    {
        using var dir = new TempDir();
        var (tools, app, _) = Make(dir, new AgentReply(true, Text: "#1 NOW\n- [T15] Review"));

        var answer = await tools.View(QueueScope.Next);

        Assert.Equal(new ToolAnswer(true, "#1 NOW\n- [T15] Review"), answer);
        Assert.Equal((AgentRequest.OpView, "Next"), (app.Received[0].Op, app.Received[0].Scope));
    }

    [Fact]
    public async Task A_change_carries_number_text_expect_and_the_users_word()
    {
        using var dir = new TempDir();
        var (tools, app, _) = Make(dir, new AgentReply(true, Text: "Placed [T17] Fix SQL in Now."));

        var answer = await tools.Change(AgentRequest.OpPlace, "T17", " NOW ", "SQL", instructedByUser: true);

        Assert.True(answer.Ok);
        var r = Assert.Single(app.Received);
        Assert.Equal((AgentRequest.OpPlace, 17, "now", "SQL", true), (r.Op, r.Task, r.Text, r.Expect, r.ByUser));
    }

    [Theory]
    [InlineData("Tx")]
    [InlineData("")]
    [InlineData("T0")]
    public async Task A_bad_task_number_is_refused_without_asking_the_app(string task)
    {
        using var dir = new TempDir();
        var (tools, app, _) = Make(dir, new AgentReply(true));

        var answer = await tools.Change(AgentRequest.OpDone, task, null, null, instructedByUser: false);

        Assert.False(answer.Ok);
        Assert.Empty(app.Received);
    }

    [Fact]
    public async Task A_bad_destination_is_refused_without_asking_the_app()
    {
        using var dir = new TempDir();
        var (tools, app, _) = Make(dir, new AgentReply(true));

        var answer = await tools.Change(AgentRequest.OpPlace, "T3", "top", null, instructedByUser: true);

        Assert.False(answer.Ok);
        Assert.Empty(app.Received);
    }

    [Fact]
    public async Task A_change_is_never_spooled_when_the_app_is_not_running()
    {
        using var dir = new TempDir();
        var (tools, _, spool) = Make(dir, null);

        var answer = await tools.Change(AgentRequest.OpDone, "T3", null, "SQL", instructedByUser: true);

        Assert.False(answer.Ok);
        Assert.Contains("nothing was changed", answer.Text);
        Assert.Equal(0, spool.Drain(_ => true));
    }

    [Fact]
    public async Task The_apps_refusal_is_an_error_answer()
    {
        using var dir = new TempDir();
        var (tools, _, _) = Make(dir, new AgentReply(false, Error: "Moving into Now needs the user's word."));

        var answer = await tools.Change(AgentRequest.OpPlace, "T3", "now", null, instructedByUser: false);

        Assert.Equal(new ToolAnswer(false, "DoableStack refused it: Moving into Now needs the user's word."), answer);
    }
}
