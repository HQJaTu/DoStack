using Microsoft.Win32;

namespace DoStack.Infrastructure;

public enum OneDriveKind { Business, Personal }

/// <summary>One signed-in OneDrive account as recorded by the OneDrive client.</summary>
public sealed record OneDriveAccount(OneDriveKind Kind, string Folder, string? Email, string? DisplayName, long LastSignInUnix);

/// <summary>Where the OneDrive facts come from. The Windows implementation reads the registry and the environment;
/// tests supply fakes.</summary>
public interface IOneDriveSource
{
    IReadOnlyList<OneDriveAccount> Accounts();
    string? Env(string name);
    bool DirectoryExists(string path);
}

/// <summary>
/// Finds the folder that really syncs the user's work files (SPEC §6.2).
/// A profile can hold two OneDrive folders: a personal (Microsoft account) one that is often unbound and a
/// company one. Rules, in order:
/// 1. Only <b>Business</b> accounts that the OneDrive client lists as signed in and whose folder exists are candidates.
///    A folder named "OneDrive" with no matching account is a leftover and is never used.
/// 2. Among several business accounts, the one named by <c>%OneDriveCommercial%</c> wins (that is what Windows itself
///    designates); otherwise the most recently signed-in one.
/// 3. If the registry has nothing, <c>%OneDriveCommercial%</c> is used when its folder exists.
/// 4. Otherwise null: the caller falls back to local storage.
/// The personal account is never chosen automatically. A user who really wants it can pick the folder in Settings.
/// </summary>
public static class OneDriveLocator
{
    public static OneDriveAccount? FindBusiness(IOneDriveSource source)
    {
        var env = source.Env("OneDriveCommercial");
        var candidates = source.Accounts()
            .Where(a => a.Kind == OneDriveKind.Business && !string.IsNullOrWhiteSpace(a.Folder) && source.DirectoryExists(a.Folder))
            .ToList();

        if (candidates.Count > 0)
        {
            var named = candidates.FirstOrDefault(a => SamePath(a.Folder, env));
            return named ?? candidates.OrderByDescending(a => a.LastSignInUnix).First();
        }

        if (!string.IsNullOrWhiteSpace(env) && source.DirectoryExists(env))
            return new OneDriveAccount(OneDriveKind.Business, env, null, null, 0);
        return null;
    }

    private static bool SamePath(string a, string? b) =>
        !string.IsNullOrWhiteSpace(b) &&
        string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
}

/// <summary>Reads <c>HKCU\Software\Microsoft\OneDrive\Accounts\*</c> and the process environment.</summary>
public sealed class WindowsOneDriveSource : IOneDriveSource
{
    private const string AccountsKey = @"Software\Microsoft\OneDrive\Accounts";

    public string? Env(string name) => Environment.GetEnvironmentVariable(name);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public IReadOnlyList<OneDriveAccount> Accounts()
    {
        var result = new List<OneDriveAccount>();
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(AccountsKey);
            if (root is null) return result;
            foreach (var name in root.GetSubKeyNames())
            {
                using var k = root.OpenSubKey(name);
                if (k?.GetValue("UserFolder") is not string folder) continue;
                var business = name.StartsWith("Business", StringComparison.OrdinalIgnoreCase) ||
                               (k.GetValue("Business") is int b && b == 1);
                result.Add(new OneDriveAccount(
                    business ? OneDriveKind.Business : OneDriveKind.Personal,
                    folder,
                    k.GetValue("UserEmail") as string,
                    k.GetValue("DisplayName") as string,
                    k.GetValue("LastSignInTime") is int t ? t : 0));
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // An unreadable registry only means "no OneDrive found": the caller falls back to local storage.
        }
        return result;
    }
}
