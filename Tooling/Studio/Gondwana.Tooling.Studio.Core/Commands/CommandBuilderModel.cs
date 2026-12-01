using System.Text.Json;

namespace Gondwana.Tooling.Studio.Core.Commands;

internal sealed record BuilderParameter(
    string Name, string Template, string Description, int? Position, bool Required,
    bool TakesValue, bool ValueOptional, bool Repeatable, bool Sensitive, string Kind,
    string ValueType, string[] Choices, string[] Extensions, string? DefaultValue,
    string? ArchiveParameter, string? EntryType, string? EntryTypeParameter, string[] Aliases)
{
    internal static BuilderParameter Read(JsonElement item) => new(
        Text(item, "name")!, Text(item, "template")!, Text(item, "description")!,
        item.GetProperty("position").ValueKind == JsonValueKind.Number ? item.GetProperty("position").GetInt32() : null,
        Flag(item, "required"), Flag(item, "takesValue"), Flag(item, "valueOptional"),
        Flag(item, "repeatable"), Flag(item, "sensitive"), Text(item, "kind")!,
        Text(item, "valueType")!, Strings(item, "choices"), Strings(item, "extensions"),
        Flag(item, "sensitive") ? null : Text(item, "defaultValue"),
        Text(item, "archiveParameter"), Text(item, "entryType"), Text(item, "entryTypeParameter"),
        item.TryGetProperty("aliases", out _) ? Strings(item, "aliases") : []);

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.ToString() : null;

    private static bool Flag(JsonElement item, string name) => item.GetProperty(name).GetBoolean();

    private static string[] Strings(JsonElement item, string name) =>
        item.GetProperty(name).EnumerateArray().Select(value => value.GetString()!).ToArray();
}

internal sealed record BuilderCommand(string Name, string Description, string Effect, bool StudioAllowed, BuilderParameter[] Parameters)
{
    public override string ToString() => Name;

    internal static BuilderCommand[] Read(CliCatalogSnapshot catalog) =>
        catalog.Catalog.GetProperty("commands").EnumerateArray()
            .Select(item => new BuilderCommand(
                item.GetProperty("name").GetString()!,
                item.GetProperty("description").GetString()!,
                item.GetProperty("effect").GetString()!,
                ConsoleExecutionPolicy.IsStudioAllowed(item),
                item.GetProperty("arguments").EnumerateArray().Concat(item.GetProperty("options").EnumerateArray())
                    .Select(BuilderParameter.Read).ToArray()))
            .OrderBy(command => command.Name, StringComparer.Ordinal).ToArray();
}

internal sealed record BuilderValue(bool Included, string[] Values);

internal sealed record BuilderDraft(string Text, string[] Problems);

/// <summary>Generates argument tokens without duplicating CLI semantic validation.</summary>
internal static class CommandBuilderModel
{
    // All-or-nothing import. Unsupported syntax must never be silently converted
    // into a different command, particularly one with different write effects.
    internal static Dictionary<string, BuilderValue>? Import(BuilderCommand command, string input)
    {
        string[] arguments;

        try
        {
            arguments = ConsoleCommandInput.Parse(input);
        }
        catch (FormatException)
        {
            return null;
        }

        var prefix = command.Name.Split(' ');

        if (!arguments.Take(prefix.Length).SequenceEqual(prefix))
            return null;

        var fields = new Dictionary<string, BuilderValue>(StringComparer.Ordinal);
        var positional = command.Parameters.Where(parameter => parameter.Position.HasValue)
            .OrderBy(parameter => parameter.Position).ToArray();
        int position = 0;

        for (int i = prefix.Length; i < arguments.Length; i++)
        {
            string token = arguments[i];
            BuilderParameter? parameter;
            string[] values;

            if (token.StartsWith('-'))
            {
                int split = token.IndexOfAny(['=', ':']);
                string alias = split < 0 ? token : token[..split];
                parameter = command.Parameters.FirstOrDefault(item =>
                    !item.Position.HasValue && item.Aliases.Contains(alias, StringComparer.Ordinal));

                if (parameter is null || parameter.Sensitive)
                    return null;

                if (!parameter.TakesValue)
                {
                    if (split >= 0)
                        return null;

                    values = [];
                }
                else if (split >= 0)
                    values = [token[(split + 1)..]];
                else if (i + 1 < arguments.Length && !arguments[i + 1].StartsWith('-'))
                    values = [arguments[++i]];
                else if (parameter.ValueOptional)
                    values = [];
                else
                    return null;
            }
            else
            {
                if (position >= positional.Length)
                    return null;

                parameter = positional[position];
                values = [token];

                if (!parameter.Repeatable)
                    position++;
            }

            if (parameter.Sensitive || values.Any(value => string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl)) ||
                (parameter.Choices.Length > 0 && values.Any(value => !parameter.Choices.Contains(value, StringComparer.Ordinal))))
                return null;

            if (fields.TryGetValue(parameter.Name, out var existing))
            {
                if (!parameter.Repeatable || existing.Values.Length == 0 || values.Length == 0)
                    return null;

                values = [.. existing.Values, .. values];
            }

            fields[parameter.Name] = new(true, values);
        }

        return fields;
    }

    internal static BuilderDraft Build(BuilderCommand command, IReadOnlyDictionary<string, BuilderValue> fields)
    {
        var tokens = command.Name.Split(' ').ToList();
        var problems = new List<string>();
        bool positionalGap = false;

        foreach (var parameter in command.Parameters)
        {
            if (parameter.Sensitive)
            {
                if (parameter.Required)
                    problems.Add(parameter.Name + " requires protected credentials.");

                continue;
            }

            var field = fields.GetValueOrDefault(parameter.Name);
            bool included = field?.Included == true;
            var values = included ? field!.Values : [];

            if (parameter.Position.HasValue)
            {
                if (!included || values.Length == 0)
                {
                    positionalGap = true;

                    if (parameter.Required)
                        problems.Add(parameter.Name + " is required.");

                    continue;
                }

                if (positionalGap)
                    problems.Add(parameter.Name + " cannot follow an omitted positional argument.");
            }
            else if (!included)
            {
                if (parameter.Required)
                    problems.Add(parameter.Name + " is required.");

                continue;
            }

            if (!parameter.TakesValue)
            {
                tokens.Add(parameter.Name);
                continue;
            }

            if (values.Length == 0)
            {
                if (parameter.ValueOptional && !parameter.Position.HasValue)
                    tokens.Add(parameter.Name);
                else
                    problems.Add(parameter.Name + " needs a value.");

                continue;
            }

            if (!parameter.Repeatable && values.Length > 1)
                problems.Add(parameter.Name + " accepts a single value.");

            foreach (string value in values)
            {
                if (string.IsNullOrWhiteSpace(value))
                    problems.Add(parameter.Name + " needs a value.");

                if (parameter.Choices.Length > 0 &&
                    !parameter.Choices.Contains(value, StringComparer.OrdinalIgnoreCase))
                    problems.Add(parameter.Name + " requires a listed choice.");

                // Preserve value boundaries, including values beginning with '-'.
                if (parameter.Position.HasValue)
                {
                    if (value.StartsWith('-'))
                        problems.Add(parameter.Name + " cannot begin with an option prefix in this console.");

                    tokens.Add(value);
                }
                else if (value.StartsWith('-'))
                    tokens.Add(parameter.Name + "=" + value);
                else
                {
                    tokens.Add(parameter.Name);
                    tokens.Add(value);
                }
            }
        }

        return new(string.Join(' ', tokens.Select(ConsoleCompletion.Quote)), problems.Distinct().ToArray());
    }
}
