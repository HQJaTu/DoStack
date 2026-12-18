namespace DoStack.Infrastructure;

/// <summary>
/// The app's names on disk and in Windows (SPEC §10.25). Everything is called <c>DoStack</c>; <see cref="LegacyName"/> is
/// the name used before 2026-12-18, kept only so that <see cref="LegacyMigration"/> can bring old data over once.
/// </summary>
public static class AppFolders
{
    public const string Name = "DoStack";
    public const string LegacyName = "WorkQueue";

    /// <summary><c>%LOCALAPPDATA%\DoStack</c>: machine-specific settings, window placement, the spool, the CLI.</summary>
    public static string Local(string localAppData) => Path.Combine(localAppData, Name);

    public static string LegacyLocal(string localAppData) => Path.Combine(localAppData, LegacyName);

    public static string CurrentUserLocal() => Local(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
}
