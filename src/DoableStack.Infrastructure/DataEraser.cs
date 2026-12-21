namespace DoableStack.Infrastructure;

/// <summary>What <see cref="DataEraser.Erase"/> could not delete; empty when everything went.</summary>
public sealed record EraseResult(IReadOnlyList<string> Problems)
{
    public bool Complete => Problems.Count == 0;
}

/// <summary>"Delete all my data" in Settings (PRIVACY.md §8): the stack in the data folder and this PC's settings.
/// Only DoableStack's own files and folders are deleted, never a folder as a whole, because the data folder can be one the
/// user chose and may hold other files. The programs (<c>bin</c>, the installed app) are not data and stay.</summary>
public static class DataEraser
{
    // In the data folder (SPEC §6.2): every device's op log, the shared snapshot and the archive.
    private static readonly string[] StackFolders = ["devices", "archive"];
    private static readonly string[] StackFiles = [SnapshotFile.FileName, SnapshotFile.FileName + ".tmp"];

    // In %LOCALAPPDATA%\DoableStack: settings, panel placement, tasks waiting in the spool, and the local data folder.
    private static readonly string[] LocalFolders = ["spool"];
    private static readonly string[] LocalFiles = ["settings.json", "settings.json.tmp", "window.json"];

    /// <param name="dataRoot">The folder the stack is stored in now.</param>
    /// <param name="localFolder"><c>%LOCALAPPDATA%\DoableStack</c>.</param>
    public static EraseResult Erase(string dataRoot, string localFolder)
    {
        var problems = new List<string>();
        EraseStack(dataRoot, problems);
        // The local data folder is used when there is no OneDrive; after a switch to OneDrive it can still hold an old stack.
        var localData = Path.Combine(localFolder, "data");
        if (!SamePath(localData, dataRoot)) EraseStack(localData, problems);
        DeleteOwn(localFolder, LocalFolders, LocalFiles, problems);
        RemoveIfEmpty(localFolder, problems);
        return new EraseResult(problems);
    }

    /// <summary>Deletes the stack in one data folder: the old folder after a move in Settings, when the user chose
    /// not to keep a copy there.</summary>
    public static EraseResult EraseStack(string root)
    {
        var problems = new List<string>();
        EraseStack(root, problems);
        return new EraseResult(problems);
    }

    private static void EraseStack(string root, List<string> problems)
    {
        DeleteOwn(root, StackFolders, StackFiles, problems);
        if (Directory.Exists(root))
            foreach (var probe in Directory.EnumerateFiles(root, ".write-test-*")) Delete(probe, problems);
        RemoveIfEmpty(root, problems);
    }

    private static void DeleteOwn(string root, string[] folders, string[] files, List<string> problems)
    {
        if (!Directory.Exists(root)) return;
        foreach (var f in folders.Select(f => Path.Combine(root, f)).Where(Directory.Exists))
            Try(() => Directory.Delete(f, recursive: true), f, problems);
        foreach (var f in files.Select(f => Path.Combine(root, f)).Where(File.Exists))
            Delete(f, problems);
    }

    private static void Delete(string file, List<string> problems) => Try(() => File.Delete(file), file, problems);

    private static void RemoveIfEmpty(string folder, List<string> problems)
    {
        if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            Try(() => Directory.Delete(folder), folder, problems);
    }

    private static void Try(Action delete, string path, List<string> problems)
    {
        try { delete(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problems.Add($"{path}: {ex.Message}"); }
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
}
