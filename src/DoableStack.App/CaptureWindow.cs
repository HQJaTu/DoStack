using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DoableStack.Core;

namespace DoableStack.App;

/// <summary>Quick Capture (SPEC §5.3): one line, Enter saves to the Inbox, focus returns to the previous window.</summary>
internal sealed class CaptureWindow : Window
{
    private readonly WorkStack _stack;
    private readonly TextBox _input = new();
    private readonly TextBlock _source = new();
    private IntPtr _previous;
    private string? _sourceText;
    private readonly TextBlock _hint = new();
    private readonly TextBlock _link = new();

    public CaptureWindow(WorkStack stack)
    {
        _stack = stack;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        Topmost = true; Width = 560; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SetResourceReference(BackgroundProperty, "Ds.Window");
        SetResourceReference(BorderBrushProperty, "Ds.Border"); BorderThickness = new Thickness(1);

        _input.FontSize = 20; _input.Padding = new Thickness(12, 10, 12, 10); _input.BorderThickness = new Thickness(0);
        _input.Background = Brushes.Transparent; _input.SetResourceReference(ForegroundProperty, "Ds.Text"); _input.SetResourceReference(TextBox.CaretBrushProperty, "Ds.Text");
        _source.SetResourceReference(TextBlock.ForegroundProperty, "Ds.Dim"); _source.Margin = new Thickness(14, 0, 14, 8); _source.FontSize = 12;
        _link.SetResourceReference(TextBlock.ForegroundProperty, "Ds.Link"); _link.Margin = new Thickness(14, 0, 14, 6); _link.FontSize = 12; _link.Visibility = Visibility.Collapsed;
        _input.TextChanged += (_, _) => { ShowLink(); ShowHint(); };
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Ds.Faint"); _hint.FontSize = 11; _hint.Margin = new Thickness(14, 0, 14, 8);

        var panel = new StackPanel();
        panel.Children.Add(_input); panel.Children.Add(_link); panel.Children.Add(_source); panel.Children.Add(_hint);
        Content = panel;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Discard(); }
            else if (e.Key == Key.Enter) { e.Handled = true; Save(); }
        };
        Deactivated += (_, _) => { if (IsVisible) Close_(restoreFocus: false); };
    }

    public void ShowCapture()
    {
        // Record what the user was looking at BEFORE we take focus. Our own panel (opened via "+ Add") is not a source.
        var foreground = Native.GetForegroundWindow();
        _previous = Native.IsOwn(foreground) ? IntPtr.Zero : foreground;

        // A draft survives losing focus: the user may leave to copy a link and come back. Its source stays the window
        // it was started from; only a fresh capture takes the current window as the source chip.
        bool draft = _input.Text.Length > 0;
        if (!draft)
        {
            var (proc, title) = _previous == IntPtr.Zero ? ("", "") : Native.Describe(_previous);
            _sourceText = string.IsNullOrWhiteSpace(title) ? null : $"{proc}: {title}";
        }
        _source.Text = _sourceText is null ? "" : $"📎 {Truncate(_sourceText, 80)}";
        _source.Visibility = _sourceText is null ? Visibility.Collapsed : Visibility.Visible;
        ShowLink();
        _draftKept = draft;
        ShowHint();

        var wa = SystemParameters.WorkArea;
        Left = wa.Left + (wa.Width - Width) / 2; Top = wa.Top + wa.Height * 0.28;
        Show(); Activate(); _input.Focus();
        _input.CaretIndex = _input.Text.Length;
    }

    private bool _draftKept;

    private void ShowHint() => _hint.Text = AppCommands.Parse(_input.Text) switch
    {
        AppCommand.Exit => "Enter = quit DoableStack · Esc = cancel",
        AppCommand.Restart => "Enter = restart DoableStack · Esc = cancel",
        AppCommand.Compact => "Enter = compact the data (remove finished tasks older than 30 days) · Esc = cancel",
        _ => _draftKept && _input.Text.Length > 0 ? "Draft kept from earlier · Enter = save to Inbox · Esc = discard"
                                                  : "Enter = save to Inbox · Esc = cancel  ·  /exit quits, /restart restarts",
    };

    // Live feedback that a link was recognised. Only https links count (http:// is plain text); it is stored on the task.
    private void ShowLink()
    {
        var url = LinkDetector.FindHttps(_input.Text);
        _link.Text = url is null ? "" : $"🔗 {Truncate(url, 70)}";
        _link.Visibility = url is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Raised when the box held a command (/exit, /restart, /compact) instead of a task. The host carries it out.</summary>
    public event Action<AppCommand>? CommandEntered;

    private void Save()
    {
        var text = _input.Text.Trim();
        var command = AppCommands.Parse(text);
        if (command != AppCommand.None)
        {
            _input.Clear(); _sourceText = null;
            Close_();
            CommandEntered?.Invoke(command);
            return;
        }
        if (text.Length > 0) _stack.Capture(text, _sourceText);
        _input.Clear(); _sourceText = null;
        Close_();
    }

    // Esc is an explicit "never mind". Clicking away only hides the box and keeps the text.
    private void Discard()
    {
        _input.Clear(); _sourceText = null;
        Close_();
    }

    private void Close_(bool restoreFocus = true)
    {
        Hide();
        if (restoreFocus && _previous != IntPtr.Zero) Native.SetForegroundWindow(_previous);
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
}
