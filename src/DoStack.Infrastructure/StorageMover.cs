namespace DoStack.Infrastructure;

public enum MoveOutcome { Copied, TargetAlreadyHasData, NothingToCopy, SameFolder }

/// <summary>Copies the queue data when the user changes the storage folder (the old folder is left in place, never deleted).</summary>
public static class StorageMover
{
    /// <summary>Copies <paramref name="fromRoot"/> into <paramref name="toRoot"/> unless the target already holds queue data
    /// (a <c>devices</c> folder with content), in which case the target's data is used as it is and nothing is overwritten.</summary>
    public static MoveOutcome Copy(string fromRoot, string toRoot)
    {
        if (SamePath(fromRoot, toRoot)) return MoveOutcome.SameFolder;
        if (!Directory.Exists(fromRoot) || !Directory.EnumerateFileSystemEntries(fromRoot).Any()) return MoveOutcome.NothingToCopy;
        var targetDevices = Path.Combine(toRoot, "devices");
        if (Directory.Exists(targetDevices) && Directory.EnumerateFileSystemEntries(targetDevices).Any())
            return MoveOutcome.TargetAlreadyHasData;

        CopyDirectory(new DirectoryInfo(fromRoot), new DirectoryInfo(toRoot));
        return MoveOutcome.Copied;
    }

    /// <summary>True if the folder already contains queue data.</summary>
    public static bool HasData(string root)
    {
        var devices = Path.Combine(root, "devices");
        return Directory.Exists(devices) && Directory.EnumerateFileSystemEntries(devices).Any();
    }

    private static void CopyDirectory(DirectoryInfo from, DirectoryInfo to)
    {
        to.Create();
        foreach (var f in from.GetFiles())
        {
            if (f.Name.StartsWith(".write-test-", StringComparison.Ordinal) || f.Name.EndsWith(".tmp", StringComparison.Ordinal)) continue;
            f.CopyTo(Path.Combine(to.FullName, f.Name), overwrite: false);
        }
        foreach (var d in from.GetDirectories()) CopyDirectory(d, new DirectoryInfo(Path.Combine(to.FullName, d.Name)));
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
}
