using System.Text;
using System.Text.Json;
using DoableStack.Core;

namespace DoableStack.Infrastructure;

/// <summary>One purged task, kept as a short line so "when did I do that?" still has an answer (SPEC §6.5).</summary>
public sealed record ArchiveLine(
    Guid Id,
    int Number,
    string Title,
    WorkState State,
    string? SourceText,
    string? SourceLink,
    DateTime CreatedUtc,
    DateTime? CompletedUtc);

/// <summary>
/// <c>archive\done-&lt;year&gt;.jsonl</c>: one line per purged task, by the year it was finished. Written by the device that
/// compacts. Two devices compacting from the same snapshot can write the same task twice, so a reader keeps one line per id.
/// </summary>
public static class ArchiveFile
{
    public static void Append(string root, IEnumerable<WorkItem> purged)
    {
        foreach (var year in purged.GroupBy(x => (x.CompletedUtc ?? x.CreatedUtc).Year))
        {
            var dir = Path.Combine(root, "archive");
            Directory.CreateDirectory(dir);
            var text = new StringBuilder();
            foreach (var x in year)
                text.Append(JsonSerializer.Serialize(
                    new ArchiveLine(x.Id, x.Number, x.Title, x.State, x.SourceText, x.SourceLink, x.CreatedUtc, x.CompletedUtc),
                    LogJson.Options)).Append('\n');
            File.AppendAllText(Path.Combine(dir, $"done-{year.Key}.jsonl"), text.ToString());
        }
    }

    /// <summary>Every archived task, one line per id.</summary>
    public static List<ArchiveLine> ReadAll(string root)
    {
        var dir = Path.Combine(root, "archive");
        if (!Directory.Exists(dir)) return new();
        var seen = new HashSet<Guid>();
        var all = new List<ArchiveLine>();
        foreach (var file in Directory.EnumerateFiles(dir, "done-*.jsonl").Order())
            foreach (var line in File.ReadLines(file))
            {
                if (line.Length == 0) continue;
                try
                {
                    var a = JsonSerializer.Deserialize<ArchiveLine>(line, LogJson.Options);
                    if (a is not null && seen.Add(a.Id)) all.Add(a);
                }
                catch (JsonException) { /* a torn line: the rest of the archive is still useful */ }
            }
        return all;
    }
}
