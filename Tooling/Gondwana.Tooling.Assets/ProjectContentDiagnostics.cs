using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using SkiaSharp;

namespace Gondwana.Tooling.Assets;

/// <summary>Read-only inventory and diagnostics for a declared authoring scope.</summary>
public sealed record ProjectContentReport(
    string Scope,
    int ArchiveCount,
    int DefinitionDocumentCount,
    int ValidatedMemberCount,
    int InspectedFileCount,
    int ReferenceCount,
    IReadOnlyList<ProjectExternalReference> ExternalReferences,
    IReadOnlyList<ReferenceScanProblem> Problems,
    bool IsCancelled)
{
    /// <summary>Whether all checks completed without reported failures.</summary>
    public bool IsValid => !IsCancelled && Problems.Count == 0;

    /// <summary>Selected physical diagnostic root, or null for a full-scope scan.</summary>
    public string? Target { get; init; }

    /// <summary>Number of native documents visited for diagnostics, distinct from inventory size.</summary>
    public int CheckedDocumentCount { get; init; }
}

/// <summary>An authored URI that was recorded but never fetched.</summary>
public sealed record ProjectExternalReference(string Source, string Uri);

/// <summary>Extends semantic reference discovery with project-wide content checks.</summary>
public sealed class ProjectContentDiagnostics
{
    private int _archives;
    private int _documents;
    private int _members;
    private int _checkedDocuments;
    private readonly List<ReferenceScanProblem> _problems = [];
    private readonly Dictionary<string, PackDefinitionDocument> _parsed = new(StringComparer.Ordinal);

    private readonly Dictionary<(string Document, string Selector), Dictionary<string, (long Columns, long Rows)>> _regionGrids = new();

    internal IReadOnlyList<ReferenceScanProblem> Problems => _problems;

    internal ProjectContentDiagnostics()
    {
    }

    /// <summary>Inspects loose and packed definitions without modifying content or registering runtime assets.</summary>
    public static ProjectContentReport Scan(
        string scope,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        ScanCore(scope, null, credentials, cancellation);

    /// <summary>Checks one native document or archive and its reachable dependencies, using the declared scope for logical lookup.</summary>
    public static ProjectContentReport ScanTarget(
        string scope,
        AssetLocation target,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        ScanCore(scope, target ?? throw new ArgumentNullException(nameof(target)), credentials, cancellation);

    private static ProjectContentReport ScanCore(
        string scope,
        AssetLocation? target,
        Func<string, string?>? credentials,
        CancellationToken cancellation)
    {
        var project = new ProjectContentDiagnostics();
        var scan = DefinitionReferenceDiscovery.InspectCore(scope, credentials, project, target, cancellation: cancellation);
        var problems = scan.Problems.Concat(project._problems)
            .Distinct()
            .OrderBy(p => p.Source, StringComparer.Ordinal)
            .ThenBy(p => p.Message, StringComparer.Ordinal)
            .ToArray();
        var external = scan.ExternalReferences
            .Select(reference => new ProjectExternalReference(reference.Source.ToString(), reference.Uri))
            .Distinct()
            .OrderBy(reference => reference.Source, StringComparer.Ordinal)
            .ThenBy(reference => reference.Uri, StringComparer.Ordinal)
            .ToArray();

        return new ProjectContentReport(
            scan.Scope,
            project._archives,
            project._documents,
            project._members,
            scan.InspectedFiles.Count,
            scan.References.Count,
            external,
            problems,
            scan.IsCancelled)
        {
            Target = target?.ToString(),
            CheckedDocumentCount = project._checkedDocuments
        };
    }

    internal void CaptureInventory(DefinitionReferenceDiscovery scan, IEnumerable<string> scopeFiles)
    {
        _archives = scopeFiles.Count(AssetArchiveFormat.IsArchive);
        _documents = scan.Included.Count(key => PackDefinitionDocument.IsNative(scan.Contents[key].Location.AssetType));
    }

    internal void CountDocument(AssetLocation location)
    {
        if (PackDefinitionDocument.IsNative(location.AssetType))
            _checkedDocuments++;
    }

    internal void CheckDocument(
        DefinitionReferenceDiscovery scan,
        DefinitionReferenceDiscovery.Content content,
        int referenceStart,
        CancellationToken cancellation)
    {
        if (content.Document is null)
            return;

        var images = new Dictionary<string, DefinitionReference>(StringComparer.Ordinal);
        var sheets = new Dictionary<(string Member, string Selector), (DefinitionReference Reference, Dictionary<string, (long Columns, long Rows)> Regions)>();

        for (int i = referenceStart; i < scan.Found.Count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var reference = scan.Found[i];

            if (reference.Target.AssetType == AssetTypes.Image)
                images.TryAdd(reference.Member, reference);
            else if (reference.Target.AssetType == AssetTypes.TilesheetDefinition && reference.Selector is { } selector)
                sheets.TryAdd((reference.Member, selector), (reference, GetRegions(scan, reference, selector)));
        }

        foreach (var (identity, member) in content.Document.Members())
        {
            cancellation.ThrowIfCancellationRequested();
            _members++;

            try
            {
                switch (member)
                {
                    case TilesheetDefinition sheet:
                        CheckImage(scan, content.Location, sheet, images.GetValueOrDefault(identity));
                        break;
                    case AnimationDefinition animation:
                        foreach (var frame in animation.Frames)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            CheckFrame(sheets, content.Location, identity, frame.Tilesheet, frame.RegionName, frame.XTile, frame.YTile);
                        }

                        break;
                    case SceneDefinition scene:
                        foreach (var layer in scene.Layers)
                        {
                            foreach (var tile in layer.Tiles)
                            {
                                cancellation.ThrowIfCancellationRequested();

                                if (tile.Frame is { } frame)
                                    CheckFrame(sheets, content.Location, identity, frame.Tilesheet, frame.RegionName, frame.XTile, frame.YTile);
                            }

                            foreach (var placement in layer.Sprites)
                            {
                                cancellation.ThrowIfCancellationRequested();

                                if (placement.Overrides?.Frame is { } artworkFrame)
                                    CheckFrame(sheets, content.Location, identity, artworkFrame.Tilesheet, artworkFrame.RegionName, artworkFrame.XTile, artworkFrame.YTile);
                            }
                        }

                        break;
                    case SpriteDefinition sprites:
                        if (sprites.Frame is { } artwork)
                            CheckFrame(sheets, content.Location, identity, artwork.Tilesheet, artwork.RegionName, artwork.XTile, artwork.YTile);

                        break;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _problems.Add(new(
                    content.Location,
                    $"Member '{identity}': {ex.Message}",
                    kind: DefinitionReferenceDiscovery.Classify(ex)));
            }
        }
    }

    private void CheckImage(
        DefinitionReferenceDiscovery scan,
        AssetLocation owner,
        TilesheetDefinition sheet,
        DefinitionReference? reference)
    {
        // Unresolved references already carry semantic discovery diagnostics.
        if (reference is null)
            return;

        var image = scan.Resolve(reference.Target, AssetTypes.Image, null);
        using var stream = new MemoryStream(image.Bytes, writable: false);
        using var codec = SKCodec.Create(stream);

        if (codec is null)
            throw new InvalidDataException("Source image is unreadable or has an unsupported format.");

        foreach (var error in TilesheetDefinitionValidator.Validate(sheet, codec.Info.Width, codec.Info.Height))
        {
            _problems.Add(new(
                owner,
                $"Tilesheet '{sheet.Name}': {error}",
                reference));
        }
    }

    private void CheckFrame(
        Dictionary<(string Member, string Selector), (DefinitionReference Reference, Dictionary<string, (long Columns, long Rows)> Regions)> sheets,
        AssetLocation owner,
        string member,
        string tilesheet,
        string regionName,
        int x,
        int y)
    {
        if (!sheets.TryGetValue((member, tilesheet), out var target))
            return;

        var reference = target.Reference;

        if (!target.Regions.TryGetValue(regionName, out var grid))
        {
            _problems.Add(new(
                owner,
                $"Member '{member}': missing region '{regionName}' in tilesheet '{tilesheet}'.",
                reference,
                ReferenceProblemKind.Missing));
            return;
        }

        var (columns, rows) = grid;

        if (x < 0 || y < 0 || x >= columns || y >= rows)
        {
            _problems.Add(new(
                owner,
                $"Member '{member}': frame ({x}, {y}) is outside tilesheet '{tilesheet}' region '{regionName}' ({columns} x {rows}).",
                reference));
        }
    }

    private Dictionary<string, (long Columns, long Rows)> GetRegions(
        DefinitionReferenceDiscovery scan,
        DefinitionReference reference,
        string selector)
    {
        var key = (DefinitionReferenceDiscovery.Key(reference.Target), selector);

        if (_regionGrids.TryGetValue(key, out var existing))
            return existing;

        var target = scan.Resolve(reference.Target, AssetTypes.TilesheetDefinition, selector);
        var sheet = (TilesheetDefinition)ReadDocument(target).Members()
            .Single(m => StringComparer.Ordinal.Equals(m.Identity, selector)).Member;
        var regions = new Dictionary<string, (long Columns, long Rows)>(StringComparer.OrdinalIgnoreCase);

        foreach (var region in sheet.Regions)
            regions.TryAdd(region.Name, TilesheetDefinitionValidator.GridSize(region));

        _regionGrids.Add(key, regions);
        return regions;
    }

    private PackDefinitionDocument ReadDocument(DefinitionReferenceDiscovery.Content content)
    {
        var key = DefinitionReferenceDiscovery.Key(content.Location);

        if (_parsed.TryGetValue(key, out var existing))
            return existing;

        var document = PackDefinitionDocument.Read(
            content.Location.AssetType,
            content.Bytes,
            content.Location.AssetEntryName ?? content.Location.Path)
            ?? throw new InvalidDataException($"Expected a native document: {content.Location}.");
        _parsed.Add(key, document);
        return document;
    }
}
