using System.Text;
using System.Text.Json;

namespace Gondwana.Tooling.Studio.Core.Commands;

/// <summary>Parses console text without shell expansion or interpretation.</summary>
public static class ConsoleCommandInput
{
    /// <summary>Tokenizes whitespace and double-quoted arguments, preserving ordinary Windows path separators.</summary>
    /// <remarks>A literal double quote inside a quoted argument is written as two consecutive quotes.
    /// Backslashes are always literal. No environment variables, pipes, redirects or shell syntax are evaluated.</remarks>
    public static string[] Parse(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var tokens = new List<string>();
        var current = new StringBuilder();
        bool quoted = false;
        bool started = false;

        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];

            if (c == '"')
            {
                if (quoted && i + 1 < input.Length && input[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                    quoted = !quoted;

                started = true;
            }
            else if (!quoted && char.IsWhiteSpace(c))
            {
                if (started)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    started = false;
                }
            }
            else
            {
                current.Append(c);
                started = true;
            }
        }

        if (quoted)
            throw new FormatException("Close the quoted argument before running the command.");

        if (started)
            tokens.Add(current.ToString());

        if (tokens.Count > 0 && tokens[0].Equals("gondwana", StringComparison.OrdinalIgnoreCase))
            tokens.RemoveAt(0);

        return tokens.ToArray();
    }

    /// <summary>Validates the initial console's read-only execution boundary against the live catalog.</summary>
    /// <returns>A safe command label that does not echo user-supplied values.</returns>
    public static string ValidateReadOnly(CliCatalogSnapshot snapshot, IReadOnlyList<string> arguments) =>
        ValidateDraft(snapshot, arguments, requireReadOnly: true);

    // Draft validation permits non-read-only command text for review, never execution.
    // All actual execution must continue through ValidateReadOnly.
    internal static string ValidateDraft(
        CliCatalogSnapshot snapshot, IReadOnlyList<string> arguments, bool requireReadOnly)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(arguments);

        if (arguments.Count == 0)
            throw new InvalidOperationException("Enter a Gondwana command.");

        if (arguments.Count == 1 && arguments[0] is "--help" or "-h" or "--version")
            return arguments[0];

        JsonElement selected = default;
        int depth = 0;

        foreach (var command in snapshot.Catalog.GetProperty("commands").EnumerateArray())
        {
            var name = command.GetProperty("name").GetString()!;
            var parts = name.Split(' ');

            if (parts.Length <= depth || parts.Length > arguments.Count)
                continue;

            if (!parts.Select((part, i) => part == arguments[i]).All(match => match))
                continue;

            selected = command;
            depth = parts.Length;
        }

        if (depth == 0)
        {
            if (arguments.Count == 2 && arguments[1] is "--help" or "-h" &&
                snapshot.Catalog.GetProperty("groups").EnumerateArray()
                    .Any(group => group.GetProperty("name").GetString() == arguments[0]))
                return arguments[0] + " --help";

            throw new InvalidOperationException("Unknown Gondwana command. Enter 'commands' to list available commands.");
        }

        string label = selected.GetProperty("name").GetString()!;

        if (arguments.Count == depth + 1 && arguments[depth] is "--help" or "-h")
            return label + " --help";

        if (requireReadOnly && selected.GetProperty("effect").GetString() != "readOnly")
            throw new InvalidOperationException("This command is not classified as read-only. File-changing and external commands will be enabled with Studio's document-safety integration.");

        // Reject abbreviated, combined and unknown options in this initial console.
        // CLI validation remains authoritative for the recognized option values.
        var options = new Dictionary<string, bool>(StringComparer.Ordinal);

        foreach (var option in selected.GetProperty("options").EnumerateArray())
        {
            bool sensitive = option.GetProperty("sensitive").GetBoolean();

            foreach (var alias in option.GetProperty("aliases").EnumerateArray())
                options.Add(alias.GetString()!, sensitive);
        }

        for (int i = depth; i < arguments.Count; i++)
        {
            string token = arguments[i];

            if (!token.StartsWith('-'))
                continue;

            int separator = token.IndexOfAny(['=', ':']);
            var name = separator < 0 ? token : token[..separator];

            if (!options.TryGetValue(name, out bool sensitive))
                throw new InvalidOperationException("Unsupported option. Use the full option name shown in command help.");

            if (sensitive)
                throw new InvalidOperationException("Protected credentials are not accepted by the initial console. Use the existing Studio editor or the standalone CLI.");
        }

        return label;
    }
}
