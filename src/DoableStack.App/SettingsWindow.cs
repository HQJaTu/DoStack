using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DoableStack.Infrastructure;

namespace DoableStack.App;

/// <summary>Settings: where the data is stored. Changing it copies the data to the new folder, asks whether the old
/// folder keeps a copy or is deleted, and asks the app to restart so it reads from there. Also runs compaction on demand (SPEC §6.5), the
/// mouse way to do what /compact does.</summary>
internal sealed class SettingsWindow : Window
{
    private readonly StorageLocation _current;
    private readonly StorageLocation _default;
    private readonly AppSettings _settings;
    private readonly SettingsStore _store;
    private readonly TextBox _path = new();
    private readonly Dictionary<ThemeChoice, RadioButton> _themes = new();
    private readonly Func<Task<string>> _compact;
    private readonly Button _compactButton = new() { Content = "Compact now", Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _compactResult = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };

    public bool RestartRequested { get; private set; }

    /// <summary>The old data folder, when the user chose to delete it after the move; the app deletes it once its
    /// storage is closed, so its last writes cannot land there afterwards.</summary>
    public string? DeleteOldRoot { get; private set; }

    /// <summary>The user confirmed "Delete all my data"; the app does it once this window is closed.</summary>
    public bool EraseRequested { get; private set; }

    public SettingsWindow(StorageLocation current, StorageLocation defaultLocation, AppSettings settings, SettingsStore store,
        Func<Task<string>> compact)
    {
        _current = current; _default = defaultLocation; _settings = settings; _store = store; _compact = compact;

        Title = "DoableStack settings"; Icon = AppIcon.Window();
        Width = 620; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; ShowInTaskbar = true;

        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(Heading("Appearance"));
        var look = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        var chosen = Themes.Parse(settings.Theme);
        foreach (var (choice, label) in new[] { (ThemeChoice.System, "Follow Windows"), (ThemeChoice.Light, "Light"), (ThemeChoice.Dark, "Dark") })
        {
            var rb = new RadioButton { Content = label, IsChecked = choice == chosen, Margin = new Thickness(0, 0, 18, 0), GroupName = "theme" };
            rb.Checked += (_, _) => Theme.Set(choice); // preview at once; Cancel puts the saved choice back
            _themes[choice] = rb; look.Children.Add(rb);
        }
        panel.Children.Add(look);
        panel.Children.Add(Heading("Data folder"));
        if (current.Warning is not null)
            panel.Children.Add(new TextBlock { Text = "⚠ " + current.Warning, Foreground = Brushes.DarkOrange, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

        panel.Children.Add(Text("Folder where your stack is stored:"));
        _path.Text = current.Root; // the folder in use, which is the default unless the user changed it
        _path.Padding = new Thickness(4);
        var browse = new Button { Content = "Browse…", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(6, 0, 0, 0) };
        browse.Click += (_, _) => Browse();
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(browse); row.Children.Add(_path);
        panel.Children.Add(row);

        panel.Children.Add(new TextBlock
        {
            Text = current.Description, // which OneDrive (or local folder) this is; the path itself is in the field
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Existing data is copied to the new folder; you then choose whether the old folder keeps a copy. " +
                   "Pick a folder inside your OneDrive folder to sync across devices. The app restarts to switch.",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14)
        });

        panel.Children.Add(Heading("Compaction"));
        panel.Children.Add(new TextBlock
        {
            Text = $"Removes finished tasks older than {DoableStack.Core.Retention.PurgeAfterDays} days (a short line about each is kept in the archive) " +
                   "and deletes old log files. It runs by itself once a month; you can also type /compact in the New task box.",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        });
        _compactButton.Click += async (_, _) => await CompactNow();
        panel.Children.Add(_compactButton);
        panel.Children.Add(_compactResult);
        panel.Children.Add(new Border { Height = 16 });

        panel.Children.Add(Heading("Your data"));
        panel.Children.Add(new TextBlock
        {
            Text = "Deletes your stack (every task, note and the archive) from the data folder, and this PC's settings. " +
                   "DoableStack then closes. Uninstalling does not do this.",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        });
        var erase = new Button { Content = "Delete all my data…", Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left };
        erase.Click += (_, _) => ConfirmErase();
        panel.Children.Add(erase);
        panel.Children.Add(new Border { Height = 16 });

        var useDefault = new Button { Content = "Reset to default", ToolTip = _default.Root, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
        useDefault.Click += (_, _) => _path.Text = _default.Root;
        var save = new Button { Content = "Save and restart", Padding = new Thickness(12, 4, 12, 4), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        save.Click += (_, _) => Save();
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 4, 12, 4), IsCancel = true };
        Closed += (_, _) => Theme.Set(Themes.Parse(_settings.Theme)); // not saved: back to the stored choice
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(useDefault); buttons.Children.Add(save); buttons.Children.Add(cancel);
        panel.Children.Add(buttons);

        Content = panel;
        Loaded += (_, _) => _path.Focus();
    }

    private void Browse()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the folder for the DoableStack data" };
        var start = Directory.Exists(_path.Text) ? _path.Text : Path.GetDirectoryName(_current.Root);
        if (start is not null && Directory.Exists(start)) dlg.InitialDirectory = start;
        if (dlg.ShowDialog(this) == true) _path.Text = dlg.FolderName;
    }

    private void Save()
    {
        var typed = _path.Text.Trim();
        string? custom;
        string target;
        try
        {
            custom = typed.Length == 0 || SamePath(typed, _default.Root) ? null : Path.GetFullPath(typed);
            target = custom ?? _default.Root;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            Error($"That is not a valid folder path: {ex.Message}");
            return;
        }

        if (SamePath(target, _current.Root))
        {
            // Same place: only the stored preference may change (for example "use default" that equals the custom folder).
            if (!Persist(custom)) return;
            DialogResult = true; Close();
            return;
        }

        var problem = StorageResolver.CheckWritable(target);
        if (problem is not null) { Error($"Cannot write to that folder:\n{problem}"); return; }

        if (!MoveTo(target) || !Persist(custom)) return;
        RestartRequested = true;
        DialogResult = true; Close();
    }

    /// <summary>Copies the stack to <paramref name="target"/>, or uses the data already there. False when the user
    /// declined or the copy failed, and nothing was changed.</summary>
    private bool MoveTo(string target)
    {
        try
        {
            if (StorageMover.HasData(target))
            {
                var use = MessageBox.Show(this,
                    $"{target}\nalready contains DoableStack data.\n\nUse that data as it is? Your current stack is NOT copied there; it stays in:\n{_current.Root}",
                    "Folder already has data", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                return use == MessageBoxResult.Yes;
            }
            if (StorageMover.Copy(_current.Root, target) == MoveOutcome.Copied && !KeepOldCopy())
                DeleteOldRoot = _current.Root;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error($"Copying the data failed, so nothing was changed:\n{ex.Message}");
            return false;
        }
    }

    // The user decides whether a copy stays behind; deleting it is the choice that needs the warning.
    private bool KeepOldCopy()
    {
        var keep = MessageBox.Show(this,
            $"Your stack was copied to the new folder.\n\nKeep a copy in the old folder too?\n{_current.Root}\n\n" +
            "Yes: the old folder keeps a copy, which DoableStack no longer updates or deletes.\nNo: delete it from the old folder.",
            "Keep a copy in the old folder?", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
        if (keep == MessageBoxResult.Yes) return true;
        var delete = MessageBox.Show(this,
            $"Delete your stack from the old folder?\n{_current.Root}\n\n" +
            "Every task, note and the archive there are deleted permanently once DoableStack restarts. Your stack itself is safe " +
            "in the new folder. Other files in the old folder are not touched." + SyncWarning(_current) +
            "\n\nNo keeps the copy.",
            "Delete the old copy", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        return delete != MessageBoxResult.Yes;
    }

    // DoableStack knows a folder syncs only when it is the detected OneDrive; a folder the user picked may or may not.
    private static string SyncWarning(StorageLocation where) => where.Kind switch
    {
        StorageKind.OneDrive => "\n\nThis folder is in OneDrive, so the stack is deleted on your other PCs too. " +
                                "Close DoableStack on those PCs first; one that is still running writes its tasks back.",
        StorageKind.Custom => "\n\nIf this folder syncs to your other PCs, the stack is deleted on them too. " +
                              "Close DoableStack on those PCs first; one that is still running writes its tasks back.",
        _ => "",
    };

    private void ConfirmErase()
    {
        var shared = SyncWarning(_current);
        var answer = MessageBox.Show(this,
            "Delete ALL your DoableStack data?\n\n" +
            $"Every task, note and the archive in\n{_current.Root}\nand this PC's DoableStack settings are deleted permanently. " +
            "Undo cannot bring them back." + shared + "\n\nDoableStack closes when it is done.",
            "Delete all my data", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;
        EraseRequested = true;
        DialogResult = true; Close();
    }

    private async Task CompactNow()
    {
        _compactButton.IsEnabled = false;
        _compactResult.Text = "Compacting…"; _compactResult.Visibility = Visibility.Visible;
        _compactResult.Text = await _compact();
        _compactButton.IsEnabled = true;
    }

    private bool Persist(string? custom)
    {
        try
        {
            _settings.StorageDirectory = custom;
            _settings.Theme = Themes.ToText(_themes.First(t => t.Value.IsChecked == true).Key);
            _store.Save(_settings);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error($"Could not save the settings:\n{ex.Message}");
            return false;
        }
    }

    private void Error(string message) => MessageBox.Show(this, message, "DoableStack settings", MessageBoxButton.OK, MessageBoxImage.Warning);

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private static TextBlock Heading(string s) => new() { Text = s, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) };
    private static TextBlock Text(string s) => new() { Text = s, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
}
