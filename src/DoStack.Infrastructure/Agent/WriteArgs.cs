namespace DoStack.Infrastructure.Agent;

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
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--expect":
                    if (i + 1 >= args.Length) return (null, "--expect needs a value.");
                    expect = args[++i]; break;
                case "--by-user": byUser = true; break;
                case "--stdin": stdin = true; break;
                default: words.Add(args[i]); break;
            }
        }

        if (words.Count == 0 || !TaskRef.TryParse(words[0], out var number))
            return (null, "Name the task by its number first, for example: ds " + verb + " T17");

        var text = string.Join(' ', words.Skip(1));
        if (stdin) text = (text.Length > 0 ? text + "\n" : "") + readStdin().Replace("\r\n", "\n");

        var op = verb switch
        {
            "done" => AgentRequest.OpDone, "wait" => AgentRequest.OpWait, "place" => AgentRequest.OpPlace,
            "drop" => AgentRequest.OpDrop, "edit" => AgentRequest.OpEdit, "move" => AgentRequest.OpMove,
            _ => AgentRequest.OpNote,
        };
        if (op is AgentRequest.OpDone or AgentRequest.OpDrop && text.Length > 0) return (null, $"ds {verb} takes only the task number.");
        if (op == AgentRequest.OpMove && text.Contains(' ')) return (null, "ds move takes one direction: up or down.");
        if (op == AgentRequest.OpPlace && text.Contains(' ')) return (null, "ds place takes one destination: " + string.Join(", ", AgentRequest.Destinations) + ".");
        return new AgentRequest(op, Task: number, Text: text.Length > 0 ? text : null, Expect: expect, ByUser: byUser).Check();
    }
}
