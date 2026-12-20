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
                return CheckChange();
            default:
                return (null, "Unknown request.");
        }
    }

    /// <summary>A change to an existing task: its number, the expected title and the op's own text.</summary>
    private (AgentRequest? Request, string? Error) CheckChange()
    {
        if (Task is not > 0) return (null, "Name the task by its number, for example T17.");
        var expect = string.IsNullOrWhiteSpace(Expect) ? null : Expect.Trim();
        if ((expect?.Length ?? 0) > MaxExpect) return (null, "The expected title is too long.");

        var (text, error) = CheckText();
        return error is null ? (this with { Text = text, Expect = expect }, null) : (null, error);
    }

    /// <summary>The cleaned text of a change; done and drop carry none.</summary>
    private (string? Text, string? Error) CheckText()
    {
        switch (Op)
        {
            case OpWait:
                var whom = Words(Text);
                if (whom.Length == 0) return (null, "Say who it is waiting on.");
                return whom.Length > MaxWaitingOn ? (null, $"Too long (max {MaxWaitingOn} characters).") : (whom, null);
            case OpNote:
                var note = (Text ?? "").Trim();
                if (note.Length == 0) return (null, "The note is empty.");
                return note.Length > MaxNote ? (null, $"The note is too long (max {MaxNote} characters).") : (note, null);
            case OpEdit:
                var title = Words(Text);
                if (title.Length == 0) return (null, "The new title is empty.");
                return title.Length > AddRequest.MaxTitle ? (null, $"The title is too long (max {AddRequest.MaxTitle} characters).") : (title, null);
            case OpMove:
                var direction = Keyword(Text);
                return Directions.Contains(direction) ? (direction, null) : (null, "Say up or down.");
            case OpPlace:
                var destination = Keyword(Text);
                return Destinations.Contains(destination) ? (destination, null) : (null, $"Say where: {string.Join(", ", Destinations)}.");
            case OpDrop when !string.IsNullOrWhiteSpace(Text):
                return (null, "ds drop takes only the task number.");
            default:
                return (null, null);
        }
    }

    /// <summary>The words of a one-line value, with runs of whitespace (newlines included) made one space.</summary>
    private static string Words(string? text) => string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Keyword(string? text) => (text ?? "").Trim().ToLowerInvariant();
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
