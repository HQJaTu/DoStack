using DoableStack.Infrastructure;

namespace DoableStack.Infrastructure.Tests;

public class ThemeTests
{
    [Theory]
    [InlineData(null, ThemeChoice.System)]
    [InlineData("", ThemeChoice.System)]
    [InlineData("system", ThemeChoice.System)]
    [InlineData("Light", ThemeChoice.Light)]
    [InlineData(" DARK ", ThemeChoice.Dark)]
    [InlineData("purple", ThemeChoice.System)]
    public void Parse_falls_back_to_following_the_system(string? text, ThemeChoice expected) =>
        Assert.Equal(expected, Themes.Parse(text));

    [Theory]
    [InlineData(ThemeChoice.System, true, false)]
    [InlineData(ThemeChoice.System, false, true)]
    [InlineData(ThemeChoice.Light, false, false)]
    [InlineData(ThemeChoice.Dark, true, true)]
    public void Follow_system_only_when_asked(ThemeChoice choice, bool systemIsLight, bool dark) =>
        Assert.Equal(dark, Themes.IsDark(choice, systemIsLight));

    [Fact]
    public void Default_setting_follows_the_system()
    {
        Assert.Equal(ThemeChoice.System, Themes.Parse(new AppSettings().Theme));
    }

    [Fact]
    public void Theme_survives_a_save_and_a_typo_does_not_lose_the_folder()
    {
        using var t = new TempDir();
        var store = new SettingsStore(t.Path);
        store.Save(new AppSettings { StorageDirectory = @"D:\queue", Theme = Themes.ToText(ThemeChoice.Dark) });
        Assert.Equal(ThemeChoice.Dark, Themes.Parse(store.Load().Theme));

        store.Save(new AppSettings { StorageDirectory = @"D:\queue", Theme = "darkk" });
        var loaded = store.Load();
        Assert.Equal(@"D:\queue", loaded.StorageDirectory);
        Assert.Equal(ThemeChoice.System, Themes.Parse(loaded.Theme));
    }
}
