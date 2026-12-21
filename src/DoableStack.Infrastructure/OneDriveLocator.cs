using Microsoft.Win32;

namespace DoableStack.Infrastructure;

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
/// Detects the OneDrive folder that really syncs (SPEC §6.2, §10.26). A profile can hold a company and a personal
/// OneDrive folder, and a folder can be a leftover of an account that is no longer signed in. Rules, in order:
/// 1. Only accounts that the OneDrive client lists as signed in and whose folder exists count. A folder named
///    "OneDrive" with no matching account is a leftover and is never used.
/// 2. A <b>Business</b> account wins: on a work machine the stack belongs in the company tenant. Among several, the one
///    named by <c>%OneDriveCommercial%</c> (what Windows itself designates), else the most recently signed-in one.
/// 3. If the registry lists no business account, <c>%OneDriveCommercial%</c> is used when its folder exists.
/// 4. Otherwise a signed-in <b>personal</b> account (a home machine), the most recently signed-in one.
/// 5. Otherwise null: the caller falls back to local storage.
/// </summary>
public static class OneDriveLocator
{
    public static OneDriveAccount? Find(IOneDriveSource source)
    {
        var env = source.Env("OneDriveCommercial");
        var signedIn = source.Accounts()
            .Where(a => !string.IsNullOrWhiteSpace(a.Folder) && source.DirectoryExists(a.Folder))
            .ToList();

        var business = signedIn.Where(a => a.Kind == OneDriveKind.Business).ToList();
        if (business.Count > 0)
            return business.FirstOrDefault(a => SamePath(a.Folder, env)) ?? Latest(business);

        if (!string.IsNullOrWhiteSpace(env) && source.DirectoryExists(env))
            return new OneDriveAccount(OneDriveKind.Business, env, null, null, 0);

        var personal = signedIn.Where(a => a.Kind == OneDriveKind.Personal).ToList();
        return personal.Count > 0 ? Latest(personal) : null;
    }

    private static OneDriveAccount Latest(IEnumerable<OneDriveAccount> accounts) =>
        accounts.OrderByDescending(a => a.LastSignInUnix).First();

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
