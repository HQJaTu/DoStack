using System.IO;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DoableStack.App;

/// <summary>The app logo (doablestack.ico of the logo set in Directory.Build.props), embedded in the exe. The .ico holds 16 to 256 px, so Windows picks the sharp size for the screen's DPI.</summary>
internal static class AppIcon
{
    private const string ResourceName = "doablestack.ico";

    private static Stream Open() =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
        ?? throw new InvalidOperationException($"The embedded icon {ResourceName} is missing from the build.");

    /// <summary>For the tray: the size the notification area uses at the current DPI.</summary>
    public static System.Drawing.Icon Tray()
    {
        using var s = Open();
        return new System.Drawing.Icon(s, System.Windows.Forms.SystemInformation.SmallIconSize);
    }

    /// <summary>For WPF windows (title bar, taskbar, Alt+Tab).</summary>
    public static ImageSource Window()
    {
        using var s = Open();
        var frame = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames
            .OrderByDescending(f => f.PixelWidth).First();
        frame.Freeze();
        return frame;
    }
}
