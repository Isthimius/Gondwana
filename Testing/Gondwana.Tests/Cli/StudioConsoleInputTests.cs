using System.Text.Json;
using Gondwana.Tooling.Studio.Core.Commands;

namespace Gondwana.Tests.Cli;

public sealed class StudioConsoleInputTests
{
    [Fact]
    public void TokenizesQuotedWindowsPathsAndDoesNotExpandShellSyntax()
    {
        Assert.Equal(
            new[] { "scene", "info", @"C:\My Game\scene.gscn", "a & b", "", "literal \"quote\"" },
            ConsoleCommandInput.Parse("gondwana scene info \"C:\\My Game\\scene.gscn\" \"a & b\" \"\" \"literal \"\"quote\"\"\""));
        Assert.Equal(new[] { "help", "|", "$HOME" }, ConsoleCommandInput.Parse("help | $HOME"));
        Assert.Throws<FormatException>(() => ConsoleCommandInput.Parse("scene info \"unfinished"));
    }

    [Fact]
    public void ReadOnlyGateRejectsMutationAndCredentialsButPermitsHelp()
    {
        using var document = JsonDocument.Parse("""
            {
              "groups": [{"name":"assets"}],
              "commands": [
                {"name":"assets diagnostics","effect":"readOnly","options":[
                  {"aliases":["--scope"],"sensitive":false},
                  {"aliases":["--credentials","-p"],"sensitive":true}
                ]},
                {"name":"assets delete","effect":"conditional","options":[]}
              ]
            }
            """);
        var snapshot = new CliCatalogSnapshot("test", 1, document.RootElement.Clone());

        Assert.Equal("assets diagnostics", ConsoleCommandInput.ValidateReadOnly(snapshot, ["assets", "diagnostics", "--scope", "My Game"]));
        Assert.Equal("assets delete --help", ConsoleCommandInput.ValidateReadOnly(snapshot, ["assets", "delete", "--help"]));
        Assert.Equal("assets --help", ConsoleCommandInput.ValidateReadOnly(snapshot, ["assets", "--help"]));
        Assert.Throws<InvalidOperationException>(() => ConsoleCommandInput.ValidateReadOnly(snapshot, ["assets", "delete"]));
        Assert.Throws<InvalidOperationException>(() => ConsoleCommandInput.ValidateReadOnly(snapshot, ["assets", "diagnostics", "--credentials=secret"]));
        Assert.Throws<InvalidOperationException>(() => ConsoleCommandInput.ValidateReadOnly(snapshot, ["assets", "diagnostics", "-psecret"]));
        Assert.Throws<InvalidOperationException>(() => ConsoleCommandInput.ValidateReadOnly(snapshot, ["assets", "diagnostics", "--unknown"]));
        Assert.Throws<InvalidOperationException>(() => ConsoleCommandInput.ValidateReadOnly(snapshot, ["powershell"]));
    }

    [Fact]
    public void AnsiParserRetainsStyleAcrossChunksAndStripsTerminalControls()
    {
        var parser = new AnsiOutputParser();
        Assert.Empty(parser.Parse("\u001b[38;2;"));
        var color = Assert.Single(parser.Parse("12;34;56mhello"));
        Assert.Equal("hello", color.Text);
        Assert.Equal(new AnsiColor(0x0c2238, true), color.Style.Foreground);
        var next = Assert.Single(parser.Parse(" world\r"));
        Assert.Equal(" world\n", next.Text);
        Assert.Equal(color.Style, next.Style);
        var reset = Assert.Single(parser.Parse("\n\u001b[0mplain"));
        Assert.Equal("plain", reset.Text);
        Assert.Equal(default, reset.Style);
        Assert.Empty(parser.Parse("\u001b]0;ignored title"));
        Assert.Equal("visible", Assert.Single(parser.Parse("\a\u001b[2Jvisible")).Text);
    }

    [Fact]
    public void AnsiParserHandlesIndexedColorsAndStyleResets()
    {
        var parser = new AnsiOutputParser();
        var runs = parser.Parse("\u001b[1;4;38;5;196;44mred\u001b[22;24;39;49mplain");
        Assert.Equal(2, runs.Count);
        Assert.True(runs[0].Style.Bold);
        Assert.True(runs[0].Style.Underline);
        Assert.Equal(new AnsiColor(196, false), runs[0].Style.Foreground);
        Assert.Equal(new AnsiColor(4, false), runs[0].Style.Background);
        Assert.Equal(default, runs[1].Style);
    }
}
