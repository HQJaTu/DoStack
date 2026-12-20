namespace DoStack.Infrastructure.Tests;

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
        var root = t.Sub("OneDrive", "Apps", "DoStack"); var local = t.Sub("Local", "DoStack");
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
        var root = t.Sub("Documents"); var local = t.Sub("Local", "DoStack");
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
        var local = t.Sub("Local", "DoStack");
        Write(Path.Combine(local, "settings.json"));
        Write(Path.Combine(local, "bin", "ds.exe"));

        DataEraser.Erase(t.Sub("OneDrive", "Apps", "DoStack"), local);

        Assert.False(File.Exists(Path.Combine(local, "settings.json")));
        Assert.True(File.Exists(Path.Combine(local, "bin", "ds.exe")));
    }

    [Fact]
    public void An_old_stack_in_the_local_data_folder_is_deleted_too()
    {
        using var t = new TempDir();
        var local = t.Sub("Local", "DoStack");
        Write(Path.Combine(local, "data", "devices", "PC1", "ops-2026-11.jsonl"));

        DataEraser.Erase(t.Sub("OneDrive", "Apps", "DoStack"), local);

        Assert.False(Directory.Exists(local));
    }

    [Fact]
    public void Missing_folders_are_not_a_problem()
    {
        using var t = new TempDir();

        var result = DataEraser.Erase(t.Sub("nowhere"), t.Sub("Local", "DoStack"));

        Assert.True(result.Complete);
    }
}
