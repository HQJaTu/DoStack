namespace DoableStack.Infrastructure;

public enum StorageKind { OneDrive, Custom, Local }

/// <summary>The folder the queue is stored in, and why. <see cref="Warning"/> is set when something the user asked for
/// or would expect (a custom folder, OneDrive) was not usable and a fallback was taken.</summary>
public sealed record StorageLocation(string Root, StorageKind Kind, string Description, string? Warning = null);

/// <summary>Chooses where the queue data lives: the user's folder, else the detected OneDrive, else local (SPEC §6.2).</summary>
public static class StorageResolver
{
    private const FileAttributes PinnedToDevice = (FileAttributes)0x00080000; // FILE_ATTRIBUTE_PINNED ("Always keep on this device")
    private const FileAttributes UnpinnedFromDevice = (FileAttributes)0x00100000; // FILE_ATTRIBUTE_UNPINNED ("Free up space")

    /// <summary>The default location, ignoring the user's setting. Does not touch the disk.</summary>
    public static StorageLocation Default(IOneDriveSource oneDrive, string localAppData)
    {
        var account = OneDriveLocator.Find(oneDrive);
        if (account is not null)
        {
            var who = string.Join(", ", new[] { account.DisplayName, account.Email }.Where(s => !string.IsNullOrWhiteSpace(s)));
            var name = account.Kind == OneDriveKind.Business ? "OneDrive for Business" : "Personal OneDrive";
            return new StorageLocation(Path.Combine(account.Folder, "Apps", AppFolders.Name), StorageKind.OneDrive,
                who.Length > 0 ? $"{name} ({who})" : name);
        }
        return new StorageLocation(Path.Combine(AppFolders.Local(localAppData), "data"), StorageKind.Local,
            "Local folder (no signed-in OneDrive was found, so nothing syncs to other devices)");
    }

    /// <summary>Resolves the location to use now and prepares it (creates it, checks it is writable, and for OneDrive
    /// marks it "always keep on this device"). A custom folder that cannot be used falls back to the default with a warning.</summary>
    public static StorageLocation Resolve(AppSettings settings, IOneDriveSource oneDrive, string localAppData)
    {
        string? customProblem = null;
        if (!string.IsNullOrWhiteSpace(settings.StorageDirectory))
        {
            var custom = Path.GetFullPath(settings.StorageDirectory.Trim());
            customProblem = CheckWritable(custom);
            if (customProblem is null)
                return new StorageLocation(custom, StorageKind.Custom, "Folder chosen in Settings");
            customProblem = $"The folder chosen in Settings ({custom}) cannot be used: {customProblem}. Using the default instead.";
        }

        var def = Default(oneDrive, localAppData);
        var problem = CheckWritable(def.Root);
        if (problem is not null && def.Kind == StorageKind.OneDrive)
        {
            // OneDrive is there but not writable: still better to keep working locally than to fail.
            var local = Default(new NoOneDrive(), localAppData);
            var localProblem = CheckWritable(local.Root);
            return local with { Warning = customProblem ?? $"OneDrive folder {def.Root} is not writable ({problem}); using a local folder." +
                                                            (localProblem is null ? "" : $" The local folder failed too: {localProblem}") };
        }
        if (problem is not null)
            return def with { Warning = customProblem ?? $"{def.Root} is not writable: {problem}" };

        if (def.Kind == StorageKind.OneDrive) TryPin(def.Root);
        return customProblem is null ? def : def with { Warning = customProblem };
    }

    /// <summary>Creates the folder if needed and proves we can write in it. Returns null when fine, else a short reason.</summary>
    public static string? CheckWritable(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var probe = Path.Combine(path, $".write-test-{Environment.ProcessId}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ex.Message;
        }
    }

    // Files On-Demand could turn our files into cloud-only placeholders; pinning prevents that. Best effort:
    // if it fails the data is still correct, just possibly fetched on demand.
    internal static void TryPin(string path)
    {
        // Both flags must change together: leaving UNPINNED set next to PINNED makes OneDrive treat the folder as unpinned
        // (seen on the reference laptop: attrib showed "U" after the first version set only the pinned bit).
        try { File.SetAttributes(path, (File.GetAttributes(path) | PinnedToDevice) & ~UnpinnedFromDevice); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { /* best effort, see above */ }
    }

    private sealed class NoOneDrive : IOneDriveSource
    {
        public IReadOnlyList<OneDriveAccount> Accounts() => Array.Empty<OneDriveAccount>();
        public string? Env(string name) => null;
        public bool DirectoryExists(string path) => false;
    }
}
