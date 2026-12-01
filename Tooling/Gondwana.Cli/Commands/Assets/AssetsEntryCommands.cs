using System.ComponentModel;
using System.Security.Cryptography;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using ICSharpCode.SharpZipLib.Zip;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.Assets;

/// <summary>Shared options for editing one existing archive.</summary>
internal class AssetsEntrySettings : CommandSettings
{
    [CommandArgument(0, "<source>")]
    [Description("Loose source file; never removed.")]
    public string Source { get; init; } = "";

    [CommandArgument(1, "<archive>")]
    [Description("Existing Gondwana asset archive.")]
    public string Archive { get; init; } = "";

    [CommandOption("--entry")]
    [Description("Exact destination entry name.")]
    public string? Entry { get; init; }

    [CommandOption("-t|--type")]
    [Description("AssetTypes value.")]
    public string? Type { get; init; }

    [CommandOption("-p|--password")]
    [Description("Password for the existing archive, if protected.")]
    public string? Password { get; init; }

    [CommandOption("--commit")]
    [Description("Persist the operation; otherwise preview only.")]
    public bool Commit { get; init; }
}

/// <summary>Imports a loose asset with optional dependency closure.</summary>
internal sealed class AssetsImportCommand : Command<AssetsImportCommand.Settings>
{
    public sealed class Settings : AssetsEntrySettings
    {
        [CommandOption("--dependencies")]
        [Description("Import the known dependency closure instead of retaining external references.")]
        public bool Dependencies { get; init; }
    }

    /// <inheritdoc/>
    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken) =>
        AssetsEntryOperation.Run(
            settings,
            (archive, source, token) =>
            {
                var type = AssetsEntryOperation.ParseType(settings.Type, source);
                var name = settings.Entry ?? Path.GetFileName(source);
                var plan = AssetImportPlan.Create(
                    archive,
                    [new(source, type, name)],
                    settings.Dependencies,
                    token);

                foreach (var line in plan.Preview)
                    AnsiConsole.WriteLine(line);

                return settings.Commit ? plan.Apply(token) > 0 : plan.AdditionCount > 0;
            },
            cancellationToken);
}

/// <summary>Replaces the raw bytes of an exact existing entry.</summary>
internal sealed class AssetsReplaceCommand : Command<AssetsReplaceCommand.Settings>
{
    public sealed class Settings : AssetsEntrySettings
    {
        [CommandOption("--raw")]
        [Description("Acknowledge raw replacement of native definitions without reference rewriting.")]
        public bool Raw { get; init; }
    }

    /// <inheritdoc/>
    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken) =>
        AssetsEntryOperation.Run(
            settings,
            (archive, source, token) =>
            {
                if (settings.Type is null || string.IsNullOrWhiteSpace(settings.Entry))
                    throw new ArgumentException("Replacement requires --type and --entry.");

                var type = AssetsEntryOperation.ParseType(settings.Type, source);
                SafeFilePath.ValidateRelative(settings.Entry);

                if (DefinitionReferenceDiscovery.Native(type))
                {
                    AnsiConsole.WriteLine("Native replacement is raw: logical members and references are not checked or rewritten.");

                    if (!settings.Raw)
                        throw new ArgumentException("Native definition replacement requires explicit --raw.");
                }

                token.ThrowIfCancellationRequested();
                var bytes = File.ReadAllBytes(source);
                using var session = new AssetEditSession(archive, initiallySaved: true);
                var changed = session.Replace(type, settings.Entry, bytes, confirmNonUndoable: _ => true);
                AnsiConsole.WriteLine(changed
                    ? $"Replace {type}/{settings.Entry} with {bytes.Length} bytes."
                    : "Identical bytes; no replacement needed.");

                return changed;
            },
            cancellationToken);
}

internal static class AssetsEntryOperation
{
    internal static AssetTypes ParseType(string? value, string source)
    {
        if (value is null)
            return AssetImportPlan.InferType(source);

        if (!Enum.TryParse<AssetTypes>(value, ignoreCase: true, out var type) || !Enum.IsDefined(type))
            throw new ArgumentException($"Invalid asset type '{value}'.");

        return type;
    }

    internal static int Run(
        AssetsEntrySettings settings,
        Func<AssetsFile, string, CancellationToken, bool> edit,
        CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var path = Path.GetFullPath(settings.Archive);
            var source = Path.GetFullPath(settings.Source);
            DefinitionReferenceDiscovery.CheckPath(path);
            DefinitionReferenceDiscovery.CheckPath(source);

            if (DefinitionReferenceDiscovery.Paths.Equals(path, source))
                throw new ArgumentException("The archive cannot be its own source.");

            if (!File.Exists(path))
                throw new FileNotFoundException("An existing destination archive is required.", path);

            if (!File.Exists(source))
                throw new FileNotFoundException("Source file not found.", source);

            var expected = SHA256.HashData(File.ReadAllBytes(path));
            bool encrypt;
            bool protectedArchive;

            using (var zip = new ZipFile(File.OpenRead(path)))
            {
                encrypt = zip.Cast<ZipEntry>().Any(entry => entry.IsFile && entry.AESKeySize > 0);
                protectedArchive = zip.Cast<ZipEntry>().Any(entry => entry.IsFile && entry.IsCrypted);
            }

            var password = protectedArchive ? settings.Password : null;
            AssetsFile.Validate(path, password);
            using var archive = AssetsFile.LoadOrCreate(path, password, encrypt, register: false);

            foreach (var entry in archive.GetAllEntries())
                SafeFilePath.ValidateRelative(entry.AssetName);

            AssetArchivePersistence.CheckVersion(path, expected);
            var changed = edit(archive, source, token);
            token.ThrowIfCancellationRequested();

            if (settings.Commit && changed)
            {
                DefinitionReferenceDiscovery.CheckPath(path);
                AssetArchivePersistence.Commit(
                    archive,
                    path,
                    expected,
                    () => token.ThrowIfCancellationRequested());

                AnsiConsole.WriteLine("Archive updated.");
            }
            else if (!settings.Commit)
                AnsiConsole.WriteLine("Preview only. Use --commit to persist changes.");
            else
                AnsiConsole.WriteLine("No changes; archive unchanged.");

            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.WriteLine(ex.Message);
            return 1;
        }
    }
}
