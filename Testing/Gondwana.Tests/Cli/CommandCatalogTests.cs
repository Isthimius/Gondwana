using System.Diagnostics;
using System.Text.Json;
using Gondwana.Cli.Catalog;
using Gondwana.Cli.Commands;
using Spectre.Console.Cli;

namespace Gondwana.Tests.Cli;

/// <summary>Tests the actual CLI registration path rather than a separate command inventory.</summary>
public sealed class CommandCatalogTests
{
    private static CatalogDocument ReadCatalog()
    {
        var app = new CommandApp();
        CommandCatalog? catalog = null;
        app.Configure(config => catalog = CliApplication.Configure(config));
        return catalog!.Build();
    }

    /// <summary>Preserves executable paths, default branches, aliases and registered descriptions.</summary>
    [Fact]
    public void CatalogIncludesRegisteredCommandsAndAliases()
    {
        var document = ReadCatalog();
        Assert.Equal(1, document.SchemaVersion);
        Assert.False(string.IsNullOrWhiteSpace(document.CliVersion));
        Assert.Equal(13, document.Groups.Count);
        Assert.Equal(59, document.Commands.Count);
        Assert.Equal(document.Commands.Count, document.Commands.Select(c => c.Name).Distinct().Count());
        Assert.All(document.Commands, c => Assert.False(string.IsNullOrWhiteSpace(c.Description)));
        Assert.All(document.Commands, c => Assert.NotEqual("unknown", c.Effect));
        Assert.Equal("assets pack", document.Commands.Single(c => c.Name == "pack").AliasOf);
        Assert.Equal("assets unpack", document.Commands.Single(c => c.Name == "assets extract").AliasOf);
        Assert.Equal("deploy blazor", document.Commands.Single(c => c.Name == "deploy").AliasOf);
        Assert.Equal(
            new[] { "deploy", "publish", "run" },
            document.Commands.Where(c => c.IsDefault).Select(c => c.Name));
        Assert.NotEmpty(document.Commands.Single(c => c.Name == "new winforms").Examples);
    }

    [Fact]
    public void PackAuthoringOptionsAreScopedToTheIntendedCommands()
    {
        var commands = ReadCatalog().Commands;

        foreach (var name in new[] { "assets pack", "pack" })
        {
            var command = commands.Single(item => item.Name == name);
            Assert.Contains(command.Examples, example => example.Last().EndsWith(".gaf", StringComparison.Ordinal));
            Assert.DoesNotContain(command.Options, option => option.Name == "--manifest");
            Assert.Equal("mutating", command.Effect);
        }

        var validate = commands.Single(command => command.Name == "assets validate");
        Assert.Equal("readOnly", validate.Effect);
        Assert.DoesNotContain(validate.Options, option => option.Name == "--scope");
        Assert.True(validate.Options.Single(option => option.Name == "--credentials").Sensitive);
        Assert.True(validate.Options.Single(option => option.Name == "--password").Sensitive);
        Assert.False(validate.Options.Single(option => option.Name == "--pack").TakesValue);
        Assert.False(validate.Options.Single(option => option.Name == "--json").TakesValue);
        var startup = commands.Single(command => command.Name == "packs validate");
        Assert.Equal("readOnly", startup.Effect);
        Assert.False(startup.Options.Single(option => option.Name == "--json").TakesValue);
        Assert.Contains(".sln", startup.Options.Single(option => option.Name == "--project").Extensions);
        Assert.DoesNotContain(commands.Single(command => command.Name == "assets inspect").Options,
            option => option.Name == "--pack");
    }

    [Theory]
    [InlineData("all")]
    [InlineData("winforms,blazor")]
    [InlineData("winforms,avalonia")]
    [InlineData("avalonia,blazor")]
    public void MultiPlatformCommandsDescribeSharedOptions(string selector)
    {
        var command = ReadCatalog().Commands.Single(c => c.Name == $"new {selector}");
        Assert.False(command.StudioAllowed);
        Assert.Equal("mutating", command.Effect);
        Assert.Equal("name", Assert.Single(command.Arguments).Name);
        Assert.Equal("directory", command.Options.Single(p => p.Name == "--output").Kind);
        Assert.Equal(new[] { "bitmap", "gpu" }, command.Options.Single(p => p.Name == "--backbuffer").Choices);
        Assert.Equal("flag", command.Options.Single(p => p.Name == "--skip-workload").Kind);
        Assert.Contains(command.Examples, e => e.SequenceEqual(new[] { "new", selector, "MyGame", "--backbuffer", "gpu" }));
    }

    // Ask the actual parser for help so no installed templates or workloads are needed.
    [Fact]
    public void NewAcceptsEachPlatformOrderAndRejectsMalformedLists()
    {
        var app = new CommandApp();
        app.Configure(config => CliApplication.Configure(config));
        string[] platforms = ["winforms", "avalonia", "blazor"];

        foreach (var first in platforms)
        {
            foreach (var second in platforms.Where(item => item != first))
            {
                var third = platforms.Single(item => item != first && item != second);
                Assert.Equal(0, app.Run(["new", $"{first},{second}", "--help"]));
                Assert.Equal(0, app.Run(["new", $"{first},{second},{third}", "--help"]));
            }
        }

        foreach (var invalid in new[] { "all,blazor", "winforms,winforms", "blazor,", ",avalonia", "winforms,,blazor", "blazor,unknown" })
            Assert.NotEqual(0, app.Run(["new", invalid, "--help"]));
    }

    [Fact]
    public void StudioEligibilityIsExplicitAndAliasesAgree()
    {
        var commands = ReadCatalog().Commands;
        string[] allowed = ["commands", "help", "info", "pack", "packs list", "packs find", "packs validate",
            "assets import", "assets replace", "assets references", "assets diagnostics",
            "assets move", "assets delete", "assets pack", "assets list", "assets inspect",
            "assets unpack", "assets extract", "assets validate", "assets generate-keys",
            "import formats", "import analyze", "import convert",
            "tilesheet info", "tilesheet validate", "animation info", "animation validate",
            "scene info", "scene validate", "sprite info", "sprite validate",
            "audio info", "audio validate"];
        Assert.Equal(allowed.Order(StringComparer.Ordinal), commands.Where(c => c.StudioAllowed).Select(c => c.Name));

        foreach (var alias in commands.Where(c => c.AliasOf is not null))
            Assert.Equal(commands.Single(c => c.Name == alias.AliasOf).StudioAllowed, alias.StudioAllowed);
    }

    /// <summary>Uses actual inherited settings, declared defaults, required hints and option aliases.</summary>
    [Fact]
    public void CatalogDescribesNativeAndInheritedParameters()
    {
        var commands = ReadCatalog().Commands;
        var diagnostics = commands.Single(c => c.Name == "assets diagnostics");
        var scope = diagnostics.Options.Single(p => p.Name == "--scope");
        Assert.True(scope.Required);
        Assert.Equal("directory-or-archive", scope.Kind);
        Assert.True(scope.TakesValue);
        Assert.False(diagnostics.Options.Single(p => p.Name == "--json").TakesValue);
        var credentials = diagnostics.Options.Single(p => p.Name == "--credentials");
        Assert.True(credentials.Sensitive);
        Assert.Contains(".json", credentials.Extensions);
        Assert.False(diagnostics.Options.Single(p => p.Name == "--target").Required);
        Assert.Equal("file", diagnostics.Options.Single(p => p.Name == "--target").Kind);
        Assert.Equal("packed-entry", diagnostics.Options.Single(p => p.Name == "--entry").Kind);
        Assert.Contains("AnimationDefinition", diagnostics.Options.Single(p => p.Name == "--type").Choices);

        var scene = commands.Single(c => c.Name == "scene info");
        var file = Assert.Single(scene.Arguments);
        Assert.Equal(0, file.Position);
        Assert.True(file.Required);
        Assert.Contains(".gscn", file.Extensions);
        Assert.Contains(".gaf", file.Extensions);
        var password = scene.Options.Single(p => p.Name == "--password");
        Assert.True(password.Sensitive);
        Assert.Contains("-p", password.Aliases);
        Assert.Equal("secret", password.Kind);
        Assert.Equal("packed-entry", scene.Options.Single(p => p.Name == "--entry").Kind);

        var import = commands.Single(c => c.Name == "assets import");
        Assert.Equal(new[] { "source", "archive" }, import.Arguments.Select(p => p.Name));
        Assert.Contains(import.Options, p => p.Name == "--dependencies");
        Assert.Equal("conditional", import.Effect);
        Assert.Equal("--commit", import.EffectOption);
        Assert.True(import.EffectWhenPresent);
        var replace = commands.Single(c => c.Name == "assets replace");
        Assert.True(replace.Options.Single(p => p.Name == "--entry").Required);
        Assert.True(replace.Options.Single(p => p.Name == "--type").Required);
        Assert.Contains("Image", replace.Options.Single(p => p.Name == "--type").Choices);

        var upgrade = commands.Single(c => c.Name == "upgrade");
        Assert.Contains(upgrade.Options, p => p.Name == "--project");
        Assert.False(upgrade.EffectWhenPresent);
        var serve = commands.Single(c => c.Name == "serve");
        Assert.Equal(5000, serve.Options.Single(p => p.Name == "--port").DefaultValue);
    }

    /// <summary>The actual executable emits one parseable catalog JSON document to stdout.</summary>
    [Fact]
    public async Task CommandsJsonRunsThroughActualCli()
    {
        var cli = typeof(CommandsCommand).Assembly.Location;
        var test = typeof(CommandCatalogTests).Assembly.Location;
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        string[] args =
        [
            "exec",
            "--runtimeconfig", Path.ChangeExtension(test, ".runtimeconfig.json"),
            "--depsfile", Path.ChangeExtension(test, ".deps.json"),
            cli, "commands", "--json"
        ];

        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not launch CLI.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        var error = await stderr;
        Assert.True(process.ExitCode == 0, error);
        using var json = JsonDocument.Parse(await stdout);
        Assert.Equal(1, json.RootElement.GetProperty("schemaVersion").GetInt32());
        var commands = json.RootElement.GetProperty("commands");
        Assert.Equal(59, commands.GetArrayLength());
        Assert.All(commands.EnumerateArray(), command => Assert.True(command.GetProperty("studioAllowed").ValueKind is JsonValueKind.True or JsonValueKind.False));
        Assert.Equal(13, json.RootElement.GetProperty("groups").GetArrayLength());
    }
}
