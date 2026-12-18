namespace DoStack.Infrastructure.Agent;

/// <summary>Which part of the queue a read request wants (SPEC §7.4 /ds-now, /ds-next, /ds-stack).</summary>
public enum QueueScope { Now, Next, Stack }

/// <summary>One request on the pipe. Reads: <c>view</c>. Adds: <c>add</c>. Changes to an existing task
/// (<c>done</c>, <c>wait</c>, <c>note</c>, <c>place</c>, <c>drop</c>, <c>edit</c>, <c>move</c>) name it by its short number and may carry what the caller expects its title
/// to contain, so a number that was reused since the caller last looked cannot hit the wrong task.</summary>
public sealed record AgentRequest(
    string Op, AddRequest? Add = null, string? Scope = null,
    int? Task = null, string? Text = null, string? Expect = null, bool ByUser = false)
{
    public const string OpAdd = "add", OpView = "view", OpDone = "done", OpWait = "wait", OpNote = "note", OpPlace = "place",
        OpDrop = "drop", OpEdit = "edit", OpMove = "move";
    /// <summary>Where <c>place</c> can put a task: the panel's keys 1 (now), 2 (parallel), 3 (next) and 4 (bottom).</summary>
    public static readonly string[] Directions = ["up", "down"];
    public static readonly string[] Destinations = ["now", "parallel", "next", "bottom"];
    public const int MaxWaitingOn = 200, MaxNote = 5_000, MaxExpect = 200;

    public static AgentRequest ForAdd(AddRequest add) => new(OpAdd, add);
    public static AgentRequest ForView(QueueScope scope) => new(OpView, null, scope.ToString());

    /// <summary>The cleaned request, or what is wrong with it. Everything from outside the app is checked here.</summary>
    public (AgentRequest? Request, string? Error) Check()
    {
        switch (Op)
        {
            case OpAdd:
                var (clean, error) = (Add ?? new AddRequest("")).Check();
                return clean is null ? (null, error) : (this with { Add = clean }, null);
            case OpView:
                return Enum.TryParse<QueueScope>(Scope, out _) ? (this, null) : (null, "Unknown request.");
            case OpDone or OpWait or OpNote or OpPlace or OpDrop or OpEdit or OpMove:
                break;
            default:
                return (null, "Unknown request.");
        }

        if (Task is not > 0) return (null, "Name the task by its number, for example T17.");
        var expect = string.IsNullOrWhiteSpace(Expect) ? null : Expect.Trim();
        if ((expect?.Length ?? 0) > MaxExpect) return (null, "The expected title is too long.");

        string? text = null;
        if (Op == OpWait)
        {
            text = string.Join(' ', (Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (text.Length == 0) return (null, "Say who it is waiting on.");
            if (text.Length > MaxWaitingOn) return (null, $"Too long (max {MaxWaitingOn} characters).");
        }
        else if (Op == OpNote)
        {
            text = (Text ?? "").Trim();
            if (text.Length == 0) return (null, "The note is empty.");
            if (text.Length > MaxNote) return (null, $"The note is too long (max {MaxNote} characters).");
        }
        else if (Op == OpEdit)
        {
            text = string.Join(' ', (Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (text.Length == 0) return (null, "The new title is empty.");
            if (text.Length > AddRequest.MaxTitle) return (null, $"The title is too long (max {AddRequest.MaxTitle} characters).");
        }
        else if (Op == OpMove)
        {
            text = (Text ?? "").Trim().ToLowerInvariant();
            if (!Directions.Contains(text)) return (null, "Say up or down.");
        }
        else if (Op == OpDrop && !string.IsNullOrWhiteSpace(Text)) return (null, "ds drop takes only the task number.");
        else if (Op == OpPlace)
        {
            text = (Text ?? "").Trim().ToLowerInvariant();
            if (!Destinations.Contains(text)) return (null, $"Say where: {string.Join(", ", Destinations)}.");
        }
        return (this with { Text = text, Expect = expect }, null);
    }
}

/// <summary>How a task is named on the command line: its short number, written <c>17</c> or <c>T17</c> (SPEC §10.21).</summary>
public static class TaskRef
{
    public static bool TryParse(string? text, out int number)
    {
        number = 0;
        var s = text?.Trim() ?? "";
        if (s.StartsWith('T') || s.StartsWith('t')) s = s[1..];
        return s.Length is > 0 and <= 5 && s.All(char.IsAsciiDigit) && int.TryParse(s, out number) && number > 0;
    }
}
