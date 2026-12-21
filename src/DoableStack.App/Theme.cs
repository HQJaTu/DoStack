using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using DoableStack.Infrastructure;

namespace DoableStack.App;

/// <summary>
/// Light and dark look. The windows paint with the dynamic resources <c>Ds.*</c>, so switching is one call and every
/// open window follows. The built-in Fluent theme (<c>ThemeMode</c>) restyles the standard controls: context menu,
/// buttons, text boxes. "System" follows Windows live, so a change in Windows' settings shows without a restart.
/// </summary>
internal static class Theme
{
    private static ThemeChoice _choice = ThemeChoice.System;

    public static void Start(ThemeChoice choice)
    {
        _choice = choice;
        Apply();
        // General fires when Windows' app mode changes; the registry value is already updated by then.
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General && _choice == ThemeChoice.System)
                Application.Current.Dispatcher.BeginInvoke(Apply);
        };
    }

    public static void Set(ThemeChoice choice) { _choice = choice; Apply(); }

    private static void Apply()
    {
        bool dark = Themes.IsDark(_choice, Themes.SystemAppsAreLight());
        var r = Application.Current.Resources;
        void Put(string key, byte red, byte green, byte blue)
        {
            var b = new SolidColorBrush(Color.FromRgb(red, green, blue)); b.Freeze();
            r["Ds." + key] = b;
        }
        if (dark)
        {
            Put("Window", 32, 32, 32); Put("Border", 70, 70, 70); Put("Bar", 24, 24, 24);
            Put("Text", 255, 255, 255); Put("Dim", 128, 128, 128); Put("Faint", 105, 105, 105); Put("Header", 150, 150, 150);
            Put("Link", 0, 191, 255);
        }
        else
        {
            Put("Window", 249, 249, 249); Put("Border", 200, 200, 200); Put("Bar", 233, 233, 233);
            Put("Text", 28, 28, 28); Put("Dim", 100, 100, 100); Put("Faint", 125, 125, 125); Put("Header", 95, 95, 95);
            Put("Link", 0, 102, 204);
        }
        Put("Accent", 0, 95, 184); // selected row and the Add button, white text on it in both looks
#pragma warning disable WPF0001 // ThemeMode is the supported way to get Fluent controls; it is marked experimental
        Application.Current.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
    }
}
