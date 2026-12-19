namespace DoStack.Infrastructure;

/// <summary>
/// The app's names on disk and in Windows (SPEC §10.25). Everything is called <c>DoStack</c>.
/// </summary>
public static class AppFolders
{
    public const string Name = "DoStack";

    /// <summary><c>%LOCALAPPDATA%\DoStack</c>: machine-specific settings, window placement, the spool, the CLI.</summary>
    public static string Local(string localAppData) => Path.Combine(localAppData, Name);

    public static string CurrentUserLocal() => Local(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
}
