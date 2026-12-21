using DoableStack.Core;

namespace DoableStack.Core.Tests;

public class AppCommandTests
{
    [Theory]
    [InlineData("/exit", AppCommand.Exit)]
    [InlineData("  /EXIT  ", AppCommand.Exit)]
    [InlineData("/restart", AppCommand.Restart)]
    [InlineData("/Restart\t", AppCommand.Restart)]
    [InlineData("/compact", AppCommand.Compact)]
    public void Whole_text_command_is_recognised(string text, AppCommand expected) =>
        Assert.Equal(expected, AppCommands.Parse(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("exit")]
    [InlineData("fix /exit handler")]
    [InlineData("/exit now")]
    [InlineData("/exits")]
    [InlineData("https://example.com/exit")]
    public void Anything_else_is_a_task(string? text) =>
        Assert.Equal(AppCommand.None, AppCommands.Parse(text));
}
