using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using DoStack.Core;

namespace DoStack.App;

/// <summary>The daily-driver panel (SPEC §5.4): #1 NOW, #2 NEXT, the rest of the stack, Waiting, Inbox.
/// Same keys for Inbox and stack rows: 1 Now solo · 2 Now parallel · 3 Next (Shift+3 join Next) · 4 Bottom ·
/// D done (Shift+D whole level) · W waiting · Del drop · Alt+↑/↓ move · Ctrl+Z undo · Ctrl+, settings · Ctrl+Q quit · Esc close.</summary>
internal sealed class FlyoutWindow : Window
{
    private enum HeaderKind { None, Now, Next, Stack, Waiting, Inbox }

    private sealed record Row(string Text, WorkItem? Item, int Level = -1, bool Header = false, HeaderKind Kind = HeaderKind.None)
    {
        /// <summary>The short name shown at the right of a task row ("T17"); commands accept it.</summary>
        public string Tag => Item is null ? "" : $"T{Item.Number}";
    }

    /// <summary>What dropping at the current mouse position would do, and where to draw the indicator (list coordinates).</summary>
    private sealed record DropPlan(Func<WorkItem, PlaceResult> Run, Rect Indicator, bool Line, int FullLevel = 0, bool AsksWho = false);

    private const string DragFormat = "DoStack.TaskId";

    private readonly WorkStack _stack;
    private readonly ListBox _list = new();
    private readonly TextBlock _status = new();
    private readonly WindowSettings _settings = WindowSettings.Load();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly ToggleButton _pin = new();
    private readonly System.Windows.Shapes.Rectangle _dropBox = new();
    private Point _dragStart;
    private Row? _dragRow;
    private bool _modal, _restoring;

    /// <summary>Raised on Ctrl+Q: quitting must not need the tray icon (SPEC §9).</summary>
    public event Action? ExitRequested;

    /// <summary>Raised on Ctrl+, (the usual Settings shortcut).</summary>
    public event Action? SettingsRequested;

    /// <summary>Raised by the "+ New task" button and the N key: the host opens the New task box.</summary>
    public event Action? AddRequested;

    public FlyoutWindow(WorkStack stack)
    {
        _stack = stack;
        // Movable and resizable (a fixed bottom-right spot collides with notification toasts).
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize; ShowInTaskbar = false; Topmost = true;
        MinWidth = 300; MinHeight = 200;
        Width = _settings.Width; Height = _settings.Height; WindowStartupLocation = WindowStartupLocation.Manual;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 28, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
        });
        SetResourceReference(BackgroundProperty, "Ds.Window");
        SetResourceReference(BorderBrushProperty, "Ds.Border"); BorderThickness = new Thickness(1);

        _list.Background = Brushes.Transparent; _list.BorderThickness = new Thickness(0); _list.SetResourceReference(ForegroundProperty, "Ds.Text");
        _list.FontSize = 14; _list.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _list.ItemContainerStyle = ContainerStyle();
        _list.ItemTemplate = RowTemplate();
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled); // rows fit the window; see RowTemplate

        _status.SetResourceReference(TextBlock.ForegroundProperty, "Ds.Dim"); _status.FontSize = 11; _status.Margin = new Thickness(12, 6, 12, 8);
        var title = new TextBlock { Text = "DoStack   ·   drag to move, edges to resize", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Ds.Dim");
        _pin.Content = "📌"; _pin.ToolTip = "Pin: keep the panel open when you click elsewhere";
        _pin.Background = Brushes.Transparent; _pin.SetResourceReference(ForegroundProperty, "Ds.Text"); _pin.BorderThickness = new Thickness(0);
        _pin.Width = 32; _pin.IsChecked = _settings.Pinned; _pin.Focusable = false;
        WindowChrome.SetIsHitTestVisibleInChrome(_pin, true); // clickable inside the draggable caption area
        _pin.Click += (_, _) => { _settings.Pinned = _pin.IsChecked == true; _settings.Save(); _list.Focus(); };
        var bar = new DockPanel { Height = 28 };
        bar.SetResourceReference(Panel.BackgroundProperty, "Ds.Bar");
        DockPanel.SetDock(_pin, Dock.Right);
        var add = new Button
        {
            Content = "＋ New task", ToolTip = "Add a new task to the Inbox  (N or +, or Win+Alt+Q from anywhere)", Focusable = false,
            Foreground = Brushes.White, BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 3, 4, 3), FontWeight = FontWeights.SemiBold
        };
        add.SetResourceReference(BackgroundProperty, "Ds.Accent");
        WindowChrome.SetIsHitTestVisibleInChrome(add, true);
        add.Click += (_, _) => AddRequested?.Invoke();
        DockPanel.SetDock(add, Dock.Right);
        bar.Children.Add(_pin); bar.Children.Add(add); bar.Children.Add(title);

        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        // The list sits in a grid with a transparent overlay that draws the drag-and-drop indicator (SPEC §5.4).
        _dropBox.IsHitTestVisible = false; _dropBox.Visibility = Visibility.Collapsed;
        _dropBox.HorizontalAlignment = HorizontalAlignment.Left; _dropBox.VerticalAlignment = VerticalAlignment.Top;
        var listHost = new Grid();
        listHost.Children.Add(_list); listHost.Children.Add(_dropBox);
        dock.Children.Add(bar); dock.Children.Add(_status); dock.Children.Add(listHost);
        Content = dock;

        _list.AllowDrop = true;
        _list.PreviewMouseLeftButtonDown += (_, e) => { _dragStart = e.GetPosition(_list); _dragRow = RowUnder(e.OriginalSource as DependencyObject); };
        _list.PreviewMouseLeftButtonUp += (_, e) =>
        {
            // _dragRow is still set only if the mouse did not travel far enough to start a drag, so this was a click.
            bool click = _dragRow is not null; _dragRow = null;
            if (click && LinkAt(e) is { } linked) { OpenLink(linked); e.Handled = true; }
        };
        _list.PreviewMouseRightButtonUp += (_, e) => ShowContextMenu(e);
        _list.PreviewMouseMove += (s, e) => { _list.Cursor = e.LeftButton == MouseButtonState.Released && LinkAt(e) is not null ? Cursors.Hand : null; OnDragMaybeStart(s, e); };
        _list.DragOver += OnDragOver;
        _list.DragLeave += (_, _) => _dropBox.Visibility = Visibility.Collapsed;
        _list.Drop += OnDrop;
        _list.MouseDoubleClick += (_, e) =>
        {
            if (RowUnder(e.OriginalSource as DependencyObject) is { Item: { } it }) EditItem(it);
        };

        // Remember where the user put it (debounced so dragging doesn't write on every pixel).
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SavePlacement(); };
        LocationChanged += (_, _) => QueueSave();
        SizeChanged += (_, _) => QueueSave();

        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => { if (IsVisible && !_modal && !_settings.Pinned) Hide(); };
        _stack.Changed += () => { if (IsVisible) Refresh(); };
    }

    // The title on the left, the task's short number dim on the right.
    private static DataTemplate RowTemplate()
    {
        var tag = new FrameworkElementFactory(typeof(TextBlock));
        tag.SetBinding(TextBlock.TextProperty, new Binding(nameof(Row.Tag)));
        tag.SetValue(DockPanel.DockProperty, Dock.Right);
        tag.SetValue(TextBlock.FontSizeProperty, 11.0);
        tag.SetValue(UIElement.OpacityProperty, 0.6); // inherits the row's text colour, so it stays readable on the selected row too
        tag.SetValue(FrameworkElement.MarginProperty, new Thickness(12, 0, 0, 0));
        tag.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var text = new FrameworkElementFactory(typeof(TextBlock)) { Name = "title" };
        text.SetBinding(TextBlock.TextProperty, new Binding(nameof(Row.Text)));
        // A long title is cut with "…" instead of widening the list, so the number at the right is always in view.
        text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        text.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(Row.Text)));
        var dock = new FrameworkElementFactory(typeof(DockPanel));
        dock.AppendChild(tag); dock.AppendChild(text);
        return new DataTemplate { VisualTree = dock };
    }

    // Plain row template: no theme hover/focus chrome. Only the selected row is highlighted, and
    // section headers are inert (not selectable, not clickable, no focus rectangle) and dimmed.
    private static Style ContainerStyle()
    {
        var border = new FrameworkElementFactory(typeof(Border)) { Name = "bd" };
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.PaddingProperty, new Thickness(12, 5, 12, 5));
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = border };
        var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Ds.Accent"), "bd"));
        selected.Setters.Add(new Setter(TextElement.ForegroundProperty, Brushes.White, "bd")); // the light look has dark text elsewhere
        template.Triggers.Add(selected);
        // Declared after `selected` so it wins: a header is never painted as selected, however it got selected.
        var headerPlain = new DataTrigger { Binding = new Binding(nameof(Row.Header)), Value = true };
        headerPlain.Setters.Add(new Setter(Border.BackgroundProperty, Brushes.Transparent, "bd"));
        // The text too: `selected` makes it white, which vanishes on the light window (seen on "#1 NOW" in an empty list).
        headerPlain.Setters.Add(new Setter(TextElement.ForegroundProperty, new DynamicResourceExtension("Ds.Header"), "bd"));
        template.Triggers.Add(headerPlain);

        var s = new Style(typeof(ListBoxItem));
        s.Setters.Add(new Setter(Control.TemplateProperty, template));
        s.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
        var header = new DataTrigger { Binding = new Binding(nameof(Row.Header)), Value = true };
        header.Setters.Add(new Setter(UIElement.FocusableProperty, false));
        header.Setters.Add(new Setter(UIElement.IsHitTestVisibleProperty, false));
        header.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Ds.Header")));
        header.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
        s.Triggers.Add(header);
        return s;
    }

    public void Toggle() { if (IsVisible) Hide(); else ShowFlyout(); }

    private void ShowFlyout()
    {
        _restoring = true;
        if (_settings.IsOnScreen()) { Left = _settings.Left; Top = _settings.Top; Width = _settings.Width; Height = _settings.Height; }
        else // first run, or the saved monitor is gone: default to bottom-right, the user can drag it anywhere
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - Width - 12; Top = wa.Bottom - Height - 12;
        }
        _restoring = false;
        Refresh();
        Show(); Activate(); _list.Focus();
    }

    private void QueueSave()
    {
        if (_restoring || !IsVisible || WindowState != WindowState.Normal) return;
        _saveTimer.Stop(); _saveTimer.Start();
    }

    private void SavePlacement()
    {
        if (!IsVisible) return;
        _settings.Left = Left; _settings.Top = Top; _settings.Width = Width; _settings.Height = Height;
        _settings.Save();
    }

    private void Refresh()
    {
        var keep = (_list.SelectedItem as Row)?.Item?.Id;
        var rows = new List<Row>();
        void Section(string title, HeaderKind kind) => rows.Add(new Row(title, null, Header: true, Kind: kind));

        Section($"#1 NOW   {_stack.Now.Count}/{WorkStack.MaxPerLevel}", HeaderKind.Now);
        if (_stack.Levels.Count == 0)
            rows.Add(new Row(_stack.Inbox.Count > 0
                ? "   (nothing yet: put an Inbox item here with 1 or 2)"
                : "   (empty: click ＋ New task, or press Win+Alt+Q anywhere)", null, Header: true, Kind: HeaderKind.Now));
        for (int i = 0; i < _stack.Levels.Count; i++)
        {
            if (i == 1) Section("#2 NEXT", HeaderKind.Next);
            if (i == 2) Section("STACK", HeaderKind.Stack);
            var lv = _stack.Levels[i];
            for (int k = 0; k < lv.Count; k++)
            {
                var prefix = i >= 2 ? $"#{i + 1}  " : "";
                var bar = lv.Count > 1 ? "┃ " : "  ";
                rows.Add(new Row($"{prefix}{bar}{lv[k].Title}{LinkMark(lv[k])}", lv[k], i));
            }
        }
        if (_stack.Waiting.Count > 0)
        {
            Section($"WAITING   {_stack.Waiting.Count}", HeaderKind.Waiting);
            foreach (var w in _stack.Waiting) rows.Add(new Row($"  ⏸ {w.Title}{LinkMark(w)}  —  {w.WaitingOn}", w));
        }
        Section($"📥 INBOX   {_stack.Inbox.Count}", HeaderKind.Inbox);
        foreach (var x in _stack.Inbox) rows.Add(new Row($"  {(x.LowPriority ? "⬇ " : "")}{x.Title}{LinkMark(x)}", x)); // ⬇ = captured as "later" (Claude Code /ds-later)

        _list.ItemsSource = rows;
        var sel = rows.FirstOrDefault(r => r.Item?.Id == keep) ?? rows.FirstOrDefault(r => r.Item is not null);
        _list.SelectedItem = sel;
        _status.Text = "1 Now solo · 2 Now parallel · 3 Next · 4 Bottom · D done · W wait · Del drop · N or + add · E edit · click link or O to open · Alt+↑↓ move · drag to place · Ctrl+Z undo · Ctrl+, settings · Ctrl+Q quit · right-click for a menu · Esc close";
        _status.TextWrapping = TextWrapping.Wrap;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var row = _list.SelectedItem as Row;
        var item = row?.Item;

        e.Handled = true;
        if (key == Key.Escape) { Hide(); return; }
        if (ctrl && key == Key.Z) { _stack.Undo(); return; }
        if ((key is Key.N or Key.OemPlus or Key.Add) && !ctrl && !alt) { AddRequested?.Invoke(); return; }
        if (ctrl && key == Key.Q) { Hide(); ExitRequested?.Invoke(); return; }
        if (ctrl && key == Key.OemComma) { Hide(); SettingsRequested?.Invoke(); return; }
        if (alt && key is Key.Up or Key.Down && item is not null) { _stack.Move(item.Id, key == Key.Up ? -1 : 1); return; }
        if (key is Key.Up or Key.Down) { Step(key == Key.Up ? -1 : 1); return; }
        if (item is null) { e.Handled = false; return; }

        if (!RunOnItem(key, shift, row!, item)) e.Handled = false;
    }

    // The one place that maps an item command to its Core call; keys and the right-click menu both come here.
    private bool RunOnItem(Key key, bool shift, Row row, WorkItem item)
    {
        switch (key)
        {
            case Key.D1: Apply(_stack.NowSolo(item.Id), item, solo: true); break;
            case Key.D2: Apply(_stack.NowParallel(item.Id), item, solo: false); break;
            case Key.D3: Apply(shift ? _stack.JoinNext(item.Id) : _stack.NextUp(item.Id), item, solo: false); break;
            case Key.D4: Apply(_stack.Bottom(item.Id), item, solo: false); break;
            case Key.D when shift && row.Level >= 0: _stack.DoneLevel(row.Level); break;
            case Key.D: _stack.Done(item.Id); break;
            case Key.Delete: _stack.Drop(item.Id); break;
            case Key.E:
            case Key.F2: EditItem(item); break;
            case Key.O: OpenLink(item); break;
            case Key.W:
                var who = Ask("Waiting on whom?");
                if (!string.IsNullOrWhiteSpace(who)) _stack.Wait(item.Id, who.Trim());
                break;
            default: return false;
        }
        return true;
    }

    // Right-click menu (every entry also has a key, shown beside it). Right-clicking a row selects it first.
    private void ShowContextMenu(MouseButtonEventArgs e)
    {
        if (RowUnder(e.OriginalSource as DependencyObject) is { Item: not null } hit) _list.SelectedItem = hit;
        var row = _list.SelectedItem as Row;
        var item = RowUnder(e.OriginalSource as DependencyObject)?.Item is null ? null : row?.Item;

        var menu = new ContextMenu { PlacementTarget = _list, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        MenuItem Add(string header, string keys, Action run, bool enabled = true)
        {
            var mi = new MenuItem { Header = header, InputGestureText = keys, IsEnabled = enabled };
            mi.Click += (_, _) => run();
            menu.Items.Add(mi);
            return mi;
        }
        if (item is not null && row is not null)
        {
            Add("Now, alone", "1", () => RunOnItem(Key.D1, false, row, item));
            Add("Now, in parallel", "2", () => RunOnItem(Key.D2, false, row, item));
            Add("Next", "3", () => RunOnItem(Key.D3, false, row, item));
            Add("Join Next", "Shift+3", () => RunOnItem(Key.D3, true, row, item));
            Add("Bottom of the stack", "4", () => RunOnItem(Key.D4, false, row, item));
            menu.Items.Add(new Separator());
            Add("Done", "D", () => RunOnItem(Key.D, false, row, item));
            Add("Done, whole level", "Shift+D", () => RunOnItem(Key.D, true, row, item), row.Level >= 0);
            Add("Waiting on…", "W", () => RunOnItem(Key.W, false, row, item));
            Add("Drop", "Del", () => RunOnItem(Key.Delete, false, row, item));
            menu.Items.Add(new Separator());
            Add("Edit…", "E", () => RunOnItem(Key.E, false, row, item));
            Add("Open link", "O", () => RunOnItem(Key.O, false, row, item), LinkDetector.IsHttps(item.SourceLink));
            Add("Move up", "Alt+↑", () => _stack.Move(item.Id, -1));
            Add("Move down", "Alt+↓", () => _stack.Move(item.Id, 1));
            menu.Items.Add(new Separator());
        }
        Add("New task…", "N or +", () => AddRequested?.Invoke());
        Add("Undo", "Ctrl+Z", () => _stack.Undo());
        Add("Settings…", "Ctrl+,", () => { Hide(); SettingsRequested?.Invoke(); });
        Add("Quit DoStack", "Ctrl+Q", () => { Hide(); ExitRequested?.Invoke(); });

        // The menu takes focus from the panel; without this the panel would hide itself under the menu.
        _modal = true;
        menu.Closed += (_, _) => { _modal = false; _list.Focus(); };
        menu.IsOpen = true;
        e.Handled = true;
    }

    // Hard limit (SPEC §4.3): when a level is full, offer the recommended action instead of refusing silently.
    // #1 full: make the task #1 alone. Any other full level: give it its own level just below.
    private void Apply(PlaceResult result, WorkItem item, bool solo, int fullLevel = 0)
    {
        if (result != PlaceResult.LevelFull) return;
        var now = fullLevel == 0;
        _modal = true;
        var go = System.Windows.MessageBox.Show(this,
            now ? "#1 already has 3 tasks.\n\nMake this #1 alone? The current three move to #2 together."
                : $"#{fullLevel + 1} already has 3 tasks.\n\nPut this task in its own level just below it?",
            "Parallel limit", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
        _modal = false;
        if (go == MessageBoxResult.Yes) { if (now) _stack.NowSolo(item.Id); else _stack.PlaceBetween(item.Id, fullLevel + 1); }
        Activate(); _list.Focus();
    }

    // ---- drag and drop (SPEC §4.2, §5.4): onto a level = join, between levels = new level, headers = their action ----

    private Row? RowUnder(DependencyObject? source) =>
        (source is null ? null : ItemsControl.ContainerFromElement(_list, source) as ListBoxItem)?.DataContext as Row;

    private void OnDragMaybeStart(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragRow?.Item is null) return;
        var d = e.GetPosition(_list) - _dragStart;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var row = _dragRow; _dragRow = null;
        DragDrop.DoDragDrop(_list, new DataObject(DragFormat, row.Item!.Id.ToString()), DragDropEffects.Move);
        _dropBox.Visibility = Visibility.Collapsed;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var plan = e.Data.GetDataPresent(DragFormat) ? PlanDrop(e.GetPosition(_list)) : null;
        e.Effects = plan is null ? DragDropEffects.None : DragDropEffects.Move;
        if (plan is null) { _dropBox.Visibility = Visibility.Collapsed; return; }

        var blue = Color.FromRgb(0, 120, 215);
        _dropBox.Margin = new Thickness(plan.Indicator.Left, plan.Indicator.Top, 0, 0);
        _dropBox.Width = plan.Indicator.Width; _dropBox.Height = Math.Max(plan.Indicator.Height, 3);
        _dropBox.Fill = plan.Line ? new SolidColorBrush(blue) : new SolidColorBrush(Color.FromArgb(50, blue.R, blue.G, blue.B));
        _dropBox.Stroke = plan.Line ? null : new SolidColorBrush(blue);
        _dropBox.StrokeThickness = plan.Line ? 0 : 2;
        _dropBox.Visibility = Visibility.Visible;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        _dropBox.Visibility = Visibility.Collapsed;
        if (!e.Data.GetDataPresent(DragFormat) || !Guid.TryParse(e.Data.GetData(DragFormat) as string, out var id)) return;
        var item = _stack.Inbox.Concat(_stack.Waiting).Concat(_stack.Levels.SelectMany(l => l)).FirstOrDefault(x => x.Id == id);
        var plan = PlanDrop(e.GetPosition(_list));
        if (item is null || plan is null) return;

        if (plan.AsksWho)
        {
            // The Ask dialog is modal and must not run inside the drop callback of the drag loop.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var who = Ask("Waiting on whom?");
                if (!string.IsNullOrWhiteSpace(who)) _stack.Wait(item.Id, who.Trim());
            }));
            return;
        }
        var result = plan.Run(item);
        Dispatcher.BeginInvoke(new Action(() => Apply(result, item, solo: false, plan.FullLevel)));
    }

    /// <summary>Works out the action for a mouse position from the row geometry (section headers are not hit-testable,
    /// so this does not rely on hit testing). Null means "cannot drop here".</summary>
    private DropPlan? PlanDrop(Point p)
    {
        if (_list.ItemsSource is not IReadOnlyList<Row> rows || rows.Count == 0) return null;
        double width = _list.ActualWidth;

        Rect? BoundsOf(int i)
        {
            if (_list.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement c || !c.IsVisible) return null;
            return new Rect(c.TranslatePoint(new Point(0, 0), _list), new Size(c.ActualWidth, c.ActualHeight));
        }

        for (int i = 0; i < rows.Count; i++)
        {
            if (BoundsOf(i) is not Rect r || p.Y < r.Top || p.Y > r.Bottom) continue;
            var row = rows[i];

            if (row.Header)
            {
                return row.Kind switch
                {
                    HeaderKind.Now => new DropPlan(it => _stack.NowSolo(it.Id), r, false),
                    HeaderKind.Next => new DropPlan(it => _stack.NextUp(it.Id), r, false),
                    HeaderKind.Stack => new DropPlan(it => _stack.Bottom(it.Id), r, false),
                    HeaderKind.Waiting => new DropPlan(_ => PlaceResult.Ok, r, false, AsksWho: true),
                    _ => null,
                };
            }
            if (row.Item is null) return null;
            if (row.Level < 0)
                return row.Item.State == WorkState.Waiting ? new DropPlan(_ => PlaceResult.Ok, r, false, AsksWho: true) : null;

            // A stack row: top/bottom quarter of a level's first/last row = between levels; otherwise join that level.
            int first = i, last = i;
            while (first > 0 && rows[first - 1].Level == row.Level && rows[first - 1].Item is not null) first--;
            while (last < rows.Count - 1 && rows[last + 1].Level == row.Level && rows[last + 1].Item is not null) last++;
            double rel = (p.Y - r.Top) / Math.Max(r.Height, 1);
            int lv = row.Level;
            if (rel < 0.25 && i == first)
                return new DropPlan(it => _stack.PlaceBetween(it.Id, lv), new Rect(0, r.Top - 1, width, 3), true);
            if (rel > 0.75 && i == last)
                return new DropPlan(it => _stack.PlaceBetween(it.Id, lv + 1), new Rect(0, r.Bottom - 1, width, 3), true);

            var top = BoundsOf(first) ?? r; var bottom = BoundsOf(last) ?? r;
            return new DropPlan(it => _stack.Join(it.Id, lv), new Rect(0, top.Top, width, bottom.Bottom - top.Top), false, FullLevel: lv);
        }

        // Below the last row: the bottom of the stack.
        if (BoundsOf(rows.Count - 1) is Rect end && p.Y > end.Bottom)
            return new DropPlan(it => _stack.Bottom(it.Id), new Rect(0, end.Bottom - 1, width, 3), true);
        return null;
    }

    private void Step(int dir)
    {
        var rows = (IReadOnlyList<Row>)_list.ItemsSource;
        int i = _list.SelectedIndex;
        for (int n = i + dir; n >= 0 && n < rows.Count; n += dir)
            if (rows[n].Item is not null) { _list.SelectedIndex = n; _list.ScrollIntoView(rows[n]); return; }
    }

    private static string LinkMark(WorkItem x) => x.SourceLink is null ? "" : "  🔗";

    // Clicking the URL text or the 🔗 mark opens the link; clicking elsewhere on the row only selects it.
    // The row is one TextBlock, so the click is mapped to a character index and compared with where the link sits.
    private WorkItem? LinkAt(MouseEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject src || RowUnder(src) is not { Item: { SourceLink: { } url } item } row) return null;
        var tb = src as TextBlock ?? FindTextBlock(src);
        if (tb is null || tb.Text != row.Text || !LinkDetector.IsHttps(url)) return null; // the number tag is not a link

        var at = tb.GetPositionFromPoint(e.GetPosition(tb), false);
        if (at is null) return null;
        int i = new TextRange(tb.ContentStart, at).Text.Length;

        int start = row.Text.IndexOf(url, StringComparison.Ordinal);
        int mark = row.Text.IndexOf("🔗", StringComparison.Ordinal);
        bool onUrl = start >= 0 && i >= start && i <= start + url.Length;
        bool onMark = mark >= 0 && i >= mark - 1 && i <= mark + 2;
        return onUrl || onMark ? item : null;
    }

    private static TextBlock? FindTextBlock(DependencyObject d)
    {
        // The event source can be a Run inside the TextBlock: that is a ContentElement, not a Visual, so it has
        // no visual parent and must be walked up through the logical tree instead.
        for (; d is not null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is TextBlock t) return t;
        return null;
    }

    // Fix a typo. The new text travels as a normal journaled op, so it syncs to the other devices and Ctrl+Z undoes it.
    private void EditItem(WorkItem item)
    {
        var text = Ask("Edit task", item.Title);
        if (text is not null) _stack.Edit(item.Id, text); // an empty title is refused by the model
    }

    // Only https links are ever opened (decided 2026-12-16); anything else on a task is ignored, never launched.
    private static void OpenLink(WorkItem item)
    {
        if (!LinkDetector.IsHttps(item.SourceLink)) return;
        try { Process.Start(new ProcessStartInfo(item.SourceLink!) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { /* no default browser: nothing sensible to do */ }
    }

    private string? Ask(string prompt, string initial = "")
    {
        _modal = true;
        var box = new TextBox { Margin = new Thickness(12), FontSize = 14, MinWidth = 480, Text = initial };
        var win = new Window
        {
            Owner = this, Title = prompt, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = box, ShowInTaskbar = false
        };
        string? result = null;
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { result = box.Text; win.Close(); }
            else if (e.Key == Key.Escape) win.Close();
        };
        win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        win.ShowDialog();
        _modal = false;
        Activate(); _list.Focus();
        return result;
    }
}
