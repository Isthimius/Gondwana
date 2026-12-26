using System.ComponentModel;
using Gondwana.Assets;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.Assets;

internal sealed class AssetsListCommand : Command<AssetsListCommand.Settings>
{
    /// <summary>
    /// Defines command-line settings for AssetsListCommand.
    /// </summary>
    public class Settings : CommandSettings
    {
        /// <summary>
        /// Gets or sets the file.
        /// </summary>
        [CommandArgument(0, "<file>")]
        [Description("The asset file to inspect.")]
        public string File { get; init; } = string.Empty;

        /// <summary>
        /// Gets or sets the type filter.
        /// </summary>
        [CommandOption("-t|--type")]
        [Description("Filter by asset type (e.g. Image, Audio, Video, Font, Svg, Misc).")]
        public string? TypeFilter { get; init; }

        /// <summary>
        /// Gets or sets the password used to open the assets file.
        /// </summary>
        [CommandOption("-p|--password")]
        [Description("Password required to open a password-protected or encrypted bundle.")]
        public string? Password { get; init; }
    }

    /// <inheritdoc/>
    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken) =>
        Display(settings, summary: false);

    internal static int Display(Settings settings, bool summary)
    {
        try
        {
            AssetTypes? filter = null;

            if (settings.TypeFilter is not null)
            {
                if (!Enum.TryParse<AssetTypes>(settings.TypeFilter, true, out var parsed) || !Enum.IsDefined(parsed))
                    throw new ArgumentException("Unknown asset type: " + settings.TypeFilter);

                filter = parsed;
            }

            using var bundle = BundleHelper.Open(settings.File, settings.Password, testData: false);

            var entries = bundle.GetAllEntries().OrderBy(e => e.AssetType)
                .ThenBy(e => e.AssetName, StringComparer.Ordinal).ToArray();

            if (summary)
            {
                AnsiConsole.WriteLine($"Bundle: {Path.GetFullPath(settings.File)}");
                AnsiConsole.WriteLine($"Entries: {entries.Length}");
                AnsiConsole.WriteLine($"Bundle size: {new FileInfo(settings.File).Length} bytes");

                if (AssetPackManifest.Read(bundle) is { } manifest)
                    DisplayPack(manifest);
            }

            var table = new Table().AddColumn("Type").AddColumn("Name").AddColumn("Bytes");

            foreach (var entry in entries.Where(e => filter is null || e.AssetType == filter))
            {
                using var stream = bundle[entry.AssetType, entry.AssetName]!;

                table.AddRow(
                    entry.AssetType.ToString(),
                    Markup.Escape(entry.AssetName),
                    stream.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            AnsiConsole.Write(table);
            return 0;
        }
        catch (Exception ex)
        {
            return ProjectCommand.Fail(ex);
        }
    }

    private static void DisplayPack(AssetPackManifest manifest)
    {
        AnsiConsole.WriteLine($"Asset pack: {manifest.Id} {manifest.Version} ({manifest.DisplayName})");
        AnsiConsole.WriteLine($"Manifest schema: {manifest.SchemaVersion}");

        if (manifest.Author is not null)
            AnsiConsole.WriteLine($"Author: {manifest.Author}");

        if (manifest.Description is not null)
            AnsiConsole.WriteLine($"Description: {manifest.Description}");

        if (manifest.License is not null)
            AnsiConsole.WriteLine($"License: {manifest.License}");

        if (manifest.LicenseEntry is not null)
            AnsiConsole.WriteLine($"License entry: {manifest.LicenseEntry}");

        if (manifest.ThumbnailEntry is not null)
            AnsiConsole.WriteLine($"Thumbnail: {manifest.ThumbnailEntry}");

        if (manifest.MinimumEngineVersion is not null)
            AnsiConsole.WriteLine($"Minimum engine: {manifest.MinimumEngineVersion}");

        foreach (var dependency in manifest.Dependencies)
            AnsiConsole.WriteLine($"Requires: {dependency.Id} {dependency.Version}");
    }
}
