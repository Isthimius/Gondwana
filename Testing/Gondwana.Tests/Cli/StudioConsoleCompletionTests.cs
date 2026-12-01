using System.Text.Json;
using Gondwana.Cli.Catalog;
using Gondwana.Tooling.Importers;
using Gondwana.Tooling.Studio.Core.Commands;
using Spectre.Console.Cli;

namespace Gondwana.Tests.Cli;

public sealed class StudioConsoleCompletionTests
{
    private static CliCatalogSnapshot Catalog()
    {
        var app = new CommandApp();
        CommandCatalog? catalog = null;
        app.Configure(config => catalog = CliApplication.Configure(config));
        var document = catalog!.Build();
        var json = JsonSerializer.SerializeToElement(document, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        return new(document.CliVersion, document.SchemaVersion, json);
    }

    private static ConsoleCompletionResult Complete(string text, int? caret = null) =>
        ConsoleCompletion.Complete(Catalog(), text, caret ?? text.Length, (_, _) => []);

    [Theory]
    [InlineData("ass", "assets")]
    [InlineData("gondwana ass", "assets")]
    [InlineData("assets d", "diagnostics")]
    [InlineData("scene info --", "--entry")]
    [InlineData("--v", "--version")]
    [InlineData("assets --", "--help")]
    public void CompletesHierarchyAndOptions(string text, string expected)
    {
        Assert.Contains(Complete(text).Suggestions, item => item.Text == expected);
    }

    [Fact]
    public void CompletionExcludesSensitiveAndAlreadyUsedOptions()
    {
        var suggestions = Complete("scene info world.gscn --root . --").Suggestions;
        Assert.DoesNotContain(suggestions, item => item.Text is "--password" or "-p" or "--credentials" or "--root");
        Assert.Contains(suggestions, item => item.Text == "--entry");
        var protectedValue = Complete("scene info world.gaf --password ");
        Assert.Empty(protectedValue.Suggestions);
        Assert.Contains("Protected credential", protectedValue.Assistance);
    }

    [Fact]
    public void SignatureReportsRequiredParametersAndUsesSelectedOptionDescription()
    {
        var result = Complete("assets diagnostics ");
        Assert.Contains("--scope", result.Assistance);
        Assert.Contains("Required:", result.Assistance);
        result = Complete("assets diagnostics --scope ");
        Assert.Contains("directory", result.Assistance, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReplacesEntireActiveTokenWithoutDiscardingLaterArguments()
    {
        const string text = "scene info \"My Game\\old.gscn\" --root .";
        int caret = text.IndexOf("old", StringComparison.Ordinal) + 1;
        var result = ConsoleCompletion.Complete(Catalog(), text, caret, (context, _) =>
        {
            Assert.Equal("My Game\\o", context.Prefix);
            Assert.Contains(".gscn", context.Extensions);
            return [new("My Game\\other.gscn", "File", ConsoleCompletion.Quote("My Game\\other.gscn"))];
        });
        var item = Assert.Single(result.Suggestions);
        string replaced = text.Remove(result.Start, result.Length).Insert(result.Start, item.Insertion);
        Assert.Equal("scene info \"My Game\\other.gscn\" --root .", replaced);
    }

    [Fact]
    public void InlineOptionValueCompletionRetainsOptionPrefixAndQuotes()
    {
        const string text = "assets diagnostics --scope=My";
        var result = ConsoleCompletion.Complete(Catalog(), text, text.Length, (context, _) =>
        {
            Assert.Equal("--scope", context.Parameter);
            Assert.Equal("My", context.Prefix);
            return [new("My Game", "Directory", ConsoleCompletion.Quote("My Game"))];
        });
        Assert.Equal("--scope=\"My Game\"", Assert.Single(result.Suggestions).Insertion);
    }

    [Fact]
    public void PackedEntryContextComesFromCatalog()
    {
        const string text = "scene info game.gaf --entry ";
        var result = ConsoleCompletion.Complete(Catalog(), text, text.Length, (context, _) =>
        {
            Assert.Equal("packed-entry", context.Kind);
            Assert.Equal("file", context.ArchiveParameter);
            Assert.Equal("game.gaf", context.Values["file"]);
            Assert.Equal("SceneDefinition", context.EntryType);
            return [new("world", "SceneDefinition", "world")];
        });
        Assert.Equal("world", Assert.Single(result.Suggestions).Insertion);
    }

    [Theory]
    [InlineData("scene info --entry world game.gaf", "file", "game.gaf", null, null)]
    [InlineData("gondwana assets references --entry world --target game.gaf --type SceneDefinition", "--target", "game.gaf", "--type", "SceneDefinition")]
    [InlineData("assets references --target game.gaf --entry=world -t SceneDefinition", "--target", "game.gaf", "--type", "SceneDefinition")]
    public void EntryCompletionUsesRelationshipsAfterCaret(
        string text, string archiveParameter, string archive, string? typeParameter, string? type)
    {
        int caret = text.IndexOf("world", StringComparison.Ordinal) + 2;
        var result = ConsoleCompletion.Complete(Catalog(), text, caret, (context, _) =>
        {
            Assert.Equal("--entry", context.Parameter);
            Assert.Equal("wo", context.Prefix);
            Assert.Equal(archiveParameter, context.ArchiveParameter);
            Assert.Equal(archive, context.Values[archiveParameter]);
            Assert.Equal(typeParameter, context.EntryTypeParameter);
            Assert.False(context.Values.ContainsKey("--entry"));

            if (typeParameter is not null)
                Assert.Equal(type, context.Values[typeParameter]);

            return [new("world one", "SceneDefinition", ConsoleCompletion.Quote("world one"))];
        });
        var item = Assert.Single(result.Suggestions);
        string expected = text.Contains("--entry=", StringComparison.Ordinal) ? "--entry=\"world one\"" : "\"world one\"";
        Assert.Equal(expected, item.Insertion);
    }

    [Fact]
    public void SensitiveOptionAfterCaretSuppressesValueDiscovery()
    {
        const string text = "scene info --entry world game.gaf --password secret";
        int caret = text.IndexOf("world", StringComparison.Ordinal) + 2;
        var result = ConsoleCompletion.Complete(Catalog(), text, caret,
            (_, _) => throw new InvalidOperationException("Sensitive draft must not reach value discovery."));
        Assert.Empty(result.Suggestions);
        Assert.Contains("Protected credential", result.Assistance);
    }

    [Fact]
    public void ImporterChoicesComeFromRegistry()
    {
        var result = Complete("import analyze example.tmx --format ");
        Assert.Equal(ExternalImporterRegistry.CreateProviders().Select(provider => provider.Id).Order(),
            result.Suggestions.Select(s => s.Text).Order());
    }

    [Theory]
    [InlineData("scene info secret.gaf --password secret", "scene info --help")]
    [InlineData("assets", "assets --help")]
    [InlineData("unrecognized", "help")]
    public void ContextualHelpNeverEchoesArgumentValues(string input, string expected) =>
        Assert.Equal(expected, ConsoleCompletion.HelpCommand(Catalog(), input));

    [Theory]
    [InlineData("")]
    [InlineData("My Game\\")]
    [InlineData("value \"quoted\"")]
    public void QuotesRoundTripThroughExecutionParser(string value) =>
        Assert.Equal(new[] { "help", value }, ConsoleCommandInput.Parse("help " + ConsoleCompletion.Quote(value)));
}
