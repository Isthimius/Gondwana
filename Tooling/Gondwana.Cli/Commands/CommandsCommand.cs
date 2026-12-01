using System.ComponentModel;
using System.Text.Json;
using Gondwana.Cli.Catalog;
using Gondwana.Cli.Commands.Definitions;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands;

internal sealed class CommandsCommand : Command<CommandsCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--json")]
        [Description("Emit the versioned machine-readable command catalog.")]
        public bool Json { get; init; }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    /// <inheritdoc/>
    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var catalog = (CommandCatalog)context.Data!;
        var document = catalog.Build();

        if (settings.Json)
            Console.WriteLine(JsonSerializer.Serialize(document, JsonOptions));
        else
        {
            DefinitionConsole.Heading($"Gondwana CLI {document.CliVersion} — command catalog");
            var table = DefinitionConsole.Table("Command", "Description");

            foreach (var command in document.Commands)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DefinitionConsole.Row(table, command.Name, command.Description);
            }

            DefinitionConsole.Write(table);
        }

        return 0;
    }
}
