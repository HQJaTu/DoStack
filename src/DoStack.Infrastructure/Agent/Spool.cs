using System.Text.Json;

namespace DoStack.Infrastructure.Agent;

/// <summary>Where <c>ds add</c> leaves a task when the app is not running, so capture never fails (SPEC §7.4 C4).
/// One small file per task in a machine-local folder (never OneDrive: it is this PC's mail slot, not shared state).
/// The app drains it at start; a file is deleted only after the task was added.</summary>
public sealed class Spool(string folder)
{
    public static string DefaultFolder(string localAppData) => Path.Combine(AppFolders.Local(localAppData), "spool");

    /// <summary>Where a <c>ds.exe</c> built before the rename (SPEC §10.25) leaves tasks; the app still empties it.</summary>
    public static string LegacyFolder(string localAppData) => Path.Combine(AppFolders.LegacyLocal(localAppData), "spool");

    public void Write(AddRequest request)
    {
        Directory.CreateDirectory(folder);
        var name = $"{DateTime.UtcNow.Ticks:d19}-{Guid.NewGuid():N}";
        var tmp = Path.Combine(folder, name + ".tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(request, AddRequest.Json));
        File.Move(tmp, Path.Combine(folder, name + ".json")); // appears whole or not at all
    }

    /// <summary>Hands every spooled task, oldest first, to <paramref name="add"/>. Returns how many were added.
    /// An unreadable file is set aside as .bad; a task <paramref name="add"/> refuses stays for the next start.</summary>
    public int Drain(Func<AddRequest, bool> add)
    {
        if (!Directory.Exists(folder)) return 0;
        int added = 0;
        foreach (var file in Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            AddRequest? req = null;
            try { req = JsonSerializer.Deserialize<AddRequest>(File.ReadAllText(file), AddRequest.Json)?.Check().Request; }
            catch (Exception ex) when (ex is JsonException or IOException) { }
            if (req is null) { MoveAside(file); continue; }
            if (!add(req)) continue;
            File.Delete(file); added++;
        }
        return added;
    }

    private static void MoveAside(string file)
    {
        try { File.Move(file, file + ".bad", overwrite: true); } catch (IOException) { }
    }
}
