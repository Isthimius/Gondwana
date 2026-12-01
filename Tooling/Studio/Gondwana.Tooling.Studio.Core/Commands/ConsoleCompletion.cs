using System.Text;
using System.Text.Json;

namespace Gondwana.Tooling.Studio.Core.Commands;

internal sealed record ConsoleSuggestion(string Text, string Description, string Insertion, bool AppendSpace = true)
{
    public string DisplayText => Description.Length == 0 ? Text : $"{Text}  —  {Description}";
}

internal sealed record ConsoleCompletionResult(
    int Start, int Length, string Assistance, IReadOnlyList<ConsoleSuggestion> Suggestions);

internal sealed record ConsoleValueContext(
    string Command, string Parameter, string Kind, string Prefix, string[] Extensions,
    IReadOnlyDictionary<string, string> Values, string? ArchiveParameter,
    string? EntryType, string? EntryTypeParameter);

/// <summary>Catalog-driven assistance; execution remains subject to the independent console gate.</summary>
internal static class ConsoleCompletion
{
    private sealed record Token(int Start, int Length, string Value);

    internal static string Quote(string value) =>
        value.Length == 0 || value.Any(c => char.IsWhiteSpace(c) || c == '"')
            ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : value;

    internal static ConsoleCompletionResult Complete(
        CliCatalogSnapshot catalog,
        string input,
        int caret,
        Func<ConsoleValueContext, CancellationToken, IEnumerable<ConsoleSuggestion>> completeValue,
        CancellationToken cancellationToken = default)
    {
        caret = Math.Clamp(caret, 0, input.Length);
        var tokens = Tokenize(input);
        int active = tokens.FindIndex(t => caret >= t.Start && caret <= t.Start + t.Length);
        var current = active < 0 ? new Token(caret, 0, "") : tokens[active];
        var before = tokens.Where(t => t.Start + t.Length <= current.Start && t != current)
            .Select(t => t.Value).ToList();
        string prefix = Tokenize(input[current.Start..caret]).FirstOrDefault()?.Value ?? "";

        if (before.Count > 0 && before[0].Equals("gondwana", StringComparison.OrdinalIgnoreCase))
            before.RemoveAt(0);

        var commands = catalog.Catalog.GetProperty("commands").EnumerateArray().ToArray();
        var groups = catalog.Catalog.GetProperty("groups").EnumerateArray().ToArray();
        var suggestions = new List<ConsoleSuggestion>();

        ConsoleCompletionResult Result(string help) => new(current.Start, current.Length, help,
            suggestions.DistinctBy(s => s.Insertion, StringComparer.OrdinalIgnoreCase).Take(100).ToArray());

        void Add(string value, string description, bool appendSpace = true)
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                suggestions.Add(new(value, description, Quote(value), appendSpace));
        }

        var path = string.Join(' ', before);
        var parent = path.Length == 0 ? "" : path + " ";

        foreach (var group in groups)
        {
            string name = String(group, "name");

            if (name.StartsWith(parent, StringComparison.Ordinal) && !name[parent.Length..].Contains(' '))
                Add(name[parent.Length..], String(group, "description"));
        }

        foreach (var command in commands)
        {
            string name = String(command, "name");

            if (name.StartsWith(parent, StringComparison.Ordinal) && !name[parent.Length..].Contains(' '))
                Add(name[parent.Length..], Description(command));
        }

        if (before.Count == 0)
        {
            Add("--help", "Show CLI help");
            Add("--version", "Show CLI version");
        }
        else if (groups.Any(group => String(group, "name") == path))
            Add("--help", "Show group help");

        if (before.Count == 0 || (suggestions.Count > 0 &&
            !commands.Any(command => String(command, "name") == path && Flag(command, "isDefault"))))
            return Result("Choose a command or group. Tab accepts a suggestion; F1 opens help.");

        var selected = commands.Where(c =>
            path == String(c, "name") || path.StartsWith(String(c, "name") + " ", StringComparison.Ordinal))
            .OrderByDescending(c => String(c, "name").Length).FirstOrDefault();

        if (selected.ValueKind == JsonValueKind.Undefined)
            return Result("Choose a command from the CLI catalog.");

        string commandName = String(selected, "name");
        int depth = commandName.Split(' ').Length;
        var options = selected.GetProperty("options").EnumerateArray().ToArray();
        var positionals = selected.GetProperty("arguments").EnumerateArray().ToArray();
        var used = new HashSet<string>(StringComparer.Ordinal);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        int positional = 0;
        JsonElement pending = default;

        JsonElement FindOption(string name) => options.FirstOrDefault(p =>
            p.GetProperty("aliases").EnumerateArray().Any(a => a.GetString() == name));

        for (int i = depth; i < before.Count; i++)
        {
            string token = before[i];

            if (pending.ValueKind != JsonValueKind.Undefined)
            {
                if (!token.StartsWith('-'))
                {
                    values[String(pending, "name")] = token;
                    pending = default;
                    continue;
                }

                pending = default;
            }

            if (token.StartsWith('-'))
            {
                int split = token.IndexOfAny(['=', ':']);
                var option = FindOption(split < 0 ? token : token[..split]);

                if (option.ValueKind == JsonValueKind.Undefined)
                    return Result("Unknown option. F1 shows command help.");

                string name = String(option, "name");
                used.Add(name);

                if (split >= 0)
                    values[name] = token[(split + 1)..];
                else if (Flag(option, "takesValue"))
                    pending = option;
            }
            else if (positional < positionals.Length)
            {
                var parameter = positionals[positional];
                values[String(parameter, "name")] = token;

                if (!Flag(parameter, "repeatable"))
                    positional++;
            }
        }

        string signature = commandName + " " + string.Join(' ', positionals.Select(p => String(p, "template")))
            + (options.Length > 0 ? " [options]" : "");
        var missing = positionals.Skip(positional).Where(p => Flag(p, "required")).Select(p => String(p, "name"))
            .Concat(options.Where(p => Flag(p, "required") && !used.Contains(String(p, "name"))).Select(p => String(p, "name")));
        string help = signature.TrimEnd() + " — " + Description(selected);
        string required = string.Join(", ", missing);

        if (required.Length > 0)
            help += " | Required: " + required;

        // Do not use sensitive values for completion, or offer sensitive options.
        if (options.Any(p => Flag(p, "sensitive") && used.Contains(String(p, "name"))))
            return Result("Protected credential options are unavailable in this console.");

        string inlineOption = "";
        int separator = prefix.StartsWith('-') ? prefix.IndexOfAny(['=', ':']) : -1;

        if (separator >= 0)
        {
            pending = FindOption(prefix[..separator]);
            inlineOption = prefix[..(separator + 1)];
            prefix = prefix[(separator + 1)..];

            if (pending.ValueKind == JsonValueKind.Undefined)
                return Result("Unknown option.");
        }

        if (pending.ValueKind == JsonValueKind.Undefined && prefix.StartsWith('-'))
        {
            foreach (var option in options.Where(p => !Flag(p, "sensitive") &&
                         (Flag(p, "repeatable") || !used.Contains(String(p, "name")))))
            {
                foreach (var alias in option.GetProperty("aliases").EnumerateArray())
                    Add(alias.GetString()!, ParameterDescription(option));
            }

            Add("--help", "Show command help");
            return Result(help);
        }

        var parameterAtCaret = pending.ValueKind != JsonValueKind.Undefined
            ? pending
            : positional < positionals.Length ? positionals[positional] : default;

        if (parameterAtCaret.ValueKind != JsonValueKind.Undefined)
        {
            if (Flag(parameterAtCaret, "sensitive"))
                return Result("Protected credential options are unavailable in this console.");

            help += " | " + ParameterDescription(parameterAtCaret);

            foreach (var choice in parameterAtCaret.GetProperty("choices").EnumerateArray())
                Add(choice.GetString()!, String(parameterAtCaret, "description"));

            var context = new ConsoleValueContext(commandName, String(parameterAtCaret, "name"),
                String(parameterAtCaret, "kind"), prefix,
                parameterAtCaret.GetProperty("extensions").EnumerateArray().Select(e => e.GetString()!).ToArray(),
                values, OptionalString(parameterAtCaret, "archiveParameter"),
                OptionalString(parameterAtCaret, "entryType"), OptionalString(parameterAtCaret, "entryTypeParameter"));

            foreach (var suggestion in completeValue(context, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                suggestions.Add(suggestion);
            }

            if (inlineOption.Length > 0)
            {
                for (int i = 0; i < suggestions.Count; i++)
                    suggestions[i] = suggestions[i] with { Insertion = inlineOption + suggestions[i].Insertion };
            }
        }

        if (prefix.Length == 0 && pending.ValueKind == JsonValueKind.Undefined)
        {
            foreach (var option in options.Where(p => !Flag(p, "sensitive") &&
                         (Flag(p, "repeatable") || !used.Contains(String(p, "name")))))
                Add(String(option, "name"), ParameterDescription(option));

            Add("--help", "Show command help");
        }

        return Result(help);
    }

    internal static string HelpCommand(CliCatalogSnapshot catalog, string input)
    {
        var words = Tokenize(input).Select(t => t.Value).ToList();

        if (words.Count > 0 && words[0].Equals("gondwana", StringComparison.OrdinalIgnoreCase))
            words.RemoveAt(0);

        string path = string.Join(' ', words);
        var names = catalog.Catalog.GetProperty("commands").EnumerateArray()
            .Concat(catalog.Catalog.GetProperty("groups").EnumerateArray())
            .Select(c => String(c, "name"));
        string? name = names.Where(n => path == n || path.StartsWith(n + " ", StringComparison.Ordinal))
            .OrderByDescending(n => n.Length).FirstOrDefault();
        return name is null ? "help" : name + " --help";
    }

    private static string String(JsonElement element, string property) =>
        element.GetProperty(property).GetString() ?? "";

    private static string? OptionalString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) ? value.GetString() : null;

    private static bool Flag(JsonElement element, string property) => element.GetProperty(property).GetBoolean();

    private static string Description(JsonElement command) =>
        String(command, "description") + (String(command, "effect") == "readOnly" ? "" : " (help only in Studio)");

    private static string ParameterDescription(JsonElement parameter) =>
        String(parameter, "template") + " — " + String(parameter, "description") +
        (Flag(parameter, "required") ? " (required)" : "");

    private static List<Token> Tokenize(string input)
    {
        var tokens = new List<Token>();
        var value = new StringBuilder();
        bool quoted = false;
        int start = -1;

        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];

            if (!quoted && char.IsWhiteSpace(c))
            {
                if (start >= 0)
                {
                    tokens.Add(new(start, i - start, value.ToString()));
                    start = -1;
                    value.Clear();
                }

                continue;
            }

            if (start < 0)
                start = i;

            if (c == '"')
            {
                if (quoted && i + 1 < input.Length && input[i + 1] == '"')
                {
                    value.Append('"');
                    i++;
                }
                else
                    quoted = !quoted;
            }
            else
                value.Append(c);
        }

        if (start >= 0)
            tokens.Add(new(start, input.Length - start, value.ToString()));

        return tokens;
    }
}
