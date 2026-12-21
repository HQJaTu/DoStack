using System.Text;
using DoableStack.Core;

namespace DoableStack.Infrastructure.Agent;

/// <summary>The queue as plain text for Claude Code (SPEC §7.4): enough per task to start work without asking.
/// Read-only; it never changes the stack.</summary>
public static class QueueReport
{
    private const int MaxNotes = 2000, MaxInboxTitles = 15;

    public static string Render(WorkStack stack, QueueScope scope)
    {
        var sb = new StringBuilder();
        int levels = scope switch { QueueScope.Now => 1, QueueScope.Next => 2, _ => stack.Levels.Count };
        Levels(sb, stack, levels);
        if (scope == QueueScope.Stack)
        {
            Waiting(sb, stack);
            Inbox(sb, stack);
        }
        return sb.ToString().TrimEnd();
    }

    private static void Levels(StringBuilder sb, WorkStack stack, int levels)
    {
        if (stack.Levels.Count == 0) sb.AppendLine("Nothing is in the stack: the queue has no Now.");
        for (int i = 0; i < Math.Min(levels, stack.Levels.Count); i++)
        {
            var level = stack.Levels[i];
            var label = i switch { 0 => "#1 NOW", 1 => "#2 NEXT", _ => $"#{i + 1}" };
            sb.AppendLine(level.Count > 1 ? $"{label}  ({level.Count} tasks of equal priority, can be done in parallel)" : label);
            foreach (var t in level) Task(sb, t);
        }
    }

    private static void Waiting(StringBuilder sb, WorkStack stack)
    {
        if (stack.Waiting.Count == 0) return;
        sb.AppendLine($"WAITING ({stack.Waiting.Count})");
        foreach (var w in stack.Waiting) Task(sb, w, $"waiting on {w.WaitingOn}");
    }

    private static void Inbox(StringBuilder sb, WorkStack stack)
    {
        sb.AppendLine($"INBOX ({stack.Inbox.Count}, not yet prioritised)");
        foreach (var x in stack.Inbox.Take(MaxInboxTitles)) sb.AppendLine($"- [T{x.Number}] {x.Title}{(x.LowPriority ? "  [low priority]" : "")}");
        if (stack.Inbox.Count > MaxInboxTitles) sb.AppendLine($"- … and {stack.Inbox.Count - MaxInboxTitles} more");
    }

    private static void Task(StringBuilder sb, WorkItem t, string? extra = null)
    {
        sb.AppendLine($"- [T{t.Number}] {t.Title}{(extra is null ? "" : $" ({extra})")}");
        if (!string.IsNullOrWhiteSpace(t.SourceText)) sb.AppendLine($"    source: {t.SourceText}");
        if (LinkDetector.IsHttps(t.SourceLink)) sb.AppendLine($"    link: {t.SourceLink}");
        if (string.IsNullOrWhiteSpace(t.Notes)) return;
        var notes = t.Notes.Trim();
        if (notes.Length > MaxNotes) notes = notes[..MaxNotes] + " … (truncated)";
        sb.AppendLine("    notes:");
        foreach (var line in notes.Replace("\r\n", "\n").Split('\n')) sb.AppendLine("      " + line);
    }
}
