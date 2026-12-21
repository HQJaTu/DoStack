namespace DoableStack.Infrastructure.Agent;

/// <summary>Command line of <c>ds add</c>: <c>ds add [--source s] [--notes n] [--link url] [--later] [--stdin] title words…</c>.
/// <c>--stdin</c> takes the first line of standard input as the title and the rest as notes, which is how a
/// multi-line task is passed without shell quoting trouble.</summary>
public static class AddArgs
{
    public static (AddRequest? Request, string? Error) Parse(string[] args, Func<string> readStdin)
    {
        string? source = null, notes = null, link = null; bool stdin = false, later = false;
        var words = new List<string>();
        var i = 0;
        while (i < args.Length)
        {
            var arg = args[i++];
            switch (arg)
            {
                case "--source" or "--notes" or "--link":
                    if (i >= args.Length) return (null, $"{arg} needs a value.");
                    var value = args[i++];
                    if (arg == "--source") source = value;
                    else if (arg == "--notes") notes = value;
                    else link = value;
                    break;
                case "--stdin": stdin = true; break;
                case "--later": later = true; break;
                default: words.Add(arg); break;
            }
        }

        var title = string.Join(' ', words);
        if (stdin) (title, notes) = SplitStdin(readStdin(), title, notes);
        return new AddRequest(title, notes, source, link, later).Check();
    }

    /// <summary>The first line is the title unless the words already gave one; the rest is added to the notes.</summary>
    private static (string Title, string? Notes) SplitStdin(string input, string title, string? notes)
    {
        var text = input.Replace("\r\n", "\n").Trim('\n');
        var nl = text.IndexOf('\n');
        if (title.Length == 0) title = nl < 0 ? text : text[..nl];
        var rest = nl < 0 ? "" : text[(nl + 1)..];
        if (rest.Trim().Length > 0) notes = notes is null ? rest : notes + "\n" + rest;
        return (title, notes);
    }
}
