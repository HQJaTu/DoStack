using System.IO;
using System.Text.Json;
using System.Windows;

namespace DoStack.App;

/// <summary>Machine-specific panel placement (SPEC §6.2: window positions stay in %LOCALAPPDATA%, not OneDrive).</summary>
internal sealed class WindowSettings
{
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; } = 420;
    public double Height { get; set; } = 620;
    public bool Pinned { get; set; }

    private static string PathFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorkQueue", "window.json");

    public bool HasPosition => !double.IsNaN(Left) && !double.IsNaN(Top);

    public static WindowSettings Load()
    {
        try { return JsonSerializer.Deserialize<WindowSettings>(File.ReadAllText(PathFile)) ?? new(); }
        catch { return new(); } // missing or corrupt: fall back to defaults, never fail startup
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathFile)!);
            File.WriteAllText(PathFile, JsonSerializer.Serialize(this));
        }
        catch { /* placement is a convenience; ignore I/O errors */ }
    }

    /// <summary>True if enough of the saved rectangle is visible on the current monitors (a monitor may have been unplugged).</summary>
    public bool IsOnScreen()
    {
        if (!HasPosition) return false;
        var saved = new Rect(Left, Top, Width, Height);
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                              SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        saved.Intersect(screen);
        return !saved.IsEmpty && saved.Width >= 120 && saved.Height >= 60;
    }
}
