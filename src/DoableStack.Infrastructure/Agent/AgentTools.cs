namespace DoableStack.Infrastructure.Agent;

/// <summary>What a tool call answers: the text Claude sees, and whether it is an error.</summary>
public sealed record ToolAnswer(bool Ok, string Text)
{
    public static ToolAnswer Done(string text) => new(true, text);
    public static ToolAnswer Refused(string text) => new(false, text);
}

/// <summary>
/// The work behind the MCP tools of <c>ds mcp</c> (SPEC §7.4 C1, C2, C4), kept free of the MCP SDK so it can be tested.
/// Every tool is exactly one pipe request, the same one the matching <c>ds</c> verb sends, so the app checks it and
/// stays the only writer. Only adding spools when the app is not running; reads and changes need the live state.
/// </summary>
public sealed class AgentTools(Func<AgentRequest, Task<AgentReply?>> send, Spool spool)
{
    public async Task<ToolAnswer> AddToInbox(string title, string? notes, string? link, string? source, bool later)
    {
        var (request, error) = new AddRequest(title, notes, source, link, later).Check();
        if (request is null) return ToolAnswer.Refused(error!);

        var reply = await send(AgentRequest.ForAdd(request));
        if (reply is not null)
        {
            if (!reply.Ok) return ToolAnswer.Refused($"DoableStack refused it: {reply.Error}");
            var low = later ? " (low priority)" : "";
            return ToolAnswer.Done($"Added to the DoableStack Inbox{low}: {request.Title}");
        }

        try { spool.Write(request); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ToolAnswer.Refused($"DoableStack is not running and the task could not be saved: {ex.Message}");
        }
        return ToolAnswer.Done($"DoableStack is not running. Queued; it will be added at its next start: {request.Title}");
    }

    public async Task<ToolAnswer> View(QueueScope scope)
    {
        var reply = await send(AgentRequest.ForView(scope));
        if (reply is null) return ToolAnswer.Refused("DoableStack is not running, so the stack cannot be read. Ask the user to start it.");
        return reply.Ok ? ToolAnswer.Done(reply.Text ?? "") : ToolAnswer.Refused($"DoableStack refused it: {reply.Error}");
    }

    /// <summary>A change to an existing task (<c>done</c>, <c>wait</c>, <c>note</c>, <c>place</c>, <c>drop</c>,
    /// <c>edit</c>, <c>move</c>), named by its short number. Never spooled: a stale change replayed later could hit
    /// another task (SPEC §10.21).</summary>
    public async Task<ToolAnswer> Change(string op, string task, string? text, string? expect, bool instructedByUser)
    {
        if (!TaskRef.TryParse(task, out var number))
            return ToolAnswer.Refused("Name the task by its number, for example T17, as shown by list_stack.");
        var (request, error) = new AgentRequest(op, Task: number, Text: text, Expect: expect, ByUser: instructedByUser).Check();
        if (request is null) return ToolAnswer.Refused(error!);

        var reply = await send(request);
        if (reply is null) return ToolAnswer.Refused("DoableStack is not running, so nothing was changed. Ask the user to start it.");
        return reply.Ok ? ToolAnswer.Done(reply.Text ?? "Done.") : ToolAnswer.Refused($"DoableStack refused it: {reply.Error}");
    }
}
