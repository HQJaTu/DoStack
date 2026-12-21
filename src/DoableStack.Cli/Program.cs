using DoableStack.Infrastructure.Agent;

namespace DoableStack.Cli;

/// <summary>The command line door to the queue, used by Claude Code's /ds-* commands (SPEC §7.4).
/// <c>ds add</c> puts a task in the Inbox; <c>ds now|next|stack</c> read the queue; <c>ds mcp</c> serves the same as MCP tools. Exit codes: 0 done, 1 refused,
/// bad usage, or (for reads) the app is not running.</summary>
internal static class Program
{
    private const string Usage = "Usage: ds add [--later] [--source <text>] [--notes <text>] [--link <https url>] [--stdin] <title…>\n       ds now | ds next | ds stack\n       ds done <T17> | ds wait <T17> <on whom…> | ds note <T17> [--stdin] <text…> | ds place <T17> now|parallel|next|bottom\n       ds drop <T17> | ds edit <T17> <new title…> | ds move <T17> up|down   (each change: [--expect <word>] [--by-user])\n       ds mcp   (MCP server on stdio for Claude Code: claude mcp add doablestack -- ds mcp)";

    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 0) return Fail(Usage);
        return args[0] switch
        {
            "add" => await Add(args[1..]),
            "now" when args.Length == 1 => await View(QueueScope.Now),
            "next" when args.Length == 1 => await View(QueueScope.Next),
            "stack" when args.Length == 1 => await View(QueueScope.Stack),
            "mcp" when args.Length == 1 => await McpHost.RunAsync(),
            "done" or "wait" or "note" or "place" or "drop" or "edit" or "move" => await Change(args[0], args[1..]),
            _ => Fail(Usage),
        };
    }

    private static int Fail(string message) { Console.Error.WriteLine(message); return 1; }

    private static async Task<int> Add(string[] args)
    {
        var (request, error) = AddArgs.Parse(args, () => Console.In.ReadToEnd());
        if (request is null) return Fail(error!);

        var reply = await AgentPipe.TrySendAsync(AgentRequest.ForAdd(request));
        if (reply is not null)
        {
            if (!reply.Ok) return Fail($"DoableStack refused it: {reply.Error}");
            Console.WriteLine($"Added to the DoableStack Inbox{(request.Later ? " (low priority)" : "")}: {request.Title}");
            return 0;
        }

        // The app is not running (or not answering): leave the task where the app picks it up at its next start.
        try { new Spool(Spool.DefaultFolder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))).Write(request); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail($"DoableStack is not running and the task could not be saved: {ex.Message}");
        }
        Console.WriteLine($"DoableStack is not running. Queued; it will be added at its next start: {request.Title}");
        return 0;
    }

    // A change names an existing task, so it needs the app's live state: nothing is spooled, and nothing is changed
    // when the app is not running (replaying a stale "done" later could hit another task).
    private static async Task<int> Change(string verb, string[] args)
    {
        var (request, error) = WriteArgs.Parse(verb, args, () => Console.In.ReadToEnd());
        if (request is null) return Fail(error!);
        var reply = await AgentPipe.TrySendAsync(request);
        if (reply is null) return Fail("DoableStack is not running, so nothing was changed. Start it and try again.");
        if (!reply.Ok) return Fail($"DoableStack refused it: {reply.Error}");
        Console.WriteLine(reply.Text);
        return 0;
    }

    // Reading needs the app: it holds the merged state. Unlike adding, there is nothing sensible to spool.
    private static async Task<int> View(QueueScope scope)
    {
        var reply = await AgentPipe.TrySendAsync(AgentRequest.ForView(scope));
        if (reply is null) return Fail("DoableStack is not running, so the queue cannot be read. Start it and try again.");
        if (!reply.Ok) return Fail($"DoableStack refused it: {reply.Error}");
        Console.WriteLine(reply.Text);
        return 0;
    }
}
