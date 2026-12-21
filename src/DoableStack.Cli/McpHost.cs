using System.Reflection;
using DoableStack.Infrastructure.Agent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DoableStack.Cli;

/// <summary><c>ds mcp</c>: an MCP server on standard input and output for Claude Code
/// (<c>claude mcp add doablestack -- ds mcp</c>, SPEC §7.4 C4). It runs until Claude Code closes the stream.</summary>
internal static class McpHost
{
    private const string Instructions =
        "DoableStack is the user's personal work stack: an Inbox of new tasks, then levels #1 Now, #2 Next and below " +
        "(1 to 3 tasks of equal priority per level), plus tasks waiting on someone. The DoableStack app is the only " +
        "writer; these tools ask it. On your own initiative you may read, add to the Inbox and append notes. Every " +
        "other change only when the user asked for it. Name tasks by the number from a fresh list_stack and pass " +
        "a word of the title as 'expect'.";

    public static async Task<int> RunAsync()
    {
        var builder = Host.CreateApplicationBuilder([]);
        // Standard output is the protocol channel: nothing else may be written to it.
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(new AgentTools(
            r => AgentPipe.TrySendAsync(r),
            new Spool(Spool.DefaultFolder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))));
        builder.Services
            .AddMcpServer(o =>
            {
                o.ServerInfo = new() { Name = "doablestack", Version = Version() };
                o.ServerInstructions = Instructions;
            })
            .WithStdioServerTransport()
            .WithTools<DsMcpTools>();
        await builder.Build().RunAsync();
        return 0;
    }

    private static string Version() =>
        typeof(McpHost).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
}
