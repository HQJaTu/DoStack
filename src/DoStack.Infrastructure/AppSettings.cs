using System.Text.Json;

namespace DoStack.Infrastructure;

/// <summary>
/// Machine-specific settings, kept in <c>%LOCALAPPDATA%\WorkQueue\settings.json</c> and never in OneDrive
/// (SPEC §6.2). Settings that should follow the user across devices will live in the op log instead.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Folder chosen by the user for the queue data. Null or empty means "use the default" (OneDrive for Business, else local).</summary>
    public string? StorageDirectory { get; set; }

    /// <summary>"system" (follow Windows, the default), "light" or "dark". Kept as text so a hand-edited typo falls back to
    /// following the system instead of making the whole file unreadable (which would also lose the folder choice).</summary>
    public string? Theme { get; set; }
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _file;

    public SettingsStore(string directory) => _file = Path.Combine(directory, "settings.json");

    public static SettingsStore ForCurrentUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorkQueue"));

    /// <summary>Loads the settings. A missing file gives defaults. A corrupt file is moved aside to
    /// <c>settings.json.bad</c> (so it can be inspected) and defaults are used: startup must not fail on it.</summary>
    public AppSettings Load()
    {
        if (!File.Exists(_file)) return new AppSettings();
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file)) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            try { File.Move(_file, _file + ".bad", overwrite: true); } catch (IOException) { /* best effort */ }
            return new AppSettings();
        }
    }

    /// <summary>Writes atomically (temporary file, then replace). Throws on failure: the Settings window reports it.</summary>
    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Json));
        File.Move(tmp, _file, overwrite: true);
    }
}
