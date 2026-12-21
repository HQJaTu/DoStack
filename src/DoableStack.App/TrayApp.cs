using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Forms;
using DoableStack.Core;
using DoableStack.Infrastructure;
using DoableStack.Infrastructure.Agent;

namespace DoableStack.App;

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
    private QueueStorage? _storage; // not readonly: Delete all my data closes it early
    // The tray tooltip and every balloon's title.
    private const string AppName = "DoableStack";
    private AgentPipeServer? _agent;
    private readonly List<string> _startupMessages = new();
    private DateTime _lastProblemBalloon = DateTime.MinValue;

    public TrayApp()
    {
        // Restore the queue before any window looks at it (SPEC §6.2).
        _appSettings = _settingsStore.Load();
        _location = StorageResolver.Resolve(_appSettings, _oneDrive, _localAppData);
        _storage = OpenStorage();
        if (_location.Warning is not null) _startupMessages.Add(_location.Warning);
        else if (_location.Kind == StorageKind.Local)
            _startupMessages.Add($"No signed-in OneDrive was found, so your stack is saved only on this PC ({_location.Root}).");

        Theme.Start(Themes.Parse(_appSettings.Theme)); // before any window is created
        _capture = new CaptureWindow(_stack);
        _flyout = new FlyoutWindow(_stack);
        _flyout.SettingsRequested += OpenSettings;
        _flyout.AddRequested += () => _capture.ShowCapture();
        _flyout.ExitRequested += () => System.Windows.Application.Current.Shutdown();
        _capture.CommandEntered += OnCommand;

        // Claude Code's door (SPEC §7.4): tasks arrive on a pipe while we run, or in the spool folder while we did not.
        DrainSpool();
        _agent = new AgentPipeServer(r => System.Windows.Application.Current.Dispatcher.Invoke(() => AgentActions.Handle(_stack, r)));

        _icon = new NotifyIcon { Icon = AppIcon.Tray(), Visible = true, Text = AppName };
        _icon.MouseClick += OnIconClick;
        _icon.ContextMenuStrip = TrayMenu();

        // hidden message-only window for WM_HOTKEY
        _msgWindow = new HwndSource(new HwndSourceParameters("DoableStackHotkeys") { ParentWindow = new IntPtr(-3) /* HWND_MESSAGE */ });
        _msgWindow.AddHook(WndProc);
        Register(IdCapture, Native.MOD_WIN | Native.MOD_ALT, (uint)Keys.Q, "Win+Alt+Q (new task)");
        Register(IdFlyout, Native.MOD_WIN | Native.MOD_SHIFT, (uint)Keys.Q, "Win+Shift+Q (stack)");

        _stack.Changed += UpdateTooltip;
        UpdateTooltip();

        foreach (var m in _startupMessages) _icon.ShowBalloonTip(8000, AppName, m, ToolTipIcon.Warning);

        // Monthly compaction (SPEC §6.5), once the message loop runs: the disk work is off the UI thread, the rest is quick.
        System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() => _ = CompactIfDue()));
    }

    private QueueStorage? OpenStorage()
    {
        try
        {
            // Other devices' changes arrive on watcher/timer threads; the stack belongs to the UI thread.
            var storage = QueueStorage.Open(_stack, _location, Environment.MachineName,
                post: a => System.Windows.Application.Current.Dispatcher.BeginInvoke(a));
            storage.Problem += ShowProblem;
            if (storage.Notice is not null) _startupMessages.Add(storage.Notice);
            return storage;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Keep running so the user can fix the folder in Settings, but say loudly that nothing is saved.
            _startupMessages.Add($"Could not open your stack in {_location.Root}: {ex.Message}\nChanges are NOT being saved. Open Settings to choose another folder.");
            return null;
        }
    }

    private void DrainSpool()
    {
        var spooled = new Spool(Spool.DefaultFolder(_localAppData))
            .Drain(r => { AgentActions.Handle(_stack, AgentRequest.ForAdd(r)); return true; });
        if (spooled > 0)
            _startupMessages.Add($"{spooled} task{(spooled == 1 ? " was" : "s were")} added to the Inbox from Claude Code while DoableStack was not running.");
    }

    private void OnCommand(AppCommand c)
    {
        if (c == AppCommand.Exit) System.Windows.Application.Current.Shutdown();
        else if (c == AppCommand.Restart) Restart();
        else if (c == AppCommand.Compact) _ = CompactAndTell();
    }

    private void OnIconClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) _flyout.Toggle();
        else if (e.Button == MouseButtons.Middle) _capture.ShowCapture();
    }

    private ContextMenuStrip TrayMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("New task  (Win+Alt+Q)", null, (_, _) => _capture.ShowCapture());
        menu.Items.Add("Open stack  (Win+Shift+Q)", null, (_, _) => _flyout.Toggle());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Settings…", null, (_, _) => OpenSettings());
        menu.Items.Add("Exit", null, (_, _) => System.Windows.Application.Current.Shutdown());
        return menu;
    }

    // At startup, say something only when compaction failed or has something to report.
    private async Task CompactIfDue()
    {
        var r = await Compact(onlyIfDue: true);
        if (r.Failed || (r.Ran && r.Note is not null)) _icon.ShowBalloonTip(8000, AppName, r.Summary, r.Failed ? ToolTipIcon.Warning : ToolTipIcon.Info);
    }

    private Task<CompactionResult> Compact(bool onlyIfDue) =>
        _storage?.CompactAsync(onlyIfDue) ?? Task.FromResult(CompactionResult.Failure("Your stack is not being saved, so there is nothing to compact."));

    // /compact typed in the New task box: always say what happened.
    private async Task CompactAndTell()
    {
        var r = await Compact(onlyIfDue: false);
        _icon.ShowBalloonTip(8000, AppName, r.Summary, r.Failed ? ToolTipIcon.Warning : ToolTipIcon.Info);
    }

    // Saving a change failed (SPEC §9: never lose data silently). Throttled so a broken disk is not a balloon storm.
    private void ShowProblem(string message)
    {
        if (DateTime.UtcNow - _lastProblemBalloon < TimeSpan.FromSeconds(30)) return;
        _lastProblemBalloon = DateTime.UtcNow;
        _icon.ShowBalloonTip(8000, "DoableStack: change not saved", message, ToolTipIcon.Error);
    }

    private void OpenSettings()
    {
        var def = StorageResolver.Default(_oneDrive, _localAppData);
        var win = new SettingsWindow(_location, def, _appSettings, _settingsStore, async () => (await Compact(onlyIfDue: false)).Summary);
        win.ShowDialog();
        if (win.EraseRequested) EraseAllData();
        else if (win.DeleteOldRoot is not null) MoveAndDeleteOld(win.DeleteOldRoot);
        else if (win.RestartRequested) Restart();
    }

    // The user moved the data and chose not to keep a copy. Storage is closed first, its last writes copied over, and
    // only then is the old stack deleted, so no change is lost. Then the app restarts on the new folder.
    private void MoveAndDeleteOld(string oldRoot)
    {
        _agent?.Dispose(); _agent = null;
        _storage?.Dispose(); _storage = null;
        var newLocation = StorageResolver.Resolve(_settingsStore.Load(), _oneDrive, _localAppData);
        try
        {
            StorageMover.CopyChanged(oldRoot, newLocation.Root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Windows.MessageBox.Show($"Your latest changes could not be copied to the new folder, so the old folder was NOT deleted:\n{oldRoot}\n\n{ex.Message}",
                AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
            Restart();
            return;
        }
        var result = DataEraser.EraseStack(oldRoot);
        if (!result.Complete)
            System.Windows.MessageBox.Show("Some files in the old folder could not be deleted, so delete them by hand:\n\n" + string.Join("\n", result.Problems.Take(10)),
                AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
        Restart();
    }

    // Settings → Delete all my data (PRIVACY.md §8). Storage is closed first so nothing is written back afterwards.
    private void EraseAllData()
    {
        _agent?.Dispose(); _agent = null;
        _storage?.Dispose(); _storage = null;
        var result = DataEraser.Erase(_location.Root, AppFolders.Local(_localAppData));
        var message = result.Complete
            ? "All your DoableStack data was deleted. DoableStack will now close."
            : "Some files could not be deleted, so delete them by hand:\n\n" + string.Join("\n", result.Problems.Take(10)) + "\n\nDoableStack will now close.";
        System.Windows.MessageBox.Show(message, AppName, MessageBoxButton.OK, result.Complete ? MessageBoxImage.Information : MessageBoxImage.Warning);
        System.Windows.Application.Current.Shutdown();
    }

    // The new process asks this one to exit (--replace), so no tray icon is needed and the single-instance lock is handed over.
    private static void Restart()
    {
        var exe = Environment.ProcessPath!;
        var args = "--replace";
        if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
            args = $"\"{System.Reflection.Assembly.GetEntryAssembly()!.Location}\" --replace"; // started as `dotnet DoableStack.App.dll`
        Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
    }

    // Fail loudly if a hotkey is taken (SPEC §5.1); the tray menu always works as a fallback.
    private void Register(int id, uint mod, uint vk, string label)
    {
        if (!Native.RegisterHotKey(_msgWindow.Handle, id, mod | Native.MOD_NOREPEAT, vk))
        {
            var err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            _icon.ShowBalloonTip(6000, AppName, $"Hotkey {label} could not be registered (error {err}). Use the tray menu instead.", ToolTipIcon.Warning);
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

    // Tooltip: the app's name, then "Now: A · B", then "2 in Inbox" (SPEC §5.2). NotifyIcon.Text is limited to
    // 127 characters, so only the Now line is shortened and the name and the Inbox count always show.
    private const int TooltipMax = 127;

    private void UpdateTooltip()
    {
        var inbox = _stack.Inbox.Count > 0 ? $"\n{_stack.Inbox.Count} in Inbox" : "";
        var now = string.Join(" · ", _stack.Now.Select(x => x.Title));
        var nowLine = now.Length > 0 ? $"\nNow: {now}" : "";
        var room = TooltipMax - AppName.Length - inbox.Length;
        if (nowLine.Length > room) nowLine = nowLine[..(room - 1)] + "…";
        _icon.Text = AppName + nowLine + inbox;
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
