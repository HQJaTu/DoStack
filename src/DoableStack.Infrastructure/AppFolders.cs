namespace DoableStack.Infrastructure;

/// <summary>
/// The app's names on disk and in Windows (SPEC §10.25). Everything is called <c>DoableStack</c>.
/// </summary>
public static class AppFolders
{
    public const string Name = "DoableStack";

    /// <summary><c>%LOCALAPPDATA%\DoableStack</c>: machine-specific settings, window placement, the spool, the CLI.</summary>
    public static string Local(string localAppData) => Path.Combine(localAppData, Name);

    public static string CurrentUserLocal() => Local(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
}
