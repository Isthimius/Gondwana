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
        bool content = label is "assets import" or "assets replace" or "assets move" or "assets delete"
            or "assets pack" or "pack" or "assets unpack" or "assets extract" or "assets generate-keys"
            or "import convert" or "import analyze" or "import formats" or "assets references" or "assets diagnostics"
            or "assets list" or "assets inspect" or "assets validate";
        bool native = label.Split(' ')[0] is "animation" or "scene" or "sprite" or "audio" or "tilesheet";

        if (effect == "readOnly")
            return new(label, false, content || native);

        // Do not enable project scaffolding, package management, deployment or arbitrary
        // external processes merely because their catalog effect is classified.
        if (!content || effect is not ("mutating" or "conditional"))
            throw new InvalidOperationException("This command must run in the standalone CLI; Studio only enables content-authoring operations.");

        if (effect == "mutating")
            return new(label, true, true);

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
        return new(label, changes, true);
    }
}
