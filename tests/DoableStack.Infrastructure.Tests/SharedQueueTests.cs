using DoableStack.Core;

namespace DoableStack.Infrastructure.Tests;

/// <summary>The queue is one shared thing: any device that can reach the folder sees and changes the same queue (SPEC §6.2).</summary>
public class SharedQueueTests
{
    private static readonly DateTime T0 = new(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc);

    /// <summary>One simulated workstation: its own stack, its own clock, the shared folder.</summary>
    private sealed class Machine : IDisposable
    {
        public WorkStack Stack { get; }
        public QueueStorage Storage { get; }
        public DateTime Time;

        public Machine(string root, string name, DateTime startTime, bool watch = false, Action<Action>? post = null)
        {
            Time = startTime;
            Stack = new WorkStack { Clock = () => Time = Time.AddSeconds(1) };
            Storage = QueueStorage.Open(Stack, new StorageLocation(root, StorageKind.Custom, "test"), name, post, watch, () => Time);
        }

        public void Dispose() => Storage.Dispose();
    }

    private static string Dump(WorkStack s)
    {
        string One(WorkItem x) => $"{x.Id:N}|{x.Title}|{x.State}|{x.WaitingOn}|{x.CreatedUtc:O}|{x.CompletedUtc:O}|{x.WaitingSinceUtc:O}";
        return string.Join("\n", new[]
        {
            "I:" + string.Join(";", s.Inbox.Select(One)),
            "L:" + string.Join(" / ", s.Levels.Select(l => string.Join(";", l.Select(One)))),
            "W:" + string.Join(";", s.Waiting.Select(One)),
            "H:" + string.Join(";", s.History.Select(One)),
        });
    }

    private static string[] Titles(WorkStack s) => s.Levels.Select(l => string.Join("+", l.Select(x => x.Title))).ToArray();
    private static string[] Titles(IEnumerable<WorkItem> items) => items.Select(x => x.Title).ToArray();

    // ---- one device: durability ----

    [Fact]
    public void Everything_done_in_a_session_is_there_next_time()
    {
        using var t = new TempDir();
        string before;
        using (var a = new Machine(t.Path, "PC", T0))
        {
            var x = a.Stack.Capture("Fix SQL", "Outlook: Matti", "https://example/1", "notes");
            var y = a.Stack.Capture("Review"); var z = a.Stack.Capture("Flaky test");
            a.Stack.NowSolo(x.Id); a.Stack.NowParallel(y.Id); a.Stack.NextUp(z.Id);
            a.Stack.Wait(y.Id, "Matti"); a.Stack.Done(x.Id); a.Stack.Undo();
            before = Dump(a.Stack);
        }

        using var b = new Machine(t.Path, "PC", T0.AddHours(1));

        Assert.Equal(before, Dump(b.Stack));
        Assert.Null(b.Storage.Notice);
    }

    [Fact]
    public void Work_is_durable_without_a_clean_exit()
    {
        using var t = new TempDir();
        var a = new Machine(t.Path, "PC", T0); // never disposed: the process was killed
        a.Stack.Capture("typed just before the power went");

        using var b = new Machine(t.Path, "PC", T0.AddHours(1));

        Assert.Equal(new[] { "typed just before the power went" }, Titles(b.Stack.Inbox));
    }

    [Fact]
    public void A_torn_last_line_is_skipped_reported_and_the_next_op_starts_on_a_fresh_line()
    {
        using var t = new TempDir();
        string file;
        using (var a = new Machine(t.Path, "PC", T0))
        {
            a.Stack.Capture("kept");
            file = Directory.GetFiles(Path.Combine(t.Path, "devices", "PC"), "ops-*.jsonl").Single();
        }
        File.AppendAllText(file, "{\"seq\":2,\"hlc\":\"0000"); // power loss mid-write, no newline

        using (var b = new Machine(t.Path, "PC", T0.AddHours(1)))
        {
            Assert.Contains("1 unreadable", b.Storage.Notice);
            b.Stack.Capture("after the crash");
        }

        using var c = new Machine(t.Path, "PC", T0.AddHours(2));
        Assert.Equal(new[] { "after the crash", "kept" }, Titles(c.Stack.Inbox));
    }

    [Fact]
    public void Ops_go_to_one_file_per_month_and_still_replay_in_order()
    {
        using var t = new TempDir();
        string before;
        using (var a = new Machine(t.Path, "PC", new DateTime(2026, 11, 30, 23, 59, 58, DateTimeKind.Utc)))
        {
            var x = a.Stack.Capture("X"); a.Stack.Capture("Y"); a.Stack.Capture("Z"); a.Stack.NowSolo(x.Id);
            before = Dump(a.Stack);
        }

        var files = Directory.GetFiles(Path.Combine(t.Path, "devices", "PC"), "ops-*.jsonl").Select(Path.GetFileName).Order().ToArray();
        using var b = new Machine(t.Path, "PC", T0);

        Assert.Equal(new[] { "ops-2026-11.jsonl", "ops-2026-12.jsonl" }, files);
        Assert.Equal(before, Dump(b.Stack));
    }

    [Fact]
    public void A_failed_save_is_reported_kept_in_memory_and_written_when_saving_works_again()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "PC", T0);
        var problems = new List<string>();
        a.Storage.Problem += problems.Add;
        a.Stack.Capture("one");

        var file = Directory.GetFiles(Path.Combine(t.Path, "devices", "PC"), "ops-*.jsonl").Single();
        File.Delete(file);
        Directory.CreateDirectory(file); // the next append cannot open its file
        a.Stack.Capture("two (cannot be saved yet)");
        Assert.Single(problems);
        Assert.Equal(new[] { "two (cannot be saved yet)", "one" }, Titles(a.Stack.Inbox)); // still there in memory

        Directory.Delete(file);
        a.Stack.Capture("three");   // writing works again: the pending op is written first, then this one
        var (all, _) = new DevicesReader(t.Path).ReadAll();

        Assert.Equal(new[] { "two (cannot be saved yet)", "three" }, all.OrderBy(e => e.Seq).Select(e => e.Op.Title));
    }

    [Fact]
    public void Logs_written_before_format_2_have_no_clock_and_still_load()
    {
        using var t = new TempDir();
        var dir = Path.Combine(t.Path, "devices", "OLD");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "ops-2026-12.jsonl"),
            "{\"seq\":1,\"op\":{\"type\":\"Capture\",\"at\":\"2026-12-16T12:00:00Z\",\"id\":\"11111111-1111-1111-1111-111111111111\",\"title\":\"Old task\",\"notes\":\"\"}}\n" +
            "{\"seq\":2,\"op\":{\"type\":\"NowSolo\",\"at\":\"2026-12-16T12:01:00Z\",\"id\":\"11111111-1111-1111-1111-111111111111\"}}\n");

        using var a = new Machine(t.Path, "NEW", T0.AddDays(1));

        Assert.Equal(new[] { "Old task" }, Titles(a.Stack.Now));
    }

    // ---- several devices ----

    [Fact]
    public void A_second_device_sees_the_first_devices_queue_and_they_stay_in_step()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "LAPTOP", T0);
        var x = a.Stack.Capture("From the laptop");
        a.Stack.NowSolo(x.Id);

        using var b = new Machine(t.Path, "VM-1", T0.AddMinutes(5));
        Assert.Equal(new[] { "From the laptop" }, Titles(b.Stack.Now));

        var y = b.Stack.Capture("From the VM");
        b.Stack.NextUp(y.Id);
        a.Storage.SyncNow();

        Assert.Equal(new[] { "From the laptop", "From the VM" }, Titles(a.Stack));
        Assert.Equal(Dump(a.Stack), Dump(b.Stack));
    }

    [Fact]
    public void Changes_made_on_two_devices_at_the_same_time_merge_to_the_same_queue_on_both()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "LAPTOP", T0);
        using var b = new Machine(t.Path, "VM-1", T0);

        // Neither has seen the other's files yet (OneDrive has not synced).
        var x = a.Stack.Capture("A1"); a.Stack.NowSolo(x.Id); a.Stack.Capture("A2");
        var y = b.Stack.Capture("B1"); b.Stack.NowSolo(y.Id); b.Stack.Capture("B2");

        a.Storage.SyncNow(); b.Storage.SyncNow();

        Assert.Equal(Dump(a.Stack), Dump(b.Stack));
        Assert.Equal(2, a.Stack.Levels.Count);
        Assert.Equal(2, a.Stack.Inbox.Count);
    }

    [Fact]
    public void An_op_that_arrives_from_before_ops_already_applied_is_merged_in_order_on_every_device()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "LAPTOP", T0.AddMinutes(10)); // its clock is ahead
        using var b = new Machine(t.Path, "VM-1", T0);                   // behind, and has not seen A yet

        var x = a.Stack.Capture("A: written at 08:10");
        a.Stack.NowSolo(x.Id);
        var y = b.Stack.Capture("B: written at 08:00");               // older stamp than A's ops, but arrives later
        b.Stack.NowSolo(y.Id);

        a.Storage.SyncNow();   // A already applied newer ops: this forces a rebuild in merge order
        b.Storage.SyncNow();

        Assert.Equal(Dump(a.Stack), Dump(b.Stack));
        Assert.Equal(new[] { "A: written at 08:10", "B: written at 08:00" }, Titles(a.Stack));
    }

    [Fact]
    public void A_device_with_a_slow_clock_still_sorts_after_what_it_has_seen()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "LAPTOP", T0.AddHours(2)); // clock 2 h ahead
        var x = a.Stack.Capture("X"); a.Stack.NowSolo(x.Id);

        using var b = new Machine(t.Path, "VM-1", T0);               // clock 2 h behind, but sees A's ops at startup
        b.Stack.Done(x.Id);                                            // must happen AFTER X was pushed, despite the clock
        a.Storage.SyncNow();

        Assert.Equal(new[] { "X" }, Titles(a.Stack.History));
        Assert.Empty(a.Stack.Levels);
        Assert.Equal(Dump(a.Stack), Dump(b.Stack));
    }

    [Fact]
    public void Undo_on_one_device_shows_up_on_the_other()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "LAPTOP", T0);
        using var b = new Machine(t.Path, "VM-1", T0.AddMinutes(1));
        a.Stack.Capture("keep");
        a.Stack.Capture("oops");
        a.Stack.Undo();

        b.Storage.SyncNow();

        Assert.Equal(new[] { "keep" }, Titles(b.Stack.Inbox));
        Assert.Equal(Dump(a.Stack), Dump(b.Stack));
    }

    [Fact]
    public void Undo_does_not_undo_what_the_other_device_did_meanwhile()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "LAPTOP", T0);
        var x = a.Stack.Capture("X"); var y = a.Stack.Capture("Y");
        using var b = new Machine(t.Path, "VM-1", T0.AddMinutes(1));

        a.Stack.NowSolo(x.Id);        // A's last action
        b.Stack.Done(y.Id);           // B finishes Y meanwhile
        a.Storage.SyncNow(); b.Storage.SyncNow();
        a.Stack.Undo();               // A undoes its own move of X, nothing else
        b.Storage.SyncNow();

        Assert.Equal(new[] { "X" }, Titles(b.Stack.Inbox));
        Assert.Equal(new[] { "Y" }, Titles(b.Stack.History));
        Assert.Equal(Dump(a.Stack), Dump(b.Stack));
    }

    [Fact]
    public void Two_devices_filling_the_same_level_at_once_end_up_with_no_level_over_three_and_the_same_queue()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "LAPTOP", T0);
        var items = new[] { "T1", "T2", "T3", "T4", "T5" }.Select(n => a.Stack.Capture(n)).ToArray();
        a.Stack.NowSolo(items[0].Id);
        using var b = new Machine(t.Path, "VM-1", T0.AddMinutes(1));

        a.Stack.NowParallel(items[1].Id); a.Stack.NowParallel(items[2].Id);  // #1 now has 3 on A
        b.Stack.NowParallel(items[3].Id); b.Stack.NowParallel(items[4].Id);  // and B filled it differently
        a.Storage.SyncNow(); b.Storage.SyncNow();

        Assert.Equal(Dump(a.Stack), Dump(b.Stack));
        Assert.All(a.Stack.Levels, l => Assert.InRange(l.Count, 1, WorkStack.MaxPerLevel));
        Assert.Equal(5, a.Stack.Levels.Sum(l => l.Count)); // nobody's task was lost
    }

    [Fact]
    public void Syncing_when_nothing_changed_does_not_touch_the_queue()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "LAPTOP", T0);
        using var b = new Machine(t.Path, "VM-1", T0.AddMinutes(1));
        a.Stack.Capture("X");
        b.Storage.SyncNow();
        int changes = 0;
        b.Stack.Changed += () => changes++;

        b.Storage.SyncNow(); b.Storage.SyncNow();

        Assert.Equal(0, changes);
    }

    [Fact]
    public void Local_changes_not_yet_on_disk_survive_a_rebuild_triggered_by_another_device()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "LAPTOP", T0.AddMinutes(10));
        using var b = new Machine(t.Path, "VM-1", T0);
        var file = Path.Combine(t.Path, "devices", "LAPTOP");
        a.Stack.Capture("saved");
        var month = Directory.GetFiles(file, "ops-*.jsonl").Single();
        File.Delete(month); Directory.CreateDirectory(month);          // A's disk write fails from now on
        a.Stack.Capture("only in memory");
        b.Stack.Capture("older op from B");                             // forces A to rebuild from the merged log

        a.Storage.SyncNow();

        Assert.Equal(3, a.Stack.Inbox.Count);
        Assert.Contains("only in memory", Titles(a.Stack.Inbox));
    }

    [Fact]
    public void The_file_watcher_delivers_another_devices_change_without_a_manual_sync()
    {
        using var t = new TempDir();
        var changed = new ManualResetEventSlim();
        using var a = new Machine(t.Path, "LAPTOP", T0, watch: true);
        using var b = new Machine(t.Path, "VM-1", T0.AddMinutes(1), watch: true);
        b.Stack.Changed += () => changed.Set();

        a.Stack.Capture("appears on its own");

        Assert.True(changed.Wait(TimeSpan.FromSeconds(10)), "the other device's change was not picked up");
        Assert.Equal(new[] { "appears on its own" }, Titles(b.Stack.Inbox));
    }

    [Fact]
    public void Each_device_only_ever_writes_its_own_folder()
    {
        using var t = new TempDir();
        using var a = new Machine(t.Path, "LAPTOP", T0);
        using var b = new Machine(t.Path, "VM-1", T0.AddMinutes(1));
        a.Stack.Capture("from A"); b.Stack.Capture("from B");
        a.Storage.SyncNow(); b.Storage.SyncNow();

        var perDevice = Directory.GetDirectories(Path.Combine(t.Path, "devices"))
            .ToDictionary(d => Path.GetFileName(d), d => File.ReadAllText(Directory.GetFiles(d, "ops-*.jsonl").Single()));

        Assert.Equal(new[] { "LAPTOP", "VM-1" }, perDevice.Keys.Order());
        Assert.Contains("from A", perDevice["LAPTOP"]); Assert.DoesNotContain("from B", perDevice["LAPTOP"]);
        Assert.Contains("from B", perDevice["VM-1"]); Assert.DoesNotContain("from A", perDevice["VM-1"]);
    }

    [Fact]
    public void Device_names_that_are_not_valid_folder_names_are_made_safe()
    {
        using var t = new TempDir();
        var log = new FileOpLog(t.Path, @"my:pc/1");
        log.Initialize();

        Assert.Equal("my_pc_1", Path.GetFileName(log.DeviceDirectory));
    }
}

public class SharedEditTests
{
    [Fact]
    public void A_title_fixed_on_one_device_is_fixed_on_the_other()
    {
        using var t = new TempDir();
        var time = new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc);
        var loc = new StorageLocation(t.Path, StorageKind.Custom, "test");
        var sa = new WorkStack { Clock = () => time = time.AddSeconds(1) };
        var sb = new WorkStack { Clock = () => time = time.AddSeconds(1) };
        using var a = QueueStorage.Open(sa, loc, "LAPTOP", watch: false, utcNow: () => time);
        using var b = QueueStorage.Open(sb, loc, "VM-1", watch: false, utcNow: () => time);

        var x = sa.Capture("A typo hre");
        b.SyncNow();
        sb.Edit(x.Id, "A typo here");
        a.SyncNow();

        Assert.Equal("A typo here", sa.Inbox[0].Title);
    }
}

public class SharedNumberingTests
{
    [Fact]
    public void Two_machines_capturing_at_once_end_up_with_the_same_unique_numbers()
    {
        using var t = new TempDir();
        var t0 = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        DateTime ta = t0, tb = t0;
        var a = new WorkStack { Clock = () => ta = ta.AddSeconds(1) };
        var b = new WorkStack { Clock = () => tb = tb.AddSeconds(1) };
        using var sa = QueueStorage.Open(a, new StorageLocation(t.Path, StorageKind.Custom, "test"), "PC-A", null, false, () => ta);
        using var sb = QueueStorage.Open(b, new StorageLocation(t.Path, StorageKind.Custom, "test"), "PC-B", null, false, () => tb);

        a.Capture("from A"); b.Capture("from B"); // neither has seen the other: both claim 1
        sa.SyncNow(); sb.SyncNow();

        string Numbers(WorkStack s) => string.Join(",", s.Inbox.OrderBy(i => i.Title).Select(i => $"{i.Title}={i.Number}"));
        Assert.Equal(Numbers(a), Numbers(b));
        Assert.Equal(2, a.Inbox.Select(i => i.Number).Distinct().Count());
    }
}
