using System.Text.Json;

namespace Gondwana.Tooling.Studio.Core.Commands;

internal sealed record ConsoleExecutionPlan(string Label, bool ChangesFiles, bool AllowsCredentials);

/// <summary>Studio's content-authoring boundary, independent of the command builder.</summary>
internal static class ConsoleExecutionPolicy
{
    internal static ConsoleExecutionPlan Plan(CliCatalogSnapshot catalog, IReadOnlyList<string> arguments)
    {
        string label = ConsoleCommandInput.ValidateDraft(catalog, arguments, requireReadOnly: false);

        if (label.EndsWith(" --help", StringComparison.Ordinal) || label is "--help" or "-h" or "--version")
            return new(label, false, false);

        var command = catalog.Catalog.GetProperty("commands").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == label);
        string effect = command.GetProperty("effect").GetString()!;

        if (!IsStudioAllowed(command))
            throw new InvalidOperationException("This command must run in the standalone CLI; Studio only enables explicitly supported commands.");

        bool allowsCredentials = command.GetProperty("options").EnumerateArray().Any(option =>
            option.GetProperty("sensitive").GetBoolean() &&
            option.GetProperty("name").GetString() is "--credentials" or "--password");

        if (effect == "readOnly")
            return new(label, false, allowsCredentials);

        if (effect == "mutating")
            return new(label, true, allowsCredentials);

        string? effectOption = command.GetProperty("effectOption").GetString();

        if (string.IsNullOrEmpty(effectOption))
            throw new InvalidOperationException("The command has no verified conditional effect.");

        var option = command.GetProperty("options").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == effectOption);
        var aliases = option.GetProperty("aliases").EnumerateArray().Select(item => item.GetString()!).ToArray();
        bool present = arguments.Skip(label.Split(' ').Length).Any(token =>
            aliases.Contains(token.Split('=', ':')[0], StringComparer.Ordinal));
        // Treat any ambiguous flag spelling/value as a possible mutation. Only an
        // absent positive switch is a preview.
        bool changes = present || !command.GetProperty("effectWhenPresent").GetBoolean();
        return new(label, changes, allowsCredentials);
    }

    // Missing or malformed eligibility metadata is never an opt-in. External
    // and unknown effects remain unsupported even if accidentally marked allowed.
    internal static bool IsStudioAllowed(JsonElement command) =>
        command.TryGetProperty("studioAllowed", out var allowed) && allowed.ValueKind == JsonValueKind.True &&
        command.GetProperty("effect").GetString() is "readOnly" or "mutating" or "conditional";
}
