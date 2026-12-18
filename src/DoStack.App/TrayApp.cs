using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Forms;
using DoStack.Core;
using DoStack.Infrastructure;
using DoStack.Infrastructure.Agent;

namespace DoStack.App;

/// <summary>Owns the tray icon, the global hotkeys and the two windows (SPEC §5.1–5.4).</summary>
internal sealed class TrayApp : IDisposable
{
    private const int IdCapture = 1, IdFlyout = 2;
    private readonly WorkStack _stack = new();
    private readonly NotifyIcon _icon;
    private readonly HwndSource _msgWindow;
    private readonly CaptureWindow _capture;
    private readonly FlyoutWindow _flyout;
    private readonly SettingsStore _settingsStore = SettingsStore.ForCurrentUser();
    private readonly AppSettings _appSettings;
    private readonly IOneDriveSource _oneDrive = new WindowsOneDriveSource();
    private readonly string _localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private readonly StorageLocation _location;
    private readonly QueueStorage? _storage;
    private AgentPipeServer? _agent;
    private readonly List<string> _startupMessages = new();
    private DateTime _lastProblemBalloon = DateTime.MinValue;

    public TrayApp()
    {
        // Restore the queue before any window looks at it (SPEC §6.2). Data from before the rename to DoStack is copied
        // over once, before anything reads the new folders (SPEC §10.25).
        try { LegacyMigration.CopyLocalSettings(_localAppData); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { _startupMessages.Add($"Your settings could not be copied from the old WorkQueue folder: {ex.Message}"); }
        _appSettings = _settingsStore.Load();
        _location = StorageResolver.Resolve(_appSettings, _oneDrive, _localAppData);
        try
        {
            if (LegacyMigration.CopyData(_location, _localAppData) is string moved) _startupMessages.Add(moved);
            // Other devices' changes arrive on watcher/timer threads; the stack belongs to the UI thread.
            _storage = QueueStorage.Open(_stack, _location, Environment.MachineName,
                post: a => System.Windows.Application.Current.Dispatcher.BeginInvoke(a));
            _storage.Problem += ShowProblem;
            if (_storage.Notice is not null) _startupMessages.Add(_storage.Notice);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Keep running so the user can fix the folder in Settings, but say loudly that nothing is saved.
            _startupMessages.Add($"Could not open your stack in {_location.Root}: {ex.Message}\nChanges are NOT being saved. Open Settings to choose another folder.");
        }
        if (_location.Warning is not null) _startupMessages.Add(_location.Warning);
        else if (_location.Kind == StorageKind.Local)
            _startupMessages.Add($"OneDrive for Business was not found, so your stack is saved only on this PC ({_location.Root}).");

        Theme.Start(Themes.Parse(_appSettings.Theme)); // before any window is created
        _capture = new CaptureWindow(_stack);
        _flyout = new FlyoutWindow(_stack);
        _flyout.SettingsRequested += OpenSettings;
        _flyout.AddRequested += () => _capture.ShowCapture();
        _flyout.ExitRequested += () => System.Windows.Application.Current.Shutdown();
        _capture.CommandEntered += c =>
        {
            if (c == AppCommand.Exit) System.Windows.Application.Current.Shutdown();
            else if (c == AppCommand.Restart) Restart();
            else if (c == AppCommand.Compact) CompactAndTell();
        };

        // Claude Code's door (SPEC §7.4): tasks arrive on a pipe while we run, or in the spool folder while we did not.
        var spooled = new[] { Spool.DefaultFolder(_localAppData), Spool.LegacyFolder(_localAppData) }
            .Sum(f => new Spool(f).Drain(r => { AgentActions.Handle(_stack, AgentRequest.ForAdd(r)); return true; }));
        if (spooled > 0)
            _startupMessages.Add($"{spooled} task{(spooled == 1 ? " was" : "s were")} added to the Inbox from Claude Code while DoStack was not running.");
        _agent = new AgentPipeServer(r => System.Windows.Application.Current.Dispatcher.Invoke(() => AgentActions.Handle(_stack, r)));

        _icon = new NotifyIcon { Icon = AppIcon.Tray(), Visible = true, Text = "DoStack" };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) _flyout.Toggle();
            else if (e.Button == MouseButtons.Middle) _capture.ShowCapture();
        };
        var menu = new ContextMenuStrip();
        menu.Items.Add("New task  (Win+Alt+Q)", null, (_, _) => _capture.ShowCapture());
        menu.Items.Add("Open stack  (Win+Shift+Q)", null, (_, _) => _flyout.Toggle());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Settings…", null, (_, _) => OpenSettings());
        menu.Items.Add("Exit", null, (_, _) => System.Windows.Application.Current.Shutdown());
        _icon.ContextMenuStrip = menu;

        // hidden message-only window for WM_HOTKEY
        _msgWindow = new HwndSource(new HwndSourceParameters("DoStackHotkeys") { ParentWindow = new IntPtr(-3) /* HWND_MESSAGE */ });
        _msgWindow.AddHook(WndProc);
        Register(IdCapture, Native.MOD_WIN | Native.MOD_ALT, (uint)Keys.Q, "Win+Alt+Q (new task)");
        Register(IdFlyout, Native.MOD_WIN | Native.MOD_SHIFT, (uint)Keys.Q, "Win+Shift+Q (stack)");

        _stack.Changed += UpdateTooltip;
        UpdateTooltip();

        foreach (var m in _startupMessages) _icon.ShowBalloonTip(8000, "DoStack", m, ToolTipIcon.Warning);

        // Monthly compaction (SPEC §6.5), once the message loop runs: the disk work is off the UI thread, the rest is quick.
        System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(async () =>
        {
            var r = await Compact(onlyIfDue: true);
            if (r.Failed || (r.Ran && r.Note is not null)) _icon.ShowBalloonTip(8000, "DoStack", r.Summary, r.Failed ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }));
    }

    private Task<CompactionResult> Compact(bool onlyIfDue) =>
        _storage?.CompactAsync(onlyIfDue) ?? Task.FromResult(CompactionResult.Failure("Your stack is not being saved, so there is nothing to compact."));

    // /compact typed in the New task box: always say what happened.
    private async void CompactAndTell()
    {
        var r = await Compact(onlyIfDue: false);
        _icon.ShowBalloonTip(8000, "DoStack", r.Summary, r.Failed ? ToolTipIcon.Warning : ToolTipIcon.Info);
    }

    // Saving a change failed (SPEC §9: never lose data silently). Throttled so a broken disk is not a balloon storm.
    private void ShowProblem(string message)
    {
        if (DateTime.UtcNow - _lastProblemBalloon < TimeSpan.FromSeconds(30)) return;
        _lastProblemBalloon = DateTime.UtcNow;
        _icon.ShowBalloonTip(8000, "DoStack: change not saved", message, ToolTipIcon.Error);
    }

    private void OpenSettings()
    {
        var def = StorageResolver.Default(_oneDrive, _localAppData);
        var win = new SettingsWindow(_location, def, _appSettings, _settingsStore, async () => (await Compact(onlyIfDue: false)).Summary);
        win.ShowDialog();
        if (win.RestartRequested) Restart();
    }

    // The new process asks this one to exit (--replace), so no tray icon is needed and the single-instance lock is handed over.
    private static void Restart()
    {
        var exe = Environment.ProcessPath!;
        var args = "--replace";
        if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
            args = $"\"{System.Reflection.Assembly.GetEntryAssembly()!.Location}\" --replace"; // started as `dotnet DoStack.App.dll`
        Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
    }

    // Fail loudly if a hotkey is taken (SPEC §5.1); the tray menu always works as a fallback.
    private void Register(int id, uint mod, uint vk, string label)
    {
        if (!Native.RegisterHotKey(_msgWindow.Handle, id, mod | Native.MOD_NOREPEAT, vk))
        {
            var err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            _icon.ShowBalloonTip(6000, "DoStack", $"Hotkey {label} could not be registered (error {err}). Use the tray menu instead.", ToolTipIcon.Warning);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY)
        {
            handled = true;
            if (wParam.ToInt32() == IdCapture) _capture.ShowCapture();
            else if (wParam.ToInt32() == IdFlyout) _flyout.Toggle();
        }
        return IntPtr.Zero;
    }

    // Tooltip: "Now: A · B · 2 inbox" (SPEC §5.2); NotifyIcon.Text is limited to 63 chars.
    private void UpdateTooltip()
    {
        var now = string.Join(" · ", _stack.Now.Select(x => x.Title));
        var text = (now.Length > 0 ? $"Now: {now}" : "DoStack") + (_stack.Inbox.Count > 0 ? $" · {_stack.Inbox.Count} inbox" : "");
        _icon.Text = text.Length > 63 ? text[..62] + "…" : text;
    }

    public void Dispose()
    {
        Native.UnregisterHotKey(_msgWindow.Handle, IdCapture);
        Native.UnregisterHotKey(_msgWindow.Handle, IdFlyout);
        _agent?.Dispose();
        _storage?.Dispose(); // last chance to write anything still pending
        _msgWindow.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
    }
}
