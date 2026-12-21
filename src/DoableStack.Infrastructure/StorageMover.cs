namespace DoableStack.Infrastructure;

public enum MoveOutcome { Copied, TargetAlreadyHasData, NothingToCopy, SameFolder }

/// <summary>Copies the queue data when the user changes the storage folder. The old folder is left in place; Settings
/// then asks whether to keep it as a copy or delete it (<see cref="DataEraser.EraseStack"/>).</summary>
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

    /// <summary>Copies again every file that changed in <paramref name="fromRoot"/> since <see cref="Copy"/>: the app keeps
    /// writing to the old folder until it restarts, and those last changes must not be lost when the old folder is
    /// deleted. Returns how many files were copied.</summary>
    public static int CopyChanged(string fromRoot, string toRoot)
    {
        if (!Directory.Exists(fromRoot)) return 0;
        int copied = 0;
        foreach (var f in Directory.EnumerateFiles(fromRoot, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(f);
            if (name.StartsWith(".write-test-", StringComparison.Ordinal) || name.EndsWith(".tmp", StringComparison.Ordinal)) continue;
            var target = Path.Combine(toRoot, Path.GetRelativePath(fromRoot, f));
            if (File.Exists(target) && File.GetLastWriteTimeUtc(target) >= File.GetLastWriteTimeUtc(f)
                                    && new FileInfo(target).Length == new FileInfo(f).Length) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(f, target, overwrite: true);
            copied++;
        }
        return copied;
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
