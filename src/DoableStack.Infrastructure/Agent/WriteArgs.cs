namespace DoableStack.Infrastructure.Agent;

/// <summary>Command line of <c>ds done|wait|note|place</c>: <c>ds done T17 [--expect word] [--by-user]</c>,
/// <c>ds place T17 now|parallel|next|bottom</c>, <c>ds drop T17</c>, <c>ds edit T17 new title</c>, <c>ds move T17 up|down</c>,
/// <c>ds wait T17 on whom…</c>, <c>ds note T17 [--stdin] text…</c>. <c>--expect</c> is a word the task's title must
/// contain, <c>--by-user</c> says the user asked for this (recorded in the log, never trusted for anything).</summary>
public static class WriteArgs
{
    public static (AgentRequest? Request, string? Error) Parse(string verb, string[] args, Func<string> readStdin)
    {
        string? expect = null; bool byUser = false, stdin = false;
        var words = new List<string>();
        var i = 0;
        while (i < args.Length)
        {
            var arg = args[i++];
            switch (arg)
            {
                case "--expect":
                    if (i >= args.Length) return (null, "--expect needs a value.");
                    expect = args[i++]; break;
                case "--by-user": byUser = true; break;
                case "--stdin": stdin = true; break;
                default: words.Add(arg); break;
            }
        }

        if (words.Count == 0 || !TaskRef.TryParse(words[0], out var number))
            return (null, "Name the task by its number first, for example: ds " + verb + " T17");

        var text = string.Join(' ', words.Skip(1));
        if (stdin) text = (text.Length > 0 ? text + "\n" : "") + readStdin().Replace("\r\n", "\n");

        var op = OpOf(verb);
        var error = ShapeError(op, verb, text);
        if (error is not null) return (null, error);
        return new AgentRequest(op, Task: number, Text: text.Length > 0 ? text : null, Expect: expect, ByUser: byUser).Check();
    }

    private static string OpOf(string verb) => verb switch
    {
        "done" => AgentRequest.OpDone, "wait" => AgentRequest.OpWait, "place" => AgentRequest.OpPlace,
        "drop" => AgentRequest.OpDrop, "edit" => AgentRequest.OpEdit, "move" => AgentRequest.OpMove,
        _ => AgentRequest.OpNote,
    };

    /// <summary>What the verb's words must look like before the request goes to the app.</summary>
    private static string? ShapeError(string op, string verb, string text) => op switch
    {
        AgentRequest.OpDone or AgentRequest.OpDrop when text.Length > 0 => $"ds {verb} takes only the task number.",
        AgentRequest.OpMove when text.Contains(' ') => "ds move takes one direction: up or down.",
        AgentRequest.OpPlace when text.Contains(' ') => "ds place takes one destination: " + string.Join(", ", AgentRequest.Destinations) + ".",
        _ => null,
    };
}
