using DoStack.Core;

namespace DoStack.Infrastructure.Tests;

/// <summary>The one-time copy from the old WorkQueue folders to the DoStack ones (SPEC §10.25).</summary>
public class LegacyMigrationTests
{
    private static StorageLocation OneDrive(TempDir t) => new(t.Sub("OneDrive - Corp", "Apps", "DoStack"), StorageKind.OneDriveBusiness, "test");

    private static string OldOneDrive(TempDir t) => t.Sub("OneDrive - Corp", "Apps", "WorkQueue");

    private static void WriteStack(string root, string title)
    {
        var stack = new WorkStack();
        using var s = QueueStorage.Open(stack, new StorageLocation(root, StorageKind.Custom, "test"), "PC", watch: false);
        stack.Capture(title);
    }

    private static string[] Inbox(string root)
    {
        var stack = new WorkStack();
        using var s = QueueStorage.Open(stack, new StorageLocation(root, StorageKind.Custom, "test"), "PC", watch: false);
        return stack.Inbox.Select(x => x.Title).ToArray();
    }

    [Fact]
    public void The_stack_in_the_old_OneDrive_folder_is_copied_to_the_new_one_and_the_old_one_is_left_alone()
    {
        using var t = new TempDir();
        WriteStack(OldOneDrive(t), "from WorkQueue");
        var oldFiles = Directory.GetFiles(OldOneDrive(t), "*", SearchOption.AllDirectories).Length;

        var message = LegacyMigration.CopyData(OneDrive(t), t.Sub("local"));

        Assert.NotNull(message);
        Assert.Equal(new[] { "from WorkQueue" }, Inbox(OneDrive(t).Root));
        Assert.Equal(oldFiles, Directory.GetFiles(OldOneDrive(t), "*", SearchOption.AllDirectories).Length);
        Assert.False(Directory.Exists(OneDrive(t).Root + ".copying"));
    }

    [Fact]
    public void An_empty_new_folder_created_at_startup_does_not_stop_the_copy()
    {
        using var t = new TempDir();
        WriteStack(OldOneDrive(t), "from WorkQueue");
        Directory.CreateDirectory(Path.Combine(OneDrive(t).Root, "devices")); // the resolver's write test creates the folder

        Assert.NotNull(LegacyMigration.CopyData(OneDrive(t), t.Sub("local")));
        Assert.Equal(new[] { "from WorkQueue" }, Inbox(OneDrive(t).Root));
    }

    [Fact]
    public void Nothing_is_copied_once_the_new_folder_has_data()
    {
        using var t = new TempDir();
        WriteStack(OldOneDrive(t), "old");
        WriteStack(OneDrive(t).Root, "already in DoStack");

        Assert.Null(LegacyMigration.CopyData(OneDrive(t), t.Sub("local")));
        Assert.Equal(new[] { "already in DoStack" }, Inbox(OneDrive(t).Root));
    }

    [Fact]
    public void A_copy_cut_short_last_time_is_redone()
    {
        using var t = new TempDir();
        WriteStack(OldOneDrive(t), "from WorkQueue");
        Directory.CreateDirectory(OneDrive(t).Root + ".copying");
        File.WriteAllText(Path.Combine(OneDrive(t).Root + ".copying", "half.txt"), "x");

        LegacyMigration.CopyData(OneDrive(t), t.Sub("local"));

        Assert.Equal(new[] { "from WorkQueue" }, Inbox(OneDrive(t).Root));
        Assert.False(File.Exists(Path.Combine(OneDrive(t).Root, "half.txt")));
    }

    [Fact]
    public void A_new_folder_with_other_files_is_not_overwritten()
    {
        using var t = new TempDir();
        WriteStack(OldOneDrive(t), "from WorkQueue");
        Directory.CreateDirectory(OneDrive(t).Root);
        File.WriteAllText(Path.Combine(OneDrive(t).Root, "mine.txt"), "keep");

        var message = LegacyMigration.CopyData(OneDrive(t), t.Sub("local"));

        Assert.Contains("not copied", message);
        Assert.True(File.Exists(Path.Combine(OneDrive(t).Root, "mine.txt")));
    }

    [Fact]
    public void A_folder_chosen_in_Settings_is_never_migrated()
    {
        using var t = new TempDir();
        WriteStack(OldOneDrive(t), "old");
        var custom = new StorageLocation(t.Sub("custom"), StorageKind.Custom, "test");

        Assert.Null(LegacyMigration.CopyData(custom, t.Sub("local")));
        Assert.False(Directory.Exists(t.Sub("custom", "devices")));
    }

    [Fact]
    public void The_local_data_folder_is_copied_too()
    {
        using var t = new TempDir();
        var local = t.Sub("local");
        WriteStack(Path.Combine(local, "WorkQueue", "data"), "local only");
        var loc = StorageResolver.Default(new NoOneDrive(), local);

        LegacyMigration.CopyData(loc, local);

        Assert.Equal(Path.Combine(local, "DoStack", "data"), loc.Root);
        Assert.Equal(new[] { "local only" }, Inbox(loc.Root));
    }

    [Fact]
    public void Local_settings_are_copied_but_never_overwrite_new_ones()
    {
        using var t = new TempDir();
        var local = t.Sub("local");
        Directory.CreateDirectory(Path.Combine(local, "WorkQueue"));
        File.WriteAllText(Path.Combine(local, "WorkQueue", "settings.json"), "{\"Theme\":\"dark\"}");
        File.WriteAllText(Path.Combine(local, "WorkQueue", "window.json"), "old window");
        Directory.CreateDirectory(Path.Combine(local, "DoStack"));
        File.WriteAllText(Path.Combine(local, "DoStack", "window.json"), "new window");

        LegacyMigration.CopyLocalSettings(local);

        Assert.Equal("dark", new SettingsStore(Path.Combine(local, "DoStack")).Load().Theme);
        Assert.Equal("new window", File.ReadAllText(Path.Combine(local, "DoStack", "window.json")));
    }

    private sealed class NoOneDrive : IOneDriveSource
    {
        public IReadOnlyList<OneDriveAccount> Accounts() => Array.Empty<OneDriveAccount>();
        public string? Env(string name) => null;
        public bool DirectoryExists(string path) => false;
    }
}
