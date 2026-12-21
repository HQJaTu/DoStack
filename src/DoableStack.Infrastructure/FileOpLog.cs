using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DoableStack.Core;

namespace DoableStack.Infrastructure;

/// <summary>One line of an ops file. <see cref="Hlc"/> is absent in format-1 logs (single device, written before clocks).</summary>
public sealed record LogEntry(long Seq, string? Hlc, Op Op);

/// <summary>An op with its place in the merged order: clock stamp, then device name, then the device's own sequence number.</summary>
public sealed record StampedOp(Hlc Hlc, string Device, long Seq, Op Op)
{
    public static readonly IComparer<StampedOp> Order = Comparer<StampedOp>.Create((a, b) =>
    {
        int c = a.Hlc.CompareTo(b.Hlc);
        if (c != 0) return c;
        c = string.CompareOrdinal(a.Device, b.Device);
        return c != 0 ? c : a.Seq.CompareTo(b.Seq);
    });
}

internal static class LogJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }, // WorkState as "Inbox"/"Stack"/..., readable in the files
    };

    public static string SafeName(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var s = new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
        return s.Length == 0 ? "device" : s;
    }
}

/// <summary>
/// This device's own part of the queue back end (SPEC §6.2): <c>devices\&lt;device&gt;\ops-YYYY-MM.jsonl</c>, append-only,
/// plus <c>device.json</c>. Only this device ever writes these files, so OneDrive never has to merge anything.
/// Reading other devices' files is <see cref="DevicesReader"/>'s job.
/// </summary>
public sealed class FileOpLog
{
    /// <summary>2: id-anchored ops with clock stamps. 3: also reads the shared snapshot, so its op files may be deleted by
    /// compaction (SPEC §6.5). Compaction keeps old files while a device on an older format is still in use.</summary>
    public const int FormatVersion = 3;

    public FileOpLog(string root, string deviceName)
    {
        DeviceName = LogJson.SafeName(deviceName);
        DeviceDirectory = Path.Combine(root, "devices", DeviceName);
    }

    /// <summary>The device's folder name, which is also its name in the merged order.</summary>
    public string DeviceName { get; }
    public string DeviceDirectory { get; }

    /// <summary>Creates this device's folder (and <c>device.json</c> once). Throws if the folder cannot be created.</summary>
    public void Initialize()
    {
        Directory.CreateDirectory(DeviceDirectory);
        var deviceFile = Path.Combine(DeviceDirectory, "device.json");
        if (DevicesReader.ReadFormatVersion(deviceFile) < FormatVersion) // new, or written by an older build: say what reads it now
            File.WriteAllText(deviceFile, JsonSerializer.Serialize(
                new { formatVersion = FormatVersion, name = DeviceName, createdUtc = DateTime.UtcNow }, LogJson.Options));
    }

    /// <summary>Appends one entry and forces it to disk before returning. A line torn by an earlier crash is closed off with a
    /// newline first, so it cannot swallow this entry. Throws on I/O failure.</summary>
    public void Append(LogEntry entry)
    {
        var path = Path.Combine(DeviceDirectory, $"ops-{entry.Op.At.ToUniversalTime():yyyy-MM}.jsonl");
        var line = JsonSerializer.Serialize(entry, LogJson.Options) + "\n";
        Directory.CreateDirectory(DeviceDirectory);
        using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        if (fs.Length > 0 && !EndsWithNewline(path)) fs.WriteByte((byte)'\n');
        fs.Write(Encoding.UTF8.GetBytes(line));
        fs.Flush(flushToDisk: true); // opened and closed per op: OneDrive is never blocked by a long-held handle
    }

    private static bool EndsWithNewline(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (fs.Length == 0) return true;
        fs.Seek(-1, SeekOrigin.End);
        return fs.ReadByte() == '\n';
    }
}

/// <summary>
/// Reads the op files of every device folder under <c>devices\</c>. Files that have not changed since the last read
/// (same length and write time) are served from a cache, so polling for other devices' changes is cheap.
/// A file that is unreadable right now (OneDrive is replacing it) keeps its previous contents until the next read.
/// </summary>
public sealed class DevicesReader
{
    private sealed record Cached(long Length, DateTime WriteUtc, List<StampedOp> Entries, int Skipped);

    /// <summary>One device's op file as compaction sees it. <see cref="Month"/> is <c>yyyy-MM</c> from the file name.</summary>
    public sealed record OpFile(string Path, string Device, string Month, DateTime WriteUtc, int Count, long MaxSeq, int Skipped);

    private readonly string _devicesDir;
    private readonly Dictionary<string, Cached> _cache = new(StringComparer.OrdinalIgnoreCase);

    public DevicesReader(string root) => _devicesDir = Path.Combine(root, "devices");

    /// <summary>Everything currently on disk, unsorted, plus the number of unreadable lines per device.</summary>
    public (List<StampedOp> Entries, Dictionary<string, int> Skipped) ReadAll(string? excludeDevice = null)
    {
        var all = new List<StampedOp>();
        var skipped = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, device, c) in ReadFiles(excludeDevice))
        {
            all.AddRange(c.Entries);
            if (c.Skipped > 0) skipped[device] = skipped.GetValueOrDefault(device) + c.Skipped;
        }
        return (all, skipped);
    }

    /// <summary>Every device's op files with what they contain, for compaction to decide which ones it may delete.</summary>
    public List<OpFile> OpFiles() => ReadFiles(null).Select(f =>
    {
        var name = Path.GetFileNameWithoutExtension(f.Path); // ops-yyyy-MM
        return new OpFile(f.Path, f.Device, name.Length > 4 ? name[4..] : "", f.Cached.WriteUtc, f.Cached.Entries.Count,
            f.Cached.Entries.Select(e => e.Seq).DefaultIfEmpty(0).Max(), f.Cached.Skipped);
    }).ToList();

    /// <summary>The format version each device folder's <c>device.json</c> declares (0 if it has none), and when that
    /// device last wrote an op file.</summary>
    public List<(string Device, int FormatVersion, DateTime? LastWriteUtc)> Devices()
    {
        if (!Directory.Exists(_devicesDir)) return new();
        return Directory.EnumerateDirectories(_devicesDir).Select(dir => (
            Path.GetFileName(dir),
            ReadFormatVersion(Path.Combine(dir, "device.json")),
            Directory.EnumerateFiles(dir, "ops-*.jsonl").Select(f => (DateTime?)File.GetLastWriteTimeUtc(f)).DefaultIfEmpty(null).Max()))
            .ToList();
    }

    /// <summary>The <c>formatVersion</c> in a <c>device.json</c>; 0 if the file is missing or unreadable.</summary>
    public static int ReadFormatVersion(string deviceFile)
    {
        try
        {
            if (!File.Exists(deviceFile)) return 0;
            using var doc = JsonDocument.Parse(File.ReadAllText(deviceFile));
            return doc.RootElement.TryGetProperty("formatVersion", out var v) && v.TryGetInt32(out var n) ? n : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return 0; }
    }

    private IEnumerable<(string Path, string Device, Cached Cached)> ReadFiles(string? excludeDevice)
    {
        if (!Directory.Exists(_devicesDir)) yield break;
        foreach (var dir in Directory.EnumerateDirectories(_devicesDir))
        {
            var device = Path.GetFileName(dir);
            if (string.Equals(device, excludeDevice, StringComparison.OrdinalIgnoreCase)) continue; // own ops are already known
            foreach (var file in Directory.EnumerateFiles(dir, "ops-*.jsonl"))
            {
                var c = Read(file, device);
                if (c is not null) yield return (file, device, c);
            }
        }
    }

    private Cached? Read(string file, string device)
    {
        try
        {
            var info = new FileInfo(file);
            if (_cache.TryGetValue(file, out var hit) && hit.Length == info.Length && hit.WriteUtc == info.LastWriteTimeUtc) return hit;

            var entries = new List<StampedOp>();
            int skipped = 0;
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(fs, Encoding.UTF8);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (line.Length == 0) continue;
                try
                {
                    var e = JsonSerializer.Deserialize<LogEntry>(line, LogJson.Options);
                    if (e?.Op is null) { skipped++; continue; }
                    var hlc = Hlc.TryParse(e.Hlc, out var h) ? h : Hlc.FromTime(e.Op.At);
                    entries.Add(new StampedOp(hlc, device, e.Seq, e.Op));
                }
                catch (JsonException) { skipped++; } // typically a line torn by a crash, or a file caught mid-sync
            }
            var fresh = new Cached(info.Length, info.LastWriteTimeUtc, entries, skipped);
            _cache[file] = fresh;
            return fresh;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return _cache.GetValueOrDefault(file); // being replaced by the sync client: try again next time
        }
    }
}
