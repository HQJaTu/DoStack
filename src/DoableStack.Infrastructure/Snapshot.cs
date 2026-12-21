using System.Text.Json;
using DoableStack.Core;

namespace DoableStack.Infrastructure;

/// <summary>
/// The shared snapshot (SPEC §6.5): the merged state after compaction, with finished tasks older than the retention period
/// left out. <see cref="Covered"/> says, per device, the last op sequence number already contained in <see cref="State"/>;
/// every later op is replayed on top of it.
/// </summary>
/// <param name="Clock">The writer's hybrid clock when it wrote this; a reader observes it so its own new ops sort after.</param>
public sealed record Snapshot(
    int FormatVersion,
    string Device,
    DateTime WrittenUtc,
    string Clock,
    Dictionary<string, long> Covered,
    StackState State)
{
    public long CoveredSeq(string device) => Covered.GetValueOrDefault(device);
}

/// <summary>
/// Reads and writes <c>snapshot.json</c> in the data folder's root. Any device may write it (decided 2026-12-18, SPEC §10.24):
/// compaction is rare, and if two devices ever write it at the same moment OneDrive keeps both as a conflict copy.
/// </summary>
public static class SnapshotFile
{
    public const string FileName = "snapshot.json";
    public const int FormatVersion = 1;

    /// <summary>The snapshot, or null if there is none. Throws <see cref="IOException"/> if a snapshot exists but cannot be
    /// read: loading without it would show a stack with work missing, so the caller must not carry on silently.</summary>
    public static Snapshot? Read(string root)
    {
        var path = Path.Combine(root, FileName);
        if (!File.Exists(path)) return null;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var s = JsonSerializer.Deserialize<Snapshot>(fs, LogJson.Options)
                    ?? throw new JsonException("empty file");
            if (s.State is null || s.Covered is null) throw new JsonException("incomplete snapshot");
            return s with { Covered = new Dictionary<string, long>(s.Covered, StringComparer.OrdinalIgnoreCase) };
        }
        catch (JsonException ex)
        {
            throw new IOException($"{path} could not be read ({ex.Message}). It may still be syncing: try again in a moment.", ex);
        }
    }

    /// <summary>Writes the snapshot through a temporary file, so a reader never sees half of it.</summary>
    public static void Write(string root, Snapshot snapshot)
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, FileName);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(snapshot, LogJson.Options));
        File.Move(tmp, path, overwrite: true);
    }
}
