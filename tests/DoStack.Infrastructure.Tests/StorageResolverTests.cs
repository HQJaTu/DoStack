namespace DoStack.Infrastructure.Tests;

public class StorageResolverTests
{
    private sealed class FakeOneDrive : IOneDriveSource
    {
        public string? Folder { get; init; }
        public IReadOnlyList<OneDriveAccount> Accounts() => Folder is null
            ? Array.Empty<OneDriveAccount>()
            : new[] { new OneDriveAccount(OneDriveKind.Business, Folder, "me@corp.com", "Corp", 1) };
        public string? Env(string name) => null;
        public bool DirectoryExists(string path) => path == Folder;
    }

    [Fact]
    public void Default_is_Apps_WorkQueue_inside_the_business_OneDrive()
    {
        using var t = new TempDir();
        var od = t.Sub("OneDrive - Corp");
        Directory.CreateDirectory(od);

        var loc = StorageResolver.Default(new FakeOneDrive { Folder = od }, t.Sub("local"));

        Assert.Equal(Path.Combine(od, "Apps", "WorkQueue"), loc.Root);
        Assert.Equal(StorageKind.OneDriveBusiness, loc.Kind);
        Assert.Contains("me@corp.com", loc.Description);
    }

    [Fact]
    public void Default_without_OneDrive_is_a_local_folder_and_says_nothing_will_sync()
    {
        using var t = new TempDir();

        var loc = StorageResolver.Default(new FakeOneDrive(), t.Sub("local"));

        Assert.Equal(StorageKind.Local, loc.Kind);
        Assert.StartsWith(t.Sub("local"), loc.Root);
        Assert.Contains("nothing syncs", loc.Description);
    }

    [Fact]
    public void A_custom_folder_wins_and_is_created()
    {
        using var t = new TempDir();
        var od = t.Sub("OneDrive - Corp");
        Directory.CreateDirectory(od);
        var custom = t.Sub("my", "queue");

        var loc = StorageResolver.Resolve(new AppSettings { StorageDirectory = custom }, new FakeOneDrive { Folder = od }, t.Sub("local"));

        Assert.Equal(custom, loc.Root);
        Assert.Equal(StorageKind.Custom, loc.Kind);
        Assert.Null(loc.Warning);
        Assert.True(Directory.Exists(custom));
    }

    [Fact]
    public void An_unusable_custom_folder_falls_back_to_the_default_with_a_warning()
    {
        using var t = new TempDir();
        var blocker = t.Sub("a-file");
        File.WriteAllText(blocker, "x"); // a file where a folder is needed
        var od = t.Sub("OneDrive - Corp");
        Directory.CreateDirectory(od);

        var loc = StorageResolver.Resolve(new AppSettings { StorageDirectory = Path.Combine(blocker, "sub") },
            new FakeOneDrive { Folder = od }, t.Sub("local"));

        Assert.Equal(StorageKind.OneDriveBusiness, loc.Kind);
        Assert.Contains("cannot be used", loc.Warning);
    }

    [Fact]
    public void An_empty_custom_setting_means_default()
    {
        using var t = new TempDir();

        var loc = StorageResolver.Resolve(new AppSettings { StorageDirectory = "  " }, new FakeOneDrive(), t.Sub("local"));

        Assert.Equal(StorageKind.Local, loc.Kind);
        Assert.Null(loc.Warning);
    }

    [Fact]
    public void Moving_copies_the_data_but_never_overwrites_existing_data_in_the_target()
    {
        using var t = new TempDir();
        var from = t.Sub("old"); var to = t.Sub("new");
        Directory.CreateDirectory(Path.Combine(from, "devices", "PC"));
        File.WriteAllText(Path.Combine(from, "devices", "PC", "ops-2026-12.jsonl"), "{}\n");

        Assert.Equal(MoveOutcome.Copied, StorageMover.Copy(from, to));
        Assert.True(File.Exists(Path.Combine(to, "devices", "PC", "ops-2026-12.jsonl")));

        File.WriteAllText(Path.Combine(from, "devices", "PC", "ops-2026-12.jsonl"), "changed\n");
        Assert.Equal(MoveOutcome.TargetAlreadyHasData, StorageMover.Copy(from, to));
        Assert.Equal("{}\n", File.ReadAllText(Path.Combine(to, "devices", "PC", "ops-2026-12.jsonl")));
        Assert.Equal(MoveOutcome.SameFolder, StorageMover.Copy(from, from + @"\"));
    }

    [Fact]
    public void Settings_round_trip_and_a_corrupt_file_is_set_aside()
    {
        using var t = new TempDir();
        var store = new SettingsStore(t.Path);

        Assert.Null(store.Load().StorageDirectory);
        store.Save(new AppSettings { StorageDirectory = @"D:\queue" });
        Assert.Equal(@"D:\queue", store.Load().StorageDirectory);

        File.WriteAllText(Path.Combine(t.Path, "settings.json"), "{ not json");
        Assert.Null(store.Load().StorageDirectory);
        Assert.True(File.Exists(Path.Combine(t.Path, "settings.json.bad")));
    }
}
