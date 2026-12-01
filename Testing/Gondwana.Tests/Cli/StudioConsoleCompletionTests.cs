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

    [Fact]
    public void BuilderUsesRealCatalogAndPreservesQuotedArguments()
    {
        var catalog = Catalog();
        var commands = BuilderCommand.Read(catalog);
        Assert.Equal(catalog.Catalog.GetProperty("commands").GetArrayLength(), commands.Length);
        var command = Assert.Single(commands, item => item.Name == "scene info");
        var file = Assert.Single(command.Parameters, parameter => parameter.Name == "file");
        Assert.True(file.Required);
        Assert.Contains(".gscn", file.Extensions);
        Assert.True(Assert.Single(command.Parameters, parameter => parameter.Name == "--password").Sensitive);
        var fields = new Dictionary<string, BuilderValue>
        {
            ["file"] = new(true, ["My Game\\world.gaf"]),
            ["--entry"] = new(true, ["world \"one\""]),
            ["--password"] = new(true, ["must-not-be-emitted"])
        };
        var draft = CommandBuilderModel.Build(command, fields);

        Assert.Empty(draft.Problems);
        Assert.DoesNotContain("must-not-be-emitted", draft.Text, StringComparison.Ordinal);
        var arguments = ConsoleCommandInput.Parse(draft.Text);
        Assert.Equal(new[] { "scene", "info", "My Game\\world.gaf", "--entry", "world \"one\"" }, arguments);
        Assert.Equal("scene info", ConsoleCommandInput.ValidateReadOnly(catalog, arguments));
    }

    [Fact]
    public void BuilderReportsRequiredOptionsAndOmitsUnselectedDefaults()
    {
        var catalog = Catalog();
        var diagnostics = Assert.Single(BuilderCommand.Read(catalog), command => command.Name == "assets diagnostics");
        var draft = CommandBuilderModel.Build(diagnostics, new Dictionary<string, BuilderValue>());
        Assert.Contains(draft.Problems, problem => problem.Contains("--scope", StringComparison.Ordinal));
        var fields = new Dictionary<string, BuilderValue>
        {
            ["--scope"] = new(true, ["."]),
            ["--json"] = new(true, [])
        };
        draft = CommandBuilderModel.Build(diagnostics, fields);
        Assert.Empty(draft.Problems);
        Assert.Equal(new[] { "assets", "diagnostics", "--json", "--scope", "." }, ConsoleCommandInput.Parse(draft.Text));

        var serve = Assert.Single(BuilderCommand.Read(catalog), command => command.Name == "serve");
        Assert.NotNull(Assert.Single(serve.Parameters, parameter => parameter.Name == "--port").DefaultValue);
        Assert.DoesNotContain("--port", CommandBuilderModel.Build(serve, new Dictionary<string, BuilderValue>()).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void BuilderDraftValidationDoesNotGrantExecutionPermission()
    {
        var catalog = Catalog();
        var command = Assert.Single(BuilderCommand.Read(catalog), item => item.Name == "assets replace");
        var fields = new Dictionary<string, BuilderValue>
        {
            ["source"] = new(true, ["source.png"]),
            ["archive"] = new(true, ["game.gaf"]),
            ["--entry"] = new(true, ["image"]),
            ["--type"] = new(true, ["Image"]),
            ["--commit"] = new(true, [])
        };
        var draft = CommandBuilderModel.Build(command, fields);
        Assert.Empty(draft.Problems);
        var arguments = ConsoleCommandInput.Parse(draft.Text);
        Assert.Equal("assets replace", ConsoleCommandInput.ValidateDraft(catalog, arguments, requireReadOnly: false));
        Assert.Throws<InvalidOperationException>(() => ConsoleCommandInput.ValidateReadOnly(catalog, arguments));
        Assert.Throws<InvalidOperationException>(() => ConsoleCommandInput.ValidateDraft(
            catalog, [.. arguments, "--password=secret"], requireReadOnly: false));
        fields["--type"] = new(true, ["NotAnAssetType"]);
        Assert.NotEmpty(CommandBuilderModel.Build(command, fields).Problems);
    }

    [Theory]
    [InlineData("assets import source.png game.gaf", false)]
    [InlineData("assets import source.png game.gaf --commit", true)]
    [InlineData("assets delete source.png --scope .", false)]
    [InlineData("assets delete source.png --scope . --commit=false", true)]
    [InlineData("assets generate-keys game.gaf", false)]
    [InlineData("assets generate-keys game.gaf --output Keys.cs", true)]
    [InlineData("assets unpack game.gaf output", true)]
    [InlineData("pack Assets game.gaf", true)]
    [InlineData("scene info world.gscn", false)]
    [InlineData("templates install --help", false)]
    public void StudioPolicyDistinguishesContentPreviewsFromMutations(string input, bool changes)
    {
        var plan = ConsoleExecutionPolicy.Plan(Catalog(), ConsoleCommandInput.Parse(input));
        Assert.Equal(changes, plan.ChangesFiles);
    }

    [Theory]
    [InlineData("serve")]
    [InlineData("templates install")]
    [InlineData("upgrade --dry-run")]
    [InlineData("doctor --fix")]
    [InlineData("assets list game.gaf --password secret")]
    [InlineData("assets diagnostics --scope . --credentials=secret.json")]
    [InlineData("assets delete source.png --scope . --comm")]
    public void StudioPolicyRejectsExternalUnknownAndPlaintextCredentials(string input) =>
        Assert.Throws<InvalidOperationException>(() =>
            ConsoleExecutionPolicy.Plan(Catalog(), ConsoleCommandInput.Parse(input)));

    [Theory]
    [InlineData("readOnly", "true", true, false)]
    [InlineData("mutating", "true", true, true)]
    [InlineData("readOnly", "false", false, false)]
    [InlineData("mutating", "false", false, false)]
    [InlineData("readOnly", "null", false, false)]
    [InlineData("readOnly", null, false, false)]
    [InlineData("external", "true", false, false)]
    [InlineData("unknown", "true", false, false)]
    public void StudioPolicyUsesExplicitMetadataForNewCommand(
        string effect, string? eligibility, bool allowed, bool changes)
    {
        string property = eligibility is null ? "" : ",\"studioAllowed\":" + eligibility;
        using var document = JsonDocument.Parse(
            "{\"groups\":[],\"commands\":[{\"name\":\"future-command\",\"description\":\"Future command\",\"effect\":\"" +
            effect + "\"" + property + ",\"arguments\":[],\"options\":[]}]}");
        var catalog = new CliCatalogSnapshot("test", 1, document.RootElement.Clone());
        var builder = Assert.Single(BuilderCommand.Read(catalog));
        Assert.Equal(allowed, builder.StudioAllowed);
        var suggestion = Assert.Single(ConsoleCompletion.Complete(catalog, "future", 6, (_, _) => []).Suggestions);
        Assert.Equal(!allowed, suggestion.Description.Contains("standalone CLI", StringComparison.Ordinal));

        if (allowed)
            Assert.Equal(changes, ConsoleExecutionPolicy.Plan(catalog, ["future-command"]).ChangesFiles);
        else
            Assert.Throws<InvalidOperationException>(() => ConsoleExecutionPolicy.Plan(catalog, ["future-command"]));

        Assert.False(ConsoleExecutionPolicy.Plan(catalog, ["future-command", "--help"]).ChangesFiles);
    }

    [Fact]
    public void BuilderImportsQuotedPathsAliasesAndOptionsWithoutChangingEffects()
    {
        var catalog = Catalog();
        var command = Assert.Single(BuilderCommand.Read(catalog), item => item.Name == "assets replace");
        var fields = CommandBuilderModel.Import(command,
            "gondwana assets replace \"source image.png\" \"game data.gaf\" -t Image --entry=\"world image\" --commit");
        Assert.NotNull(fields);
        Assert.Equal("source image.png", Assert.Single(fields["source"].Values));
        Assert.Equal("Image", Assert.Single(fields["--type"].Values));
        Assert.Equal("world image", Assert.Single(fields["--entry"].Values));
        Assert.True(fields["--commit"].Included);
        var draft = CommandBuilderModel.Build(command, fields);
        Assert.Empty(draft.Problems);
        Assert.True(ConsoleExecutionPolicy.Plan(catalog, ConsoleCommandInput.Parse(draft.Text)).ChangesFiles);
    }

    [Theory]
    [InlineData("assets replace source.png game.gaf --password secret")]
    [InlineData("assets replace source.png game.gaf --commit=false")]
    [InlineData("assets replace source.png game.gaf --entry first --entry second")]
    [InlineData("assets replace source.png game.gaf --unknown")]
    [InlineData("assets replace source.png \"unfinished")]
    public void BuilderDoesNotImportAmbiguousOrSensitiveDrafts(string input)
    {
        var command = Assert.Single(BuilderCommand.Read(Catalog()), item => item.Name == "assets replace");
        Assert.Null(CommandBuilderModel.Import(command, input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("My Game\\")]
    [InlineData("value \"quoted\"")]
    public void QuotesRoundTripThroughExecutionParser(string value) =>
        Assert.Equal(new[] { "help", value }, ConsoleCommandInput.Parse("help " + ConsoleCompletion.Quote(value)));
}
