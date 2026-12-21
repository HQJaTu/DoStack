using Microsoft.Win32;

namespace DoableStack.Infrastructure;

/// <summary>What the user picked for the look of the windows.</summary>
public enum ThemeChoice { System, Light, Dark }

public static class Themes
{
    public static ThemeChoice Parse(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "light" => ThemeChoice.Light,
        "dark" => ThemeChoice.Dark,
        _ => ThemeChoice.System, // missing, empty or unknown: follow Windows
    };

    public static string ToText(ThemeChoice choice) => choice.ToString().ToLowerInvariant();

    /// <summary>True when the windows should be dark. <paramref name="systemIsLight"/> is Windows' "apps" setting.</summary>
    public static bool IsDark(ThemeChoice choice, bool systemIsLight) => choice switch
    {
        ThemeChoice.Light => false,
        ThemeChoice.Dark => true,
        _ => !systemIsLight,
    };

    /// <summary>Windows' "Choose your default app mode". Missing value (older Windows, locked-down PC) counts as light.</summary>
    public static bool SystemAppsAreLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not int v || v != 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }
}
