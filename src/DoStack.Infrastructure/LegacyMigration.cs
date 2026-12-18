namespace DoStack.Infrastructure;

/// <summary>
/// One-time move from the old <c>WorkQueue</c> folders to the <c>DoStack</c> ones (SPEC §10.25). Copies, never moves: the
/// old folders are left exactly as they were, so nothing is lost if something goes wrong, and the user deletes them by hand.
/// Runs at every startup but does something only while the new place is still empty.
/// </summary>
public static class LegacyMigration
{
    private static readonly string[] LocalFiles = { "settings.json", "window.json" };

    /// <summary>Copies the machine-local settings files that the new folder does not have yet. Call before reading settings.</summary>
    public static void CopyLocalSettings(string localAppData)
    {
        var from = AppFolders.LegacyLocal(localAppData);
        var to = AppFolders.Local(localAppData);
        foreach (var name in LocalFiles)
        {
            var source = Path.Combine(from, name);
            var target = Path.Combine(to, name);
            if (!File.Exists(source) || File.Exists(target)) continue;
            Directory.CreateDirectory(to);
            File.Copy(source, target);
        }
    }

    /// <summary>The folder the default <paramref name="location"/> had under the old name; null for a folder the user chose.</summary>
    public static string? LegacyRoot(StorageLocation location, string localAppData) => location.Kind switch
    {
        StorageKind.OneDriveBusiness => Path.Combine(Path.GetDirectoryName(location.Root)!, AppFolders.LegacyName),
        StorageKind.Local => Path.Combine(AppFolders.LegacyLocal(localAppData), "data"),
        _ => null, // a custom folder keeps whatever name the user gave it
    };

    /// <summary>Copies the stack from the old default folder into <paramref name="location"/> if that has no data yet.
    /// Returns a message for the user when it copied something, else null. Throws on I/O failure.</summary>
    public static string? CopyData(StorageLocation location, string localAppData)
    {
        var legacy = LegacyRoot(location, localAppData);
        if (legacy is null || !StorageMover.HasData(legacy) || StorageMover.HasData(location.Root)) return null;
        if (Directory.Exists(location.Root) && Directory.EnumerateFiles(location.Root, "*", SearchOption.AllDirectories).Any())
            return $"Your stack was not copied from {legacy}, because {location.Root} already contains files. Move the data by hand.";

        // Copied into a side folder and put in place in one step: a copy cut short must not look like a finished one,
        // or the next start would see data in the new folder and never copy the rest.
        var staging = location.Root + ".copying";
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); // left over from a copy that was cut short
        StorageMover.Copy(legacy, staging);
        if (Directory.Exists(location.Root)) Directory.Delete(location.Root, recursive: true); // only empty folders (checked above)
        Directory.Move(staging, location.Root);
        if (location.Kind == StorageKind.OneDriveBusiness) StorageResolver.TryPin(location.Root); // a new folder: pin it again
        return $"DoStack now keeps your stack in {location.Root}. It was copied from {legacy}, which is left as it was; " +
               "you can delete that old folder once every device runs this version.";
    }
}
