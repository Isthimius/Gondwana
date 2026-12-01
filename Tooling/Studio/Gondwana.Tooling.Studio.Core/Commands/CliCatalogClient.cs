using System.Text;
using System.Text.Json;

namespace Gondwana.Tooling.Studio.Core.Commands;

/// <summary>The version-checked command catalog returned by the CLI.</summary>
public sealed record CliCatalogSnapshot(string CliVersion, int SchemaVersion, JsonElement Catalog);

/// <summary>Reads the catalog over the same process boundary used for normal commands.</summary>
public sealed class CliCatalogClient(CliProcessRunner runner)
{
    /// <summary>The catalog schema supported by this Studio build.</summary>
    public const int SupportedSchemaVersion = 1;

    private const int MaxCatalogCharacters = 4 * 1024 * 1024;

    /// <summary>Loads a bounded JSON catalog and rejects incompatible CLI builds.</summary>
    /// <param name="workingDirectory">The absolute directory used for execution.</param>
    /// <param name="expectedVersion">Studio's assembly informational version, including build identity.</param>
    /// <param name="cancellationToken">Cancellation for the discovery process.</param>
    public async Task<CliCatalogSnapshot> ReadAsync(
        string workingDirectory,
        string expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedVersion);
        var json = new StringBuilder();

        var result = await runner.RunAsync(
            ["commands", "--json"],
            workingDirectory,
            chunk =>
            {
                if (chunk.Stream != CliOutputStream.StandardOutput)
                    return;

                if (chunk.Text.Length > MaxCatalogCharacters - json.Length)
                    throw new InvalidDataException("The Gondwana CLI catalog exceeds the supported size.");

                json.Append(chunk.Text);
            },
            cancellationToken).ConfigureAwait(false);

        if (result.ExitCode != 0)
            throw new InvalidOperationException($"Gondwana CLI catalog discovery failed (exit code {result.ExitCode}).");

        return Parse(json.ToString(), expectedVersion);
    }

    internal static CliCatalogSnapshot Parse(string json, string expectedVersion)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schemaVersion", out var schema) ||
            schema.ValueKind != JsonValueKind.Number ||
            !schema.TryGetInt32(out int version) ||
            version != SupportedSchemaVersion)
            throw new InvalidDataException("The Gondwana CLI command catalog schema is unsupported.");

        if (!root.TryGetProperty("cliVersion", out var cliVersion) ||
            cliVersion.ValueKind != JsonValueKind.String ||
            !StringComparer.Ordinal.Equals(cliVersion.GetString(), expectedVersion))
            throw new InvalidDataException("The Gondwana CLI version does not match Studio. Rebuild both projects or extract the matching distribution.");

        if (!root.TryGetProperty("groups", out var groups) || groups.ValueKind != JsonValueKind.Array ||
            !root.TryGetProperty("commands", out var commands) || commands.ValueKind != JsonValueKind.Array ||
            commands.GetArrayLength() == 0)
            throw new InvalidDataException("The Gondwana CLI command catalog is incomplete.");

        return new(expectedVersion, version, root.Clone());
    }
}
