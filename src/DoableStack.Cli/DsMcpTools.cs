using System.ComponentModel;
using DoableStack.Infrastructure.Agent;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DoableStack.Cli;

/// <summary>The MCP tools of <c>ds mcp</c> (SPEC §7.4 C1, C2). Each one hands over to <see cref="AgentTools"/>; the
/// descriptions carry the access model, because they are all that Claude reads about the rules.</summary>
[McpServerToolType]
internal sealed class DsMcpTools(AgentTools tools)
{
    private const string TaskHelp = "The task's short number as shown by list_stack, for example T17.";
    private const string ExpectHelp = "A word from the task's current title. DoableStack refuses if the number now belongs to a task " +
                                      "whose title lacks it (numbers are reused). Always pass one, read from a fresh list_stack.";
    private const string ByUserHelp = "True only when the user explicitly asked for this change in the conversation. " +
                                      "Never set it on your own initiative.";
    private const string UserOnly = "Changes the user's stack: call it only when the user asked for this change. ";

    [McpServerTool(Name = "add_to_inbox", Title = "Add to Inbox", Destructive = false, OpenWorld = false)]
    [Description("Add one task to the user's DoableStack Inbox. It always lands in the Inbox, unprioritised: never try to place it. " +
                 "Use it when the user asks, or when you notice an unrelated issue worth checking later and the user agrees. " +
                 "Works even when the DoableStack app is not running (the task is queued).")]
    public async Task<CallToolResult> AddToInbox(
        [Description("Short title: imperative, under 80 characters, no trailing full stop.")] string title,
        [Description("Context to pick it up cold: file and line, error message, what was tried, the hypothesis.")] string? notes = null,
        [Description("An https link that clearly belongs to the task (a Jira ticket, a pull request). Never http.")] string? link = null,
        [Description("Where it came from: 'claude_code: <repository folder> @ <git branch>'.")] string? source = null,
        [Description("True for a low-priority finding to look at later (shown with ⬇ in the Inbox).")] bool later = false) =>
        Result(await tools.AddToInbox(title, notes, link, source, later));

    [McpServerTool(Name = "get_now", Title = "What is Now", ReadOnly = true, OpenWorld = false)]
    [Description("The tasks in #1 Now (what the user is working on), with notes, source and link.")]
    public async Task<CallToolResult> GetNow() => Result(await tools.View(QueueScope.Now));

    [McpServerTool(Name = "get_next", Title = "What's next", ReadOnly = true, OpenWorld = false)]
    [Description("\"What's next?\": #1 Now and #2 Next with notes, source and link, enough to start on the work.")]
    public async Task<CallToolResult> GetNext() => Result(await tools.View(QueueScope.Next));

    [McpServerTool(Name = "list_stack", Title = "The whole stack", ReadOnly = true, OpenWorld = false)]
    [Description("The whole DoableStack: every level in order (#1 Now, #2 Next, then the rest; tasks on one level have equal " +
                 "priority), the tasks waiting on someone, and the Inbox. Read it before any change, to get current task numbers.")]
    public async Task<CallToolResult> ListStack() => Result(await tools.View(QueueScope.Stack));

    [McpServerTool(Name = "mark_done", Title = "Mark done", Destructive = true, OpenWorld = false)]
    [Description(UserOnly + "Marks a task done. The user can undo it in the panel with Ctrl+Z.")]
    public async Task<CallToolResult> MarkDone(
        [Description(TaskHelp)] string task, [Description(ExpectHelp)] string? expect = null,
        [Description(ByUserHelp)] bool instructed_by_user = false) =>
        Result(await tools.Change(AgentRequest.OpDone, task, null, expect, instructed_by_user));

    [McpServerTool(Name = "set_waiting", Title = "Move to Waiting", Destructive = true, OpenWorld = false)]
    [Description(UserOnly + "Moves a task to Waiting, with who or what it waits on.")]
    public async Task<CallToolResult> SetWaiting(
        [Description(TaskHelp)] string task,
        [Description("Who or what it waits on, for example 'Matti' or 'the CI fix'.")] string waiting_on,
        [Description(ExpectHelp)] string? expect = null, [Description(ByUserHelp)] bool instructed_by_user = false) =>
        Result(await tools.Change(AgentRequest.OpWait, task, waiting_on, expect, instructed_by_user));

    [McpServerTool(Name = "append_note", Title = "Add a note", Destructive = false, OpenWorld = false)]
    [Description("Appends a note to a task (it never replaces the existing notes). Allowed on your own initiative, " +
                 "for example to record what you found out while working on it.")]
    public async Task<CallToolResult> AppendNote(
        [Description(TaskHelp)] string task, [Description("The note text; several lines are fine.")] string note,
        [Description(ExpectHelp)] string? expect = null, [Description(ByUserHelp)] bool instructed_by_user = false) =>
        Result(await tools.Change(AgentRequest.OpNote, task, note, expect, instructed_by_user));

    [McpServerTool(Name = "place", Title = "Place a task", Destructive = true, OpenWorld = false)]
    [Description(UserOnly + "Moves a task, like the panel's keys 1 to 4: 'now' = #1 Now alone (the old Now moves down to " +
                 "#2), 'parallel' = into #1 Now beside the tasks there (a level holds at most 3; a full Now refuses), " +
                 "'next' = its own level at #2, 'bottom' = the bottom of the stack. 'now' and 'parallel' are refused " +
                 "unless instructed_by_user is true.")]
    public async Task<CallToolResult> Place(
        [Description(TaskHelp)] string task, [Description("now, parallel, next or bottom.")] string destination,
        [Description(ExpectHelp)] string? expect = null, [Description(ByUserHelp)] bool instructed_by_user = false) =>
        Result(await tools.Change(AgentRequest.OpPlace, task, destination, expect, instructed_by_user));

    [McpServerTool(Name = "move", Title = "Move up or down", Destructive = true, OpenWorld = false)]
    [Description(UserOnly + "Moves a stack task one step up or down, like Alt+Up/Down in the panel. A move that changes " +
                 "what is in #1 Now is refused unless instructed_by_user is true.")]
    public async Task<CallToolResult> Move(
        [Description(TaskHelp)] string task, [Description("up or down.")] string direction,
        [Description(ExpectHelp)] string? expect = null, [Description(ByUserHelp)] bool instructed_by_user = false) =>
        Result(await tools.Change(AgentRequest.OpMove, task, direction, expect, instructed_by_user));

    [McpServerTool(Name = "drop", Title = "Drop a task", Destructive = true, OpenWorld = false)]
    [Description(UserOnly + "Drops a task: discards it without doing it. The user can undo it in the panel with Ctrl+Z.")]
    public async Task<CallToolResult> Drop(
        [Description(TaskHelp)] string task, [Description(ExpectHelp)] string? expect = null,
        [Description(ByUserHelp)] bool instructed_by_user = false) =>
        Result(await tools.Change(AgentRequest.OpDrop, task, null, expect, instructed_by_user));

    [McpServerTool(Name = "edit", Title = "Change the title", Destructive = true, OpenWorld = false)]
    [Description(UserOnly + "Replaces a task's whole title, for example to fix a typo. 'expect' is checked against the " +
                 "current title.")]
    public async Task<CallToolResult> Edit(
        [Description(TaskHelp)] string task, [Description("The complete new title.")] string new_title,
        [Description(ExpectHelp)] string? expect = null, [Description(ByUserHelp)] bool instructed_by_user = false) =>
        Result(await tools.Change(AgentRequest.OpEdit, task, new_title, expect, instructed_by_user));

    private static CallToolResult Result(ToolAnswer answer) =>
        new() { Content = [new TextContentBlock { Text = answer.Text }], IsError = !answer.Ok };
}
