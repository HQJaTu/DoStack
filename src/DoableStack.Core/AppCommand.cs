namespace DoableStack.Core;

/// <summary>Commands typed into the quick-capture box instead of a task (SPEC §5.3). They exist so the app can be
/// quit or restarted without the tray icon, which Windows toasts can cover. /compact runs compaction now (SPEC §6.5).</summary>
public enum AppCommand { None, Exit, Restart, Compact }

public static class AppCommands
{
    /// <summary>Only the whole text, trimmed, counts: "/exit" is a command, "fix /exit handler" is a task.</summary>
    public static AppCommand Parse(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "/exit" => AppCommand.Exit,
        "/restart" => AppCommand.Restart,
        "/compact" => AppCommand.Compact,
        _ => AppCommand.None,
    };
}
