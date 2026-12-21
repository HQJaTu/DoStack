using System.Text.Json;

namespace DoableStack.Infrastructure.Agent;

/// <summary>"Add this to the Inbox", as sent by <c>ds add</c> (SPEC §7.4, Claude Code C1). Anything from outside the
/// app is checked here before it can reach the queue.</summary>
public sealed record AddRequest(string Title, string? Notes = null, string? Source = null, string? Link = null, bool Later = false)
{
    public const int MaxTitle = 500, MaxNotes = 20_000, MaxSource = 300;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    /// <summary>The cleaned request, or an error message. A title is one line, so runs of whitespace become one space.</summary>
    public (AddRequest? Request, string? Error) Check()
    {
        var title = string.Join(' ', (Title ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (title.Length == 0) return (null, "The task needs a title.");
        if (title.Length > MaxTitle) return (null, $"The title is too long (max {MaxTitle} characters).");
        if ((Notes?.Length ?? 0) > MaxNotes) return (null, $"The notes are too long (max {MaxNotes} characters).");
        if ((Source?.Length ?? 0) > MaxSource) return (null, $"The source is too long (max {MaxSource} characters).");
        var notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();
        var source = string.IsNullOrWhiteSpace(Source) ? null : Source.Trim();
        return (new AddRequest(title, notes, source, Link, Later), null);
    }
}

/// <summary>The app's answer. <paramref name="Text"/> carries a rendered queue for view requests.</summary>
public sealed record AgentReply(bool Ok, string? Error = null, string? Text = null);
