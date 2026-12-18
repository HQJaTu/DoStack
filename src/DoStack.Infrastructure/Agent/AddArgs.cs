namespace DoStack.Infrastructure.Agent;

/// <summary>Command line of <c>ds add</c>: <c>ds add [--source s] [--notes n] [--link url] [--later] [--stdin] title words…</c>.
/// <c>--stdin</c> takes the first line of standard input as the title and the rest as notes, which is how a
/// multi-line task is passed without shell quoting trouble.</summary>
public static class AddArgs
{
    public static (AddRequest? Request, string? Error) Parse(string[] args, Func<string> readStdin)
    {
        string? source = null, notes = null, link = null; bool stdin = false, later = false;
        var words = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--source" or "--notes" or "--link":
                    if (i + 1 >= args.Length) return (null, $"{args[i]} needs a value.");
                    var v = args[++i];
                    if (args[i - 1] == "--source") source = v; else if (args[i - 1] == "--notes") notes = v; else link = v;
                    break;
                case "--stdin": stdin = true; break;
                case "--later": later = true; break;
                default: words.Add(args[i]); break;
            }
        }

        var title = string.Join(' ', words);
        if (stdin)
        {
            var text = readStdin().Replace("\r\n", "\n").Trim('\n');
            var nl = text.IndexOf('\n');
            if (title.Length == 0) title = nl < 0 ? text : text[..nl];
            var rest = nl < 0 ? "" : text[(nl + 1)..];
            if (rest.Trim().Length > 0) notes = notes is null ? rest : notes + "\n" + rest;
        }
        return new AddRequest(title, notes, source, link, later).Check();
    }
}
