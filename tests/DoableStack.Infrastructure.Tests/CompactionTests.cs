using DoableStack.Core;

namespace DoableStack.Infrastructure.Tests;

/// <summary>Compaction and purge (SPEC §6.5): a shared snapshot, old finished tasks archived and purged, old op files deleted.</summary>
public class CompactionTests
{
    private static readonly DateTime Nov = new(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Dec = new(2026, 12, 15, 8, 0, 0, DateTimeKind.Utc);

    private sealed class Machine : IDisposable
    {
        public WorkStack Stack { get; }
        public QueueStorage Storage { get; }
        public DateTime Time;

        public Machine(string root, string name, DateTime startTime)
        {
            Time = startTime;
            Stack = new WorkStack { Clock = () => Time = Time.AddSeconds(1) };
            Storage = QueueStorage.Open(Stack, new StorageLocation(root, StorageKind.Custom, "test"), name, watch: false, utcNow: () => Time);
        }

        public CompactionResult Compact(bool onlyIfDue = false) => Storage.CompactAsync(onlyIfDue).GetAwaiter().GetResult();

        public void Dispose() => Storage.Dispose();
    }

    private static string Dump(WorkStack s)
    {
        string One(WorkItem x) => $"{x.Id:N}|{x.Number}|{x.Title}|{x.State}|{x.WaitingOn}|{x.CreatedUtc:O}|{x.CompletedUtc:O}";
        return string.Join("\n",
            "I:" + string.Join(";", s.Inbox.Select(One)),
            "L:" + string.Join(" / ", s.Levels.Select(l => string.Join(";", l.Select(One)))),
            "W:" + string.Join(";", s.Waiting.Select(One)),
            "H:" + string.Join(";", s.History.Select(One)));
    }

    private static string[] Titles(IEnumerable<WorkItem> items) => items.Select(x => x.Title).ToArray();

    private static string OpsFile(TempDir t, string device, string month) => t.Sub("devices", device, $"ops-{month}.jsonl");

    [Fact]
    public void Compaction_purges_finished_tasks_older_than_30_days_and_archives_them()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "PC", Nov);
        var old = a.Stack.Capture("old done"); var dropped = a.Stack.Capture("old dropped"); var recent = a.Stack.Capture("recent done");
        var open = a.Stack.Capture("still open from November");
        a.Stack.Done(old.Id); a.Stack.Drop(dropped.Id);
        a.Time = Dec;
        a.Stack.Done(recent.Id);

        var result = a.Compact();

        Assert.True(result.Ran);
        Assert.Equal(2, result.Purged);
        Assert.Equal(new[] { "recent done" }, Titles(a.Stack.History));
        Assert.Equal(new[] { "still open from November" }, Titles(a.Stack.Inbox));
        Assert.Equal(new[] { "old done", "old dropped" }, ArchiveFile.ReadAll(t.Path).Select(x => x.Title).Order().ToArray());
        Assert.True(File.Exists(t.Sub("archive", "done-2026.jsonl")));
    }

    [Fact]
    public void After_compaction_a_restart_shows_the_same_stack()
    {
        using var t = new TempDir();
        string before;
        using (var a = new Machine(t.Path, "PC", Dec))
        {
            var x = a.Stack.Capture("Fix SQL"); var y = a.Stack.Capture("Review"); a.Stack.Capture("Inbox item");
            a.Stack.NowSolo(x.Id); a.Stack.NowParallel(y.Id); a.Stack.Wait(y.Id, "Matti");
            a.Compact();
            a.Stack.Capture("after the snapshot");
            before = Dump(a.Stack);
        }

        using var b = new Machine(t.Path, "PC", Dec.AddHours(1));

        Assert.Equal(before, Dump(b.Stack));
        Assert.True(File.Exists(t.Sub(SnapshotFile.FileName)));
    }

    [Fact]
    public void The_second_compaction_deletes_closed_month_files_the_first_snapshot_contained()
    {
        using var t = new TempDir();
        string before;
        using (var a = new Machine(t.Path, "PC", Nov))
        {
            var x = a.Stack.Capture("November work"); a.Stack.NowSolo(x.Id);
            a.Time = Dec;
            a.Stack.Capture("December work");

            Assert.Equal(0, a.Compact().FilesDeleted); // nothing was in a snapshot before
            Assert.True(File.Exists(OpsFile(t, "PC", "2026-11")));

            Assert.Equal(1, a.Compact().FilesDeleted);
            before = Dump(a.Stack);
        }

        Assert.False(File.Exists(OpsFile(t, "PC", "2026-11")));
        Assert.True(File.Exists(OpsFile(t, "PC", "2026-12")));
        using var b = new Machine(t.Path, "PC", Dec.AddHours(1));
        Assert.Equal(before, Dump(b.Stack));
    }

    [Fact]
    public void Files_of_the_current_month_are_kept()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "PC", Dec);
        a.Stack.Capture("December work");

        a.Compact();
        var second = a.Compact();

        Assert.Equal(0, second.FilesDeleted);
        Assert.True(File.Exists(OpsFile(t, "PC", "2026-12")));
    }

    [Fact]
    public void After_its_files_were_deleted_a_device_keeps_numbering_its_ops_so_others_see_new_work()
    {
        using var t = new TempDir();
        using (var a = new Machine(t.Path, "PC", Nov))
        {
            a.Stack.Capture("November work");
            a.Time = Dec;
            a.Compact(); a.Compact();
        }
        Assert.False(File.Exists(OpsFile(t, "PC", "2026-11")));
        using var other = new Machine(t.Path, "LAPTOP", Dec.AddHours(1));

        using (var a = new Machine(t.Path, "PC", Dec.AddHours(2)))
            a.Stack.Capture("after the restart");
        other.Storage.SyncNow();

        Assert.Equal(new[] { "after the restart", "November work" }, Titles(other.Stack.Inbox));
    }

    [Fact]
    public void A_device_that_runs_while_another_compacts_keeps_working_and_ends_up_the_same()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "PC", Nov);
        using var b = new Machine(t.Path, "LAPTOP", Nov);
        var x = a.Stack.Capture("from PC"); a.Stack.Done(x.Id);
        b.Stack.Capture("from LAPTOP");
        a.Storage.SyncNow(); b.Storage.SyncNow();

        a.Time = Dec; b.Time = Dec;
        a.Compact(); a.Compact(); // both November files are deleted
        Assert.False(File.Exists(OpsFile(t, "LAPTOP", "2026-11")));

        b.Stack.Capture("LAPTOP after the compaction");
        a.Storage.SyncNow(); b.Storage.SyncNow();
        Assert.Equal(new[] { "LAPTOP after the compaction", "from LAPTOP" }, Titles(a.Stack.Inbox));
        Assert.Equal(Titles(a.Stack.Inbox), Titles(b.Stack.Inbox));

        using var c = new Machine(t.Path, "VM", Dec.AddHours(1));
        Assert.Equal(Titles(a.Stack.Inbox), Titles(c.Stack.Inbox));
        Assert.Empty(c.Stack.History); // purged
    }

    [Fact]
    public void A_newer_snapshot_from_another_device_is_the_starting_point()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "PC", Nov);
        using var b = new Machine(t.Path, "LAPTOP", Nov);
        var x = a.Stack.Capture("old done"); a.Stack.Done(x.Id);
        b.Storage.SyncNow();
        a.Time = Dec; b.Time = Dec;
        a.Compact();

        var result = b.Compact();

        Assert.True(result.Ran, result.Summary);
        Assert.Empty(b.Stack.History);
    }

    [Fact]
    public void Ops_the_snapshot_does_not_contain_are_replayed_on_top_of_it()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "PC", Dec);
        using var b = new Machine(t.Path, "LAPTOP", Dec);
        a.Stack.Capture("known to the snapshot");
        b.Stack.Capture("written while PC was not looking"); // PC compacts without having synced this

        a.Compact();
        using var c = new Machine(t.Path, "VM", Dec.AddHours(1));

        Assert.Equal(new[] { "written while PC was not looking", "known to the snapshot" }, Titles(c.Stack.Inbox));
    }

    [Fact]
    public void An_unreadable_snapshot_stops_loading_instead_of_showing_a_stack_with_work_missing()
    {
        using var t = new TempDir();
        File.WriteAllText(t.Sub(SnapshotFile.FileName), "{ \"formatVersion\": 1, \"state\": ");

        Assert.Throws<IOException>(() => new Machine(t.Path, "PC", Dec));
    }

    [Fact]
    public void Old_files_are_kept_while_a_device_on_an_older_build_is_in_use()
    {
        using var t = new TempDir();
        using (var old = new Machine(t.Path, "OLDPC", Nov)) old.Stack.Capture("from an old build");
        File.WriteAllText(t.Sub("devices", "OLDPC", "device.json"), "{\"formatVersion\":2,\"name\":\"OLDPC\"}");
        File.SetLastWriteTimeUtc(OpsFile(t, "OLDPC", "2026-11"), Dec.AddDays(-1));
        using var a = new Machine(t.Path, "PC", Dec);

        a.Compact();
        var second = a.Compact();

        Assert.Equal(0, second.FilesDeleted);
        Assert.Contains("OLDPC", second.Note);
        Assert.True(File.Exists(OpsFile(t, "OLDPC", "2026-11")));
    }

    [Fact]
    public void A_device_on_a_new_build_rewrites_an_old_device_file()
    {
        using var t = new TempDir();
        Directory.CreateDirectory(t.Sub("devices", "PC"));
        File.WriteAllText(t.Sub("devices", "PC", "device.json"), "{\"formatVersion\":2,\"name\":\"PC\"}");

        using var a = new Machine(t.Path, "PC", Dec);

        Assert.Equal(FileOpLog.FormatVersion, DevicesReader.ReadFormatVersion(t.Sub("devices", "PC", "device.json")));
    }

    [Fact]
    public void Compaction_at_startup_runs_only_when_the_snapshot_is_a_month_old()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "PC", Nov);
        a.Stack.Capture("work");

        Assert.True(a.Compact(onlyIfDue: true).Ran); // no snapshot yet
        a.Time = Nov.AddDays(1);
        Assert.False(a.Compact(onlyIfDue: true).Ran);
        a.Time = Nov.AddDays(31);
        Assert.True(a.Compact(onlyIfDue: true).Ran);
    }

    [Fact]
    public void Compaction_works_from_a_restart_that_loaded_the_snapshot()
    {
        using var t = new TempDir();
        using (var a = new Machine(t.Path, "PC", Nov))
        {
            var x = a.Stack.Capture("old done"); a.Stack.Done(x.Id);
            a.Stack.Capture("open");
            a.Time = Nov.AddDays(1);
            a.Compact();
        }
        using var b = new Machine(t.Path, "PC", Dec);

        var result = b.Compact();

        Assert.Equal(1, result.Purged);
        Assert.Equal(new[] { "open" }, Titles(b.Stack.Inbox));
        Assert.Empty(b.Stack.History);
    }
}
