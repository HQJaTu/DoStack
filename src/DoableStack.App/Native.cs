using System.Runtime.InteropServices;
using System.Text;

namespace DoableStack.App;

internal static partial class Native
{
    public const int WM_HOTKEY = 0x0312;
    public const uint MOD_ALT = 1, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

    // LibraryImport generates the marshalling at build time; it needs AllowUnsafeBlocks in the project. Win32 BOOL is
    // four bytes, so every bool says so. GetWindowText stays on DllImport: LibraryImport cannot marshal a StringBuilder.
    [LibraryImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnregisterHotKey(IntPtr h, int id);
    [LibraryImport("user32.dll")] public static partial IntPtr GetForegroundWindow();
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    /// <summary>True if the window belongs to this app (for example the panel the user just clicked "Add" in).</summary>
    public static bool IsOwn(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        // 0 means the window is gone; pid is then 0 too, which is never this process.
        _ = GetWindowThreadProcessId(hwnd, out var pid);
        return pid == (uint)Environment.ProcessId;
    }

    public static (string Process, string Title) Describe(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return ("", "");
        var sb = new StringBuilder(512);
        // Context for a new task, nothing more: a window that is gone or has no title gives empty text.
        _ = GetWindowText(hwnd, sb, sb.Capacity);
        _ = GetWindowThreadProcessId(hwnd, out var pid);
        string name = "";
        try { name = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { /* the process has exited: no name */ }
        return (name, sb.ToString());
    }
}
