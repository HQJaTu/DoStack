namespace DoableStack.Infrastructure.Tests;

public class DataEraserTests
{
    private static void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
    }

    [Fact]
    public void The_stack_and_the_local_settings_are_deleted_and_the_empty_folders_removed()
    {
        using var t = new TempDir();
        var root = t.Sub("OneDrive", "Apps", "DoableStack"); var local = t.Sub("Local", "DoableStack");
        Write(Path.Combine(root, "devices", "PC1", "ops-2026-12.jsonl"));
        Write(Path.Combine(root, "archive", "done-2026.jsonl"));
        Write(Path.Combine(root, "snapshot.json"));
        Write(Path.Combine(local, "settings.json"));
        Write(Path.Combine(local, "window.json"));
        Write(Path.Combine(local, "spool", "add-1.json"));

        var result = DataEraser.Erase(root, local);

        Assert.True(result.Complete);
        Assert.False(Directory.Exists(root));
        Assert.False(Directory.Exists(local));
    }

    [Fact]
    public void Other_files_in_a_folder_the_user_chose_are_left_alone()
    {
        using var t = new TempDir();
        var root = t.Sub("Documents"); var local = t.Sub("Local", "DoableStack");
        Write(Path.Combine(root, "devices", "PC1", "ops-2026-12.jsonl"));
        Write(Path.Combine(root, "snapshot.json"));
        Write(Path.Combine(root, "my-notes.txt"));
        Write(Path.Combine(root, "Projects", "plan.docx"));

        DataEraser.Erase(root, local);

        Assert.False(Directory.Exists(Path.Combine(root, "devices")));
        Assert.False(File.Exists(Path.Combine(root, "snapshot.json")));
        Assert.True(File.Exists(Path.Combine(root, "my-notes.txt")));
        Assert.True(File.Exists(Path.Combine(root, "Projects", "plan.docx")));
    }

    [Fact]
    public void The_command_line_tool_in_the_local_folder_is_kept()
    {
        using var t = new TempDir();
        var local = t.Sub("Local", "DoableStack");
        Write(Path.Combine(local, "settings.json"));
        Write(Path.Combine(local, "bin", "ds.exe"));

        DataEraser.Erase(t.Sub("OneDrive", "Apps", "DoableStack"), local);

        Assert.False(File.Exists(Path.Combine(local, "settings.json")));
        Assert.True(File.Exists(Path.Combine(local, "bin", "ds.exe")));
    }

    [Fact]
    public void An_old_stack_in_the_local_data_folder_is_deleted_too()
    {
        using var t = new TempDir();
        var local = t.Sub("Local", "DoableStack");
        Write(Path.Combine(local, "data", "devices", "PC1", "ops-2026-11.jsonl"));

        DataEraser.Erase(t.Sub("OneDrive", "Apps", "DoableStack"), local);

        Assert.False(Directory.Exists(local));
    }

    [Fact]
    public void Missing_folders_are_not_a_problem()
    {
        using var t = new TempDir();

        var result = DataEraser.Erase(t.Sub("nowhere"), t.Sub("Local", "DoableStack"));

        Assert.True(result.Complete);
    }

    [Fact]
    public void Erasing_one_folder_deletes_only_its_stack()
    {
        using var t = new TempDir();
        var old = t.Sub("Old"); var local = t.Sub("Local", "DoableStack");
        Write(Path.Combine(old, "devices", "PC1", "ops-2026-12.jsonl"));
        Write(Path.Combine(old, "snapshot.json"));
        Write(Path.Combine(old, "my-notes.txt"));
        Write(Path.Combine(local, "settings.json"));

        var result = DataEraser.EraseStack(old);

        Assert.True(result.Complete);
        Assert.False(Directory.Exists(Path.Combine(old, "devices")));
        Assert.True(File.Exists(Path.Combine(old, "my-notes.txt")));
        Assert.True(File.Exists(Path.Combine(local, "settings.json")));
    }

    [Fact]
    public void Changes_written_to_the_old_folder_after_the_copy_are_copied_over()
    {
        using var t = new TempDir();
        var from = t.Sub("Old"); var to = t.Sub("New");
        var ops = Path.Combine(from, "devices", "PC1", "ops-2026-12.jsonl");
        Write(ops);
        Write(Path.Combine(from, "snapshot.json"));
        StorageMover.Copy(from, to);

        File.AppendAllText(ops, "\nlast change");
        File.SetLastWriteTimeUtc(ops, DateTime.UtcNow.AddMinutes(1));
        var copied = StorageMover.CopyChanged(from, to);

        Assert.Equal(1, copied);
        Assert.Equal(File.ReadAllText(ops), File.ReadAllText(Path.Combine(to, "devices", "PC1", "ops-2026-12.jsonl")));
    }
}
